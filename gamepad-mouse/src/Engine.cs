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
        private readonly object remoteGate = new object();

        private volatile RemoteSender remoteSender;
        private volatile RemoteReceiver remoteReceiver;
        private volatile RemoteSender relaySender;
        private volatile RemoteReceiver relayReceiver;
        private volatile RemoteSender lockSender;
        private volatile string remoteMode = "off";
        /// <summary>显式接收端是否只监听 127.0.0.1（锁屏辅助用）。</summary>
        public bool RemoteListenLoopbackOnly;

        /// <summary>本机锁屏辅助监听的端口：远程端口 + 1，避开远程桥自己的端口。</summary>
        public static int LockRelayPort(Config c)
        {
            int p = c.RemotePort;
            if (p < 1 || p >= 65535) return 50506;
            return p + 1;
        }
        public volatile string RemoteStatus = "关闭";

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
        internal Mouse MouseLayer { get { return mouse; } }
        public bool DryRun { get; set; }
        /// <summary>锁屏辅助里关掉「按住 Start 退出」，免得把常驻辅助进程弄没了。</summary>
        public bool AllowExit = true;
        /// <summary>注入门控（锁屏辅助用）：在 Tick 线程里调用，返回 false 时这一帧不注入并松开按键。</summary>
        public Func<bool> DesktopGate;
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
            ApplyRemoteMode();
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
            StopRemote();
        }

        // ---------------- 远程桥 ----------------

        public string RemoteMode { get { return remoteMode; } }

        /// <summary>按 cfg.RemoteMode 重建远程组件。界面改完模式/地址后调它。</summary>
        public void ApplyRemoteMode()
        {
            string mode = (cfg.RemoteMode ?? "off").Trim().ToLowerInvariant();
            if (mode != "send" && mode != "recv") mode = "off";

            StopRemoteObjects();
            mouse.ReleaseAll();
            router.Reset();
            prevButtons.Clear();
            remoteMode = "off";

            if (mode == "send")
            {
                if (string.IsNullOrEmpty(cfg.RemoteHost))
                {
                    RemoteStatus = "发送端没填远端地址";
                    Raise("远程发送未启动：没填远端地址");
                    return;
                }
                RemoteSender s = new RemoteSender(cfg.RemoteHost, cfg.RemotePort);
                remoteSender = s;
                s.Start();
                remoteMode = "send";
                RemoteStatus = s.Status;
                Raise("远程模式：发送到 " + cfg.RemoteHost + ":" + cfg.RemotePort);
                return;
            }

            if (mode == "recv")
            {
                RemoteReceiver r = new RemoteReceiver(cfg.RemotePort, RemoteListenLoopbackOnly);
                string err;
                if (!r.Start(out err))
                {
                    RemoteStatus = err;
                    Raise(err);
                    return;
                }
                remoteReceiver = r;
                remoteMode = "recv";
                RemoteStatus = r.Status;
                Raise("远程模式：监听 TCP " + cfg.RemotePort + "，等待发送端");
                return;
            }

            // 锁屏辅助进程（SYSTEM，Winlogon 桌面）需要本实例把手柄状态送过去；
            // 走 127.0.0.1 的下一号端口，不管当前是不是远程会话、不管自动中继开没开。
            {
                RemoteSender ls = new RemoteSender("127.0.0.1", LockRelayPort(cfg));
                lockSender = ls;
                ls.Start();
            }

            if (!cfg.AutoRdpRelay)
            {
                RemoteStatus = "关闭（锁屏辅助数据已就绪）";
                return;
            }

            if (Native.GetSystemMetrics(Native.SM_REMOTESESSION) != 0)
            {
                // 远程桌面会话（Windows App / mstsc）：收本机控制台会话发来的状态，注入到本会话
                RemoteReceiver r = new RemoteReceiver(cfg.RemotePort, true);
                string err;
                if (r.Start(out err))
                {
                    relayReceiver = r;
                    RemoteStatus = "本机中继：等待控制台会话的手柄数据…";
                    Raise("检测到远程桌面会话：自动接收本机手柄中继（127.0.0.1:" + cfg.RemotePort + "）");
                }
                else
                {
                    RemoteStatus = err;
                    Raise(err + "；将直接读本机手柄");
                }
            }
            else
            {
                // 控制台会话：正常本机使用，同时把状态流给 127.0.0.1 的远程会话实例
                RemoteSender s = new RemoteSender("127.0.0.1", cfg.RemotePort);
                relaySender = s;
                s.Start();
                RemoteStatus = "本机中继发送就绪（端口 " + cfg.RemotePort + "）";
            }
        }

        public void StopRemote()
        {
            StopRemoteObjects();
            remoteMode = "off";
            RemoteStatus = "关闭";
        }

        private void StopRemoteObjects()
        {
            RemoteSender a = remoteSender;
            RemoteReceiver b = remoteReceiver;
            RemoteSender c = relaySender;
            RemoteReceiver d = relayReceiver;
            RemoteSender e = lockSender;
            remoteSender = null;
            remoteReceiver = null;
            relaySender = null;
            relayReceiver = null;
            lockSender = null;
            if (a != null) a.Stop();
            if (b != null) b.Stop();
            if (c != null) c.Stop();
            if (d != null) d.Stop();
            if (e != null) e.Stop();
        }

        private void Loop()
        {
            Native.timeBeginPeriod(1);
            Stopwatch sw = Stopwatch.StartNew();
            double last = sw.Elapsed.TotalSeconds;
            int sleepMs = Math.Max(1, 1000 / cfg.PollHz);

            try
            {
                string lastMsg = "";
                int seq = 0;
                while (running)
                {
                    string mode = remoteMode;
                    RemoteSender sender = remoteSender;
                    RemoteReceiver receiver = remoteReceiver;
                    RemoteSender relaySend = relaySender;
                    RemoteReceiver relayRecv = relayReceiver;
                    RemoteSender lockSend = lockSender;

                    // 显式发送端：只把状态送出去，不控制本机鼠标
                    if (mode == "send" && sender != null)
                    {
                        bool sOk = pads.Poll(state);
                        string sMsg = pads.TakeMessage();
                        if (!string.IsNullOrEmpty(sMsg) && sMsg != lastMsg) { lastMsg = sMsg; Raise(sMsg); }

                        sender.Offer(state, sOk, ++seq);
                        Connected = sOk;
                        Backend = sOk ? state.Backend : "-";
                        Device = sOk ? state.DeviceName : "";
                        LiveMoveX = state.MoveX;
                        LiveMoveY = state.MoveY;
                        LiveScrollX = state.ScrollX;
                        LiveScrollY = state.ScrollY;

                        if (sender.Status != lastMsg) { lastMsg = sender.Status; Raise("远程发送：" + sender.Status); }
                        RemoteStatus = sender.Status;
                        last = sw.Elapsed.TotalSeconds;
                        Thread.Sleep(sleepMs);
                        continue;
                    }

                    bool ok;
                    string msg;
                    if (mode == "recv" && receiver != null)
                    {
                        ok = receiver.Poll(state);
                        msg = receiver.Status;
                        RemoteStatus = receiver.Status;
                        if (!ok)
                        {
                            // 没收到远端状态时退回本机手柄；锁屏辅助在没人给它送数据时也能用
                            ok = pads.Poll(state);
                            msg = pads.TakeMessage();
                        }
                    }
                    else if (relayRecv != null)
                    {
                        // 远程桌面会话：优先用控制台会话送来的手柄状态；没有就退回本地手柄
                        ok = relayRecv.Poll(state);
                        if (ok)
                        {
                            msg = relayRecv.Status;
                            RemoteStatus = "本机中继：" + relayRecv.Status;
                        }
                        else
                        {
                            ok = pads.Poll(state);
                            msg = pads.TakeMessage();
                            RemoteStatus = "本机中继：等待控制台会话…";
                        }
                    }
                    else
                    {
                        ok = pads.Poll(state);
                        msg = pads.TakeMessage();
                    }
                    if (!string.IsNullOrEmpty(msg) && msg != lastMsg)
                    {
                        lastMsg = msg;
                        Raise(msg);
                    }

                    // 控制台会话：正常本机使用的同时，把状态流给远程桌面会话里的实例
                    if (relaySend != null) relaySend.Offer(state, ok, ++seq);
                    // 锁屏辅助（同机 SYSTEM 进程）一直喂
                    if (lockSend != null) lockSend.Offer(state, ok, ++seq);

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
            if (DesktopGate != null && !DesktopGate())
            {
                // 当前不在该注入的桌面（比如锁屏辅助在解锁状态下）：松开按键，同步按键边沿，等切到目标桌面再接管
                mouse.ReleaseAll();
                router.Reset();
                prevButtons.Clear();
                if (st != null)
                {
                    foreach (string k in st.Buttons.Keys) prevButtons.Add(k);
                }
                Connected = connected;
                if (connected && st != null)
                {
                    Backend = st.Backend;
                    Device = st.DeviceName;
                }
                return;
            }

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
            if (router.ExitRequested && AllowExit) ExitRequested = true;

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
