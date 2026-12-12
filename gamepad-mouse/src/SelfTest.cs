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
