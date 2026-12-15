using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace GamepadMouse
{
    /// <summary>不接手柄也能验一半：结构体尺寸、鼠标注入、死区、滚轮、按键路由、配置读写。</summary>
    internal static class SelfTest
    {
        private static int failures;
        private static int checks;

        public static int Run(Config cfg, string configPath)
        {
            failures = 0;
            checks = 0;

            Console.WriteLine("== 自检 ==");
            Console.WriteLine();

            Section("结构体布局");
            CheckSize("INPUT", typeof(INPUT), IntPtr.Size == 8 ? 40 : 28);
            CheckSize("XINPUT_STATE", typeof(XINPUT_STATE), 16);
            CheckSize("JOYCAPS", typeof(JOYCAPS), 404);
            CheckSize("JOYINFOEX", typeof(JOYINFOEX), 52);

            Section("手柄后端");
            foreach (string line in XInputBackend.Probe()) Console.WriteLine("  " + line);
            foreach (string line in WinmmBackend.Probe()) Console.WriteLine("  " + line);

            Section("光标注入（真实移动，做完会还原光标位置）");
            CheckCursor(cfg);

            Section("死区");
            CheckDeadzone(cfg);

            Section("滚轮（试运行，不真的滚）");
            CheckWheel(cfg);

            Section("按键路由（试运行，不真的点）");
            CheckButtons(cfg);

            Section("界面引擎 / 学习绑定 / 漂移校准");
            CheckEngine(cfg);

            Section("游戏模式判定");
            CheckGameMode(cfg);

            Section("远程桥（Windows App / 远程桌面）");
            CheckRemote(cfg);

            Section("配置读写");
            CheckConfigRoundTrip(cfg, configPath);

            Console.WriteLine();
            if (failures == 0)
            {
                Console.WriteLine("自检结果：全部通过（" + checks + " 项）");
                return 0;
            }
            Console.WriteLine("自检结果：失败 " + failures + " 项 / 共 " + checks + " 项");
            return 1;
        }

        private static void Section(string name)
        {
            Console.WriteLine();
            Console.WriteLine("-- " + name);
        }

        private static void Check(string name, bool ok, string detail)
        {
            checks++;
            if (!ok) failures++;
            string mark = ok ? "[通过]" : "[失败]";
            Console.WriteLine("  " + mark + " " + name + (string.IsNullOrEmpty(detail) ? "" : " — " + detail));
        }

        private static void CheckSize(string name, Type t, int expected)
        {
            int actual = Marshal.SizeOf(t);
            Check(name + " 尺寸", actual == expected, actual + " 字节（期望 " + expected + "）");
        }

        private static void CheckCursor(Config cfg)
        {
            POINT original;
            if (!Native.GetCursorPos(out original))
            {
                Check("读取光标位置", false, "GetCursorPos 失败");
                return;
            }

            int screenW = Native.GetSystemMetrics(0);
            int screenH = Native.GetSystemMetrics(1);
            Native.SetCursorPos(screenW / 2, screenH / 2);
            Thread.Sleep(30);

            POINT before;
            Native.GetCursorPos(out before);

            try
            {
                Mouse mouse = new Mouse();
                Pointer pointer = new Pointer(cfg, mouse);
                PadState st = new PadState();
                st.Connected = true;
                st.MoveX = 0.9f;
                st.MoveY = 0.7f;   // 正 Y = 上

                for (int i = 0; i < 30; i++) pointer.Apply(st, 1.0, 1.0 / 120.0);
                Thread.Sleep(60);

                POINT after;
                Native.GetCursorPos(out after);
                int dx = after.X - before.X;
                int dy = after.Y - before.Y;

                Check("推右摇杆光标向右走", dx > 0, "dx = " + dx);
                Check("推上方向光标向上走", dy < 0, "dy = " + dy);
                Check("移动量与速度设置同量级", Math.Abs(dx) > 30, "|dx| = " + Math.Abs(dx) + " px（期望上百像素）");
            }
            finally
            {
                Native.SetCursorPos(original.X, original.Y);
            }
        }

        private static void CheckDeadzone(Config cfg)
        {
            // 用试运行计数器判断，避免桌面光标噪声（别的东西挪了鼠标）干扰结果
            Mouse mouse = new Mouse();
            mouse.DryRun = true;
            Pointer pointer = new Pointer(cfg, mouse);
            PadState st = new PadState();
            st.Connected = true;
            st.MoveX = (float)(cfg.Deadzone * 0.5);   // 死区内
            st.MoveY = 0f;

            for (int i = 0; i < 120; i++) pointer.Apply(st, 1.0, 1.0 / 120.0);
            Check("死区内不产生移动", mouse.MoveCalls == 0, "1 秒内移动 " + mouse.MoveCalls + " 次（死区 " + cfg.Deadzone.ToString("0.##", CultureInfo.InvariantCulture) + "）");

            Mouse mouse2 = new Mouse();
            mouse2.DryRun = true;
            Pointer pointer2 = new Pointer(cfg, mouse2);
            PadState st2 = new PadState();
            st2.Connected = true;
            st2.MoveX = (float)Math.Min(0.99, cfg.Deadzone + 0.3);   // 死区外
            for (int i = 0; i < 12; i++) pointer2.Apply(st2, 1.0, 1.0 / 120.0);
            Check("死区外会产生移动", mouse2.MoveCalls > 0, "12 帧内移动 " + mouse2.MoveCalls + " 次");
        }

        private static void CheckWheel(Config cfg)
        {
            Mouse mouse = new Mouse();
            mouse.DryRun = true;
            Pointer pointer = new Pointer(cfg, mouse);

            PadState st = new PadState();
            st.Connected = true;
            st.ScrollY = 1.0f;
            for (int i = 0; i < 120; i++) pointer.Apply(st, 1.0, 1.0 / 120.0);

            Check("右摇杆上推 = 滚轮向上", mouse.WheelCount > 0,
                "1 秒内产生 " + mouse.WheelCount + " 次（scrollRate = " + cfg.ScrollRate.ToString("0.##", CultureInfo.InvariantCulture) + "）");

            Mouse mouse2 = new Mouse();
            mouse2.DryRun = true;
            Pointer pointer2 = new Pointer(cfg, mouse2);
            PadState st2 = new PadState();
            st2.Connected = true;
            st2.ScrollX = 1.0f;
            for (int i = 0; i < 120; i++) pointer2.Apply(st2, 1.0, 1.0 / 120.0);
            Check("右摇杆右推 = 横向滚动", mouse2.WheelCount > 0, "1 秒内产生 " + mouse2.WheelCount + " 次");
        }

        private static void CheckButtons(Config cfg)
        {
            Mouse mouse = new Mouse();
            mouse.DryRun = true;
            ButtonRouter router = new ButtonRouter(cfg, mouse);
            PadState st = new PadState();
            st.Connected = true;
            DateTime now = DateTime.UtcNow;

            st.Add(cfg.Bindings.LeftClick);
            router.Update(st, now);
            Check("左键绑定按住", mouse.LeftHeld, cfg.Bindings.LeftClick + " -> 左键按住");

            st.Clear();
            router.Update(st, now.AddMilliseconds(30));
            Check("左键绑定松开", !mouse.LeftHeld, "松手后左键释放");

            st.Add(cfg.Bindings.RightClick);
            router.Update(st, now.AddMilliseconds(60));
            Check("右键绑定按住", mouse.RightHeld, cfg.Bindings.RightClick + " -> 右键按住");
            st.Clear();
            router.Update(st, now.AddMilliseconds(90));

            st.Add(cfg.Bindings.MiddleClick);
            router.Update(st, now.AddMilliseconds(120));
            Check("中键绑定按住", mouse.MiddleHeld, cfg.Bindings.MiddleClick + " -> 中键按住");
            st.Clear();
            router.Update(st, now.AddMilliseconds(150));

            int clicksBefore = mouse.ClickCount;
            st.Add(cfg.Bindings.DoubleClick);
            router.Update(st, now.AddMilliseconds(180));
            Check("双击绑定触发", mouse.ClickCount == clicksBefore + 1,
                cfg.Bindings.DoubleClick + " -> 双击（带间隔 " + cfg.DoubleClickMs + " ms）");
            st.Clear();
            router.Update(st, now.AddMilliseconds(300));

            double sensBefore = router.Sensitivity;
            st.Add(cfg.Bindings.SensitivityUp);
            router.Update(st, now.AddMilliseconds(320));
            Check("灵敏度上调", router.Sensitivity > sensBefore,
                sensBefore.ToString("0.00", CultureInfo.InvariantCulture) + " -> " + router.Sensitivity.ToString("0.00", CultureInfo.InvariantCulture));
            st.Clear();
            router.Update(st, now.AddMilliseconds(340));
            st.Add(cfg.Bindings.SensitivityDown);
            router.Update(st, now.AddMilliseconds(360));
            Check("灵敏度下调", router.Sensitivity <= sensBefore,
                "回到 " + router.Sensitivity.ToString("0.00", CultureInfo.InvariantCulture));
            st.Clear();
            router.Update(st, now.AddMilliseconds(380));

            st.Add(cfg.Bindings.Pause);
            router.Update(st, now.AddMilliseconds(400));
            Check("暂停开关", router.Paused, cfg.Bindings.Pause + " -> 暂停");
            st.Clear();
            router.Update(st, now.AddMilliseconds(420));
            st.Add(cfg.Bindings.Pause);
            router.Update(st, now.AddMilliseconds(440));
            Check("暂停可以取消", !router.Paused, "再按一次恢复");
            st.Clear();
            router.Update(st, now.AddMilliseconds(460));

            st.Add(cfg.Bindings.Exit);
            router.Update(st, now.AddMilliseconds(480));
            bool earlyExit = router.ExitRequested;
            router.Update(st, now.AddMilliseconds(480 + Math.Max(cfg.ExitHoldMs, 0) + 50));
            Check("按住退出键才会退出", !earlyExit && router.ExitRequested,
                "按住阈值 " + cfg.ExitHoldMs + " ms");
        }

        private static void CheckEngine(Config cfg)
        {
            Config c = new Config();
            c.Bindings.LeftClick = "A";
            c.Bindings.DoubleClick = "X";
            Engine engine = new Engine(c);
            engine.SetDryRun(true);

            PadState st = new PadState();
            st.Connected = true;
            st.Backend = "selftest";
            st.DeviceName = "假手柄";

            st.Add("A");
            engine.Tick(st, true, 0.01);
            Check("引擎：按下 A 使左键按住", engine.LeftHeld, "LeftHeld = " + engine.LeftHeld);

            st.Clear();
            engine.Tick(st, true, 0.01);
            Check("引擎：松开 A 释放左键", !engine.LeftHeld, "LeftHeld = " + engine.LeftHeld);

            st.Add("A");
            engine.Tick(st, true, 0.01);
            engine.Tick(st, false, 0.01);
            Check("引擎：手柄掉线会松开鼠标键", !engine.LeftHeld, "掉线后 LeftHeld = " + engine.LeftHeld);

            engine.ApplyBindingChange();
            engine.BeginLearn("middleClick");
            st.Clear();
            st.Add("X");
            engine.Tick(st, true, 0.01);
            string captured = engine.TakeLearnResult();
            Check("学习绑定：抓到新按下的键", captured == "X", "captured = " + (captured == null ? "null" : captured));

            st.Clear();
            engine.Tick(st, true, 0.01);
            engine.BeginLearn("doubleClick");
            st.Add("A");
            engine.Tick(st, true, 0.01);
            string captured2 = engine.TakeLearnResult();
            Check("学习期间不误触鼠标", captured2 == "A" && !engine.LeftHeld,
                "captured = " + (captured2 == null ? "null" : captured2) + "，LeftHeld = " + engine.LeftHeld);
            engine.CancelLearn();

            double before = engine.Sensitivity;
            st.Clear();
            st.Add("RB");
            engine.Tick(st, true, 0.01);
            Check("引擎：RB 提高灵敏度", engine.Sensitivity > before,
                before.ToString("0.00", CultureInfo.InvariantCulture) + " -> " + engine.Sensitivity.ToString("0.00", CultureInfo.InvariantCulture));
            engine.SetSensitivity(before);

            // 漂移校准：喂一个固定漂移，采样后应等于其中最大分量
            Engine cal = new Engine(new Config());
            cal.SetDryRun(true);
            PadState drift = new PadState();
            drift.Connected = true;
            drift.MoveX = 0.06f;
            drift.MoveY = 0.14f;
            drift.ScrollX = 0.11f;
            drift.ScrollY = 0.03f;
            cal.BeginCalibrate(300);
            cal.Tick(drift, true, 0.01);
            Thread.Sleep(340);
            cal.Tick(drift, true, 0.01);
            double dm, ds;
            bool got = cal.TakeCalibration(out dm, out ds);
            Check("漂移校准：采到移动漂移最大值", got && Math.Abs(dm - 0.14) < 0.001,
                "移动 " + dm.ToString("0.000", CultureInfo.InvariantCulture));
            Check("漂移校准：采到滚轮漂移最大值", got && Math.Abs(ds - 0.11) < 0.001,
                "滚轮 " + ds.ToString("0.000", CultureInfo.InvariantCulture));

            double m1, s1, m2, s2, m3, s3;
            Engine.SuggestDeadzones(0.14, 0.11, out m1, out s1);
            Check("死区建议值：漂移 0.14 -> 移动死区 23%", Math.Abs(m1 - 0.23) < 0.001,
                Math.Round(m1 * 100) + "% / 滚轮 " + Math.Round(s1 * 100) + "%");
            Engine.SuggestDeadzones(0.0, 0.0, out m2, out s2);
            Check("死区建议值：无漂移时有下限 5%", Math.Abs(m2 - 0.05) < 0.001, Math.Round(m2 * 100) + "%");
            Engine.SuggestDeadzones(0.9, 0.9, out m3, out s3);
            Check("死区建议值：漂移极大时封顶 50%", Math.Abs(m3 - 0.50) < 0.001, Math.Round(m3 * 100) + "%");
        }

        private static void CheckGameMode(Config cfg)
        {
            Config c = new Config();
            string reason;

            c.GameMode.Enabled = false;
            Check("游戏模式：关掉后一律不判定",
                !GameDetector.Decide(true, true, "game.exe", c, out reason), "reason = " + reason);

            c.GameMode.Enabled = true;
            Check("游戏模式：独占全屏判为游戏",
                GameDetector.Decide(true, false, "Game.exe", c, out reason), reason);
            Check("游戏模式：无边框全屏判为游戏",
                GameDetector.Decide(false, true, "Game.exe", c, out reason), reason);
            Check("游戏模式：窗口化普通程序不判",
                !GameDetector.Decide(false, false, "notepad.exe", c, out reason), "reason = " + reason);

            c.GameMode.GameProcesses = new string[] { "tslgame.exe" };
            Check("游戏模式：游戏列表命中（大小写不敏感）",
                GameDetector.Decide(false, false, "TslGame.exe", c, out reason), reason);

            c.GameMode.IgnoreProcesses = new string[] { "chrome.exe" };
            Check("游戏模式：忽略列表能压掉全屏判定",
                !GameDetector.Decide(true, true, "chrome.exe", c, out reason), reason);

            c.GameMode.DetectD3DFullscreen = false;
            c.GameMode.DetectBorderlessFullscreen = false;
            Check("游戏模式：两个全屏开关都关时不判",
                !GameDetector.Decide(true, true, "Game.exe", c, out reason), "reason = " + reason);

            // 让路逻辑：强制命中游戏时，按键不能落到鼠标上
            Engine ge = new Engine(new Config());
            ge.SetDryRun(true);
            ge.ForceGameMode = true;
            PadState gs = new PadState();
            gs.Connected = true;
            gs.Add("A");
            ge.Tick(gs, true, 0.01);
            Check("游戏中按 A 不会点鼠标", !ge.LeftHeld && ge.GameModeActive,
                "LeftHeld = " + ge.LeftHeld + "，GameModeActive = " + ge.GameModeActive);

            ge.ForceGameMode = false;
            ge.Tick(gs, true, 0.01);
            Check("退出游戏后按键恢复接管", ge.LeftHeld, "LeftHeld = " + ge.LeftHeld);

            string proc = GameDetector.ProcessNameOfWindow(Native.GetForegroundWindow());
            Console.WriteLine("  [信息] 当前前台进程：" + (proc.Length == 0 ? "（读不到）" : proc));
        }

        private static void CheckRemote(Config cfg)
        {
            PadState src = new PadState();
            src.Connected = true;
            src.MoveX = 0.5f;
            src.MoveY = -0.25f;
            src.ScrollY = 0.75f;
            src.Add("A");
            src.Add("LB");
            src.Add("DPADUP");
            src.Add("B3");

            byte[] pkt = RemoteCodec.Encode(src, true, 7);
            Check("远程协议：包长 20 字节", pkt.Length == 20, "len = " + pkt.Length);

            PadState dst = new PadState();
            int seq;
            bool ok = RemoteCodec.Decode(pkt, 0, dst, out seq);
            Check("远程协议：能解回来", ok && seq == 7, "ok = " + ok + "，seq = " + seq);
            Check("远程协议：按键一致",
                dst.Pressed("A") && dst.Pressed("LB") && dst.Pressed("B3") && dst.Pressed("DPADUP") && dst.Pressed("POVUP"),
                "A / LB / B3 / DPADUP / POVUP");
            Check("远程协议：摇杆误差 < 0.001",
                Math.Abs(dst.MoveX - 0.5f) < 0.001f && Math.Abs(dst.MoveY + 0.25f) < 0.001f
                && Math.Abs(dst.ScrollY - 0.75f) < 0.001f,
                "x=" + dst.MoveX.ToString("0.000", CultureInfo.InvariantCulture)
                + " y=" + dst.MoveY.ToString("0.000", CultureInfo.InvariantCulture));

            PadState offState = new PadState();
            RemoteCodec.Decode(RemoteCodec.Encode(null, false, 8), 0, offState, out seq);
            Check("远程协议：断开包不带动作用", !offState.Connected && !offState.Pressed("A"), "");

            // 回环 TCP：接收端监听 -> 客户端发一包 -> Poll 拿到
            Random rnd = new Random();
            RemoteReceiver recv = null;
            string err = "";
            bool started = false;
            int port = 0;
            for (int attempt = 0; attempt < 8 && !started; attempt++)
            {
                port = 53000 + rnd.Next(2000);
                recv = new RemoteReceiver(port, true);
                started = recv.Start(out err);
            }
            Check("远程接收端：能监听本机端口", started, started ? ("127.0.0.1:" + port) : err);

            if (started)
            {
                try
                {
                    System.Net.Sockets.TcpClient client = new System.Net.Sockets.TcpClient();
                    client.Connect("127.0.0.1", port);
                    byte[] p1 = RemoteCodec.Encode(src, true, 10);
                    System.Net.Sockets.NetworkStream ns = client.GetStream();
                    ns.Write(p1, 0, p1.Length);
                    ns.Flush();
                    Thread.Sleep(300);

                    PadState got = new PadState();
                    bool live = recv.Poll(got);
                    Check("远程回环：收到了手柄状态",
                        live && got.Pressed("A") && Math.Abs(got.MoveX - 0.5f) < 0.001f,
                        "live = " + live + "，设备 = " + got.DeviceName);
                    client.Close();
                }
                catch (Exception ex)
                {
                    Check("远程回环：收发", false, ex.Message);
                }
                recv.Stop();
            }
        }

        private static void CheckConfigRoundTrip(Config cfg, string configPath)
        {
            // 放在配置文件同目录，避免部分机器临时目录权限异常
            string dir = Path.GetDirectoryName(configPath);
            if (string.IsNullOrEmpty(dir)) dir = Environment.CurrentDirectory;
            string temp = Path.Combine(dir, "selftest-roundtrip.json");
            try
            {
                File.WriteAllText(temp, cfg.ToJson(), new UTF8Encoding(false));
                Config reloaded = Config.Load(temp, false);
                Check("配置写出后可再读回", reloaded.Warnings.Count == 0,
                    reloaded.Warnings.Count == 0 ? "无告警" : string.Join("；", reloaded.Warnings.ToArray()));
                Check("读取值保持一致",
                    Math.Abs(reloaded.MaxSpeed - cfg.MaxSpeed) < 0.001
                    && Math.Abs(reloaded.Deadzone - cfg.Deadzone) < 0.001
                    && reloaded.Bindings.LeftClick == cfg.Bindings.LeftClick,
                    "maxSpeed = " + reloaded.MaxSpeed.ToString("0.##", CultureInfo.InvariantCulture)
                    + "，deadzone = " + reloaded.Deadzone.ToString("0.##", CultureInfo.InvariantCulture));
            }
            catch (Exception ex)
            {
                Check("配置读写", false, ex.Message);
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); }
                catch (Exception) { }
            }
        }
    }
}
