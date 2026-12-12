using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace GamepadMouse
{
    /// <summary>
    /// 把「轮询手柄 → 按键路由 → 移动光标」这段逻辑从界面里拆出来，
    /// 控制台模式和图形界面共用一份。Tick 可以离线喂假数据，方便自检。
    /// </summary>
    internal sealed class Engine : IDisposable
    {
        private static readonly string[] CanonicalOrder =
        {
            "A", "B", "X", "Y", "LB", "RB", "BACK", "START",
            "LSB", "RSB", "DPADUP", "DPADDOWN", "DPADLEFT", "DPADRIGHT", "LT", "RT"
        };

        private readonly Config cfg;
        private readonly Mouse mouse;
        private readonly Pointer pointer;
        private readonly ButtonRouter router;
        private readonly PadManager pads;
        private readonly GameDetector gameMode;
        private readonly PadState state = new PadState();
        private readonly HashSet<string> prevButtons = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly object gate = new object();

        private Thread thread;
        private volatile bool running;
        private bool wasConnected;
        private bool prevGameSuppress;

        // ---- 供界面 / 控制台读的快照 ----
        public volatile bool Connected;
        public volatile string Backend = "-";
        public volatile string Device = "";
        public volatile string LearnTarget;
        public volatile string LearnedControl;
        public volatile string Hint = "";

        // 游戏模式
        public volatile bool GameModeActive;
        public volatile string GameModeReason = "";
        public volatile string ForegroundProcess = "";
        public volatile bool ForegroundFullscreen;

        /// <summary>调试/自检用：强制当作"正在游戏"，跳过真实探测。</summary>
        public bool ForceGameMode;

        // 实时摇杆读数（界面用来显示漂移情况）
        public volatile float LiveMoveX;
        public volatile float LiveMoveY;
        public volatile float LiveScrollX;
        public volatile float LiveScrollY;

        // 漂移校准
        private volatile bool calibrating;
        private volatile bool calDone;
        private float calMaxMove;
        private float calMaxScroll;
        private double calResultMove;
        private double calResultScroll;
        private DateTime calStart;
        private int calDurationMs = 2000;

        public event Action<string> Log;

        public Engine(Config config)
        {
            cfg = config;
            mouse = new Mouse();
            pointer = new Pointer(cfg, mouse);
            router = new ButtonRouter(cfg, mouse);
            pads = new PadManager(cfg);
            gameMode = new GameDetector(cfg);

            mouse.DryRun = DryRun;
        }

        public Config Config { get { return cfg; } }
        public bool DryRun { get; set; }
        public bool Paused { get { return router.Paused; } }
        public double Sensitivity { get { return router.Sensitivity; } }
        public bool LeftHeld { get { return mouse.LeftHeld; } }
        public bool RightHeld { get { return mouse.RightHeld; } }
        public bool MiddleHeld { get { return mouse.MiddleHeld; } }
        public bool ExitRequested { get; private set; }
        public bool Running { get { return running; } }

        public void Start()
        {
            if (running) return;
            running = true;
            thread = new Thread(Loop);
            thread.IsBackground = true;
            thread.Name = "gamepad-loop";
            thread.Start();
        }

        public void Stop()
        {
            running = false;
            Thread t = thread;
            if (t != null && t.IsAlive) t.Join(1500);
            thread = null;
            mouse.ReleaseAll();
        }

        public void Dispose()
        {
            Stop();
        }

        private void Loop()
        {
            Native.timeBeginPeriod(1);
            Stopwatch sw = Stopwatch.StartNew();
            double last = sw.Elapsed.TotalSeconds;
            int sleepMs = Math.Max(1, 1000 / cfg.PollHz);

            try
            {
                while (running)
                {
                    bool ok = pads.Poll(state);
                    string msg = pads.TakeMessage();
                    if (!string.IsNullOrEmpty(msg)) Raise(msg);

                    double now = sw.Elapsed.TotalSeconds;
                    double dt = now - last;
                    last = now;

                    Tick(state, ok, dt);
                    if (ExitRequested) break;
                    Thread.Sleep(sleepMs);
                }
            }
            finally
            {
                Native.timeEndPeriod(1);
                mouse.ReleaseAll();
            }
        }

        /// <summary>一帧处理。自检会直接调它，不启动线程。</summary>
        public void Tick(PadState st, bool connected, double dt)
        {
            if (!connected)
            {
                Connected = false;
                Backend = "-";
                Device = "";
                if (wasConnected)
                {
                    wasConnected = false;
                    mouse.ReleaseAll();
                }
                prevButtons.Clear();
                return;
            }

            wasConnected = true;
            Connected = true;
            Backend = st.Backend;
            Device = st.DeviceName;

            LiveMoveX = st.MoveX;
            LiveMoveY = st.MoveY;
            LiveScrollX = st.ScrollX;
            LiveScrollY = st.ScrollY;

            gameMode.Update(DateTime.UtcNow);
            ForegroundProcess = gameMode.ForegroundProcess;
            ForegroundFullscreen = gameMode.FullscreenWindow;

            // 漂移校准：只采样，不动鼠标
            if (calibrating)
            {
                float m = Math.Max(Math.Abs(st.MoveX), Math.Abs(st.MoveY));
                float s = Math.Max(Math.Abs(st.ScrollX), Math.Abs(st.ScrollY));
                if (m > calMaxMove) calMaxMove = m;
                if (s > calMaxScroll) calMaxScroll = s;

                mouse.ReleaseAll();
                RememberButtons(st);

                if ((DateTime.UtcNow - calStart).TotalMilliseconds >= calDurationMs)
                {
                    calibrating = false;
                    lock (gate)
                    {
                        calResultMove = calMaxMove;
                        calResultScroll = calMaxScroll;
                        calDone = true;
                    }
                    Raise("死区校准完成：移动漂移 " + calMaxMove.ToString("0.000")
                        + "，滚轮漂移 " + calMaxScroll.ToString("0.000"));
                }
                return;
            }

            // 学习绑定：抓这一帧新按下的键，抓到就不再做任何鼠标动作
            if (LearnTarget != null)
            {
                string captured = FirstNewPress(st);
                if (captured != null)
                {
                    lock (gate) { LearnedControl = captured; LearnTarget = null; }
                    mouse.ReleaseAll();
                    RememberButtons(st);
                    return;
                }
                mouse.ReleaseAll();
                RememberButtons(st);
                return;
            }

            // 游戏模式：前台是游戏就整段让开，不抢光标也不点鼠标
            bool gameSuppress = (ForceGameMode || gameMode.Active) && cfg.GameMode.SuppressDuringGame;
            if (gameSuppress != prevGameSuppress)
            {
                prevGameSuppress = gameSuppress;
                if (gameSuppress) Raise("进入游戏模式，手柄让路：" + (gameMode.Reason ?? ""));
                else if (cfg.GameMode.Enabled && gameMode.Active) Raise("游戏结束，恢复接管");
                else Raise("游戏模式待命");
            }
            GameModeActive = gameSuppress;
            GameModeReason = gameMode.Active ? (gameMode.Reason ?? "") : "";
            if (gameSuppress)
            {
                mouse.ReleaseAll();
                RememberButtons(st);
                return;
            }

            router.Update(st, DateTime.UtcNow);
            if (!string.IsNullOrEmpty(router.Note)) Raise(router.Note);
            Hint = router.Note ?? "";
            if (router.ExitRequested) ExitRequested = true;

            if (!router.Paused && dt > 0) pointer.Apply(st, router.Sensitivity, dt);

            RememberButtons(st);
        }

        private void RememberButtons(PadState st)
        {
            prevButtons.Clear();
            foreach (string k in st.Buttons.Keys) prevButtons.Add(k);
        }

        private string FirstNewPress(PadState st)
        {
            foreach (string name in CanonicalOrder)
                if (st.Pressed(name) && !prevButtons.Contains(name)) return name;

            for (int i = 1; i <= 32; i++)
            {
                string n = "B" + i;
                if (st.Pressed(n) && !prevButtons.Contains(n)) return n;
            }

            foreach (string n in new string[] { "POVUP", "POVDOWN", "POVLEFT", "POVRIGHT" })
                if (st.Pressed(n) && !prevButtons.Contains(n)) return n;

            return null;
        }

        public void BeginLearn(string actionKey)
        {
            mouse.ReleaseAll();
            lock (gate)
            {
                LearnedControl = null;
                LearnTarget = actionKey;
            }
        }

        public void CancelLearn()
        {
            lock (gate) LearnTarget = null;
        }

        public string TakeLearnResult()
        {
            lock (gate)
            {
                string r = LearnedControl;
                LearnedControl = null;
                return r;
            }
        }

        public bool IsLearning { get { return LearnTarget != null; } }

        // ---------------- 漂移校准 ----------------

        public bool IsCalibrating { get { return calibrating; } }

        public int CalibrationRemainingMs
        {
            get
            {
                if (!calibrating) return 0;
                double left = calDurationMs - (DateTime.UtcNow - calStart).TotalMilliseconds;
                return left < 0 ? 0 : (int)left;
            }
        }

        public void BeginCalibrate(int durationMs)
        {
            mouse.ReleaseAll();
            calMaxMove = 0f;
            calMaxScroll = 0f;
            calDurationMs = durationMs < 300 ? 300 : durationMs;
            calStart = DateTime.UtcNow;
            lock (gate) { calDone = false; }
            calibrating = true;
        }

        public void CancelCalibrate() { calibrating = false; }

        /// <summary>
        /// 按实测漂移量给死区建议值：漂移 ×1.5 再留 2% 余量，并卡在 5%~50% 之间
        /// （上限防止把手柄锁死成"怎么推都不动"）。
        /// </summary>
        public static void SuggestDeadzones(double driftMove, double driftScroll,
            out double moveDz, out double scrollDz)
        {
            moveDz = Math.Min(0.50, Math.Max(0.05, driftMove * 1.5 + 0.02));
            scrollDz = Math.Min(0.50, Math.Max(0.05, driftScroll * 1.5 + 0.05));
        }

        /// <summary>拿到校准结果后返回 true；结果是从 0 起算的最大漂移幅度。</summary>
        public bool TakeCalibration(out double move, out double scroll)
        {
            lock (gate)
            {
                if (!calDone) { move = 0; scroll = 0; return false; }
                calDone = false;
                move = calResultMove;
                scroll = calResultScroll;
                return true;
            }
        }

        /// <summary>改了映射之后调用：松开所有鼠标键并清掉边沿状态，避免残留按下。</summary>
        public void ApplyBindingChange()
        {
            mouse.ReleaseAll();
            router.Reset();
            prevButtons.Clear();
        }

        public void SetSensitivity(double value)
        {
            router.SetSensitivity(value);
        }

        public void SetDryRun(bool dryRun)
        {
            DryRun = dryRun;
            mouse.DryRun = dryRun;
        }

        private void Raise(string message)
        {
            Action<string> handler = Log;
            if (handler != null) handler(message);
        }
    }
}
