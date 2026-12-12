using System;
using System.IO;
using System.Text;

namespace GamepadMouse
{
    /// <summary>
    /// 游戏模式：前台是全屏游戏（独占 D3D 或无边窗全屏）或命中用户给的游戏进程时，
    /// 临时让开——不动光标、不点鼠标，免得游戏里被手柄误操作。
    /// </summary>
    internal sealed class GameDetector
    {
        private readonly Config cfg;
        private DateTime lastCheck = DateTime.MinValue;

        public bool Active { get; private set; }
        public string Reason { get; private set; }
        public string ForegroundProcess { get; private set; }
        public bool FullscreenWindow { get; private set; }
        public bool D3DFullscreen { get; private set; }

        public GameDetector(Config config)
        {
            cfg = config;
            Reason = "";
            ForegroundProcess = "";
        }

        /// <summary>再算一次（内部 250ms 节流）。</summary>
        public void Update(DateTime now)
        {
            if ((now - lastCheck).TotalMilliseconds < 250) return;
            lastCheck = now;

            int state = 0;
            D3DFullscreen = false;
            try
            {
                if (Native.SHQueryUserNotificationState(out state) == 0)
                    D3DFullscreen = (state == 3);   // QUNS_RUNNING_D3D_FULL_SCREEN
            }
            catch (Exception) { }

            IntPtr fg = IntPtr.Zero;
            try { fg = Native.GetForegroundWindow(); }
            catch (Exception) { }

            ForegroundProcess = ProcessNameOfWindow(fg);
            FullscreenWindow = IsFullscreenWindow(fg);

            string reason;
            Active = Decide(D3DFullscreen, FullscreenWindow, ForegroundProcess, cfg, out reason);
            Reason = reason;
        }

        /// <summary>纯判断，方便自检直接喂数据。</summary>
        public static bool Decide(bool d3dFullscreen, bool fullscreenWindow, string process,
            Config cfg, out string reason)
        {
            reason = "";
            GameModeSettings gm = cfg.GameMode;
            if (!gm.Enabled) return false;

            string p = (process ?? "").Trim();
            string pl = p.ToLowerInvariant();

            if (Contains(gm.IgnoreProcesses, pl))
            {
                reason = "前台在忽略列表：" + p;
                return false;
            }
            if (Contains(gm.GameProcesses, pl))
            {
                reason = "命中游戏列表：" + p;
                return true;
            }
            if (d3dFullscreen && gm.DetectD3DFullscreen)
            {
                reason = "检测到独占全屏（D3D）：" + p;
                return true;
            }
            if (fullscreenWindow && gm.DetectBorderlessFullscreen)
            {
                reason = "无边框全屏窗口：" + p;
                return true;
            }
            reason = "";
            return false;
        }

        private static bool Contains(string[] list, string value)
        {
            if (list == null || value.Length == 0) return false;
            for (int i = 0; i < list.Length; i++)
            {
                if (string.IsNullOrEmpty(list[i])) continue;
                if (string.Equals(list[i].Trim(), value, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        /// <summary>前台窗口全屏判定：盖住整块显示器 + 没有标题栏。</summary>
        public static bool IsFullscreenWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            try
            {
                RECT r;
                if (!Native.GetWindowRect(hwnd, out r)) return false;

                IntPtr mon = Native.MonitorFromWindow(hwnd, Native.MONITOR_DEFAULTTONEAREST);
                if (mon == IntPtr.Zero) return false;

                MONITORINFO mi = new MONITORINFO();
                mi.cbSize = 40;   // sizeof(MONITORINFO)
                if (!Native.GetMonitorInfo(mon, ref mi)) return false;

                bool covers = r.Left <= mi.rcMonitor.Left && r.Top <= mi.rcMonitor.Top
                              && r.Right >= mi.rcMonitor.Right && r.Bottom >= mi.rcMonitor.Bottom;
                if (!covers) return false;

                int style = Native.GetWindowLong(hwnd, Native.GWL_STYLE);
                bool hasCaption = (style & Native.WS_CAPTION) == Native.WS_CAPTION;
                return !hasCaption;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static string ProcessNameOfWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return "";
            try
            {
                uint pid;
                Native.GetWindowThreadProcessId(hwnd, out pid);
                if (pid == 0) return "";

                IntPtr h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
                if (h == IntPtr.Zero) return "";
                try
                {
                    StringBuilder sb = new StringBuilder(1024);
                    int size = sb.Capacity;
                    if (!Native.QueryFullProcessImageName(h, 0, sb, ref size)) return "";
                    return Path.GetFileName(sb.ToString());
                }
                finally
                {
                    Native.CloseHandle(h);
                }
            }
            catch (Exception)
            {
                return "";
            }
        }
    }
}
