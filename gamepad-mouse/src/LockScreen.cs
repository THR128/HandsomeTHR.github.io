using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using System.ComponentModel;

namespace GamepadMouse
{
    /// <summary>锁屏接管日志，放在 ProgramData，用户和 SYSTEM 都能读。</summary>
    internal static class LockLog
    {
        private static readonly object gate = new object();
        private static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "GamepadMouse");
        private static readonly string FileName = Path.Combine(Dir, "lock.log");

        public static string PathName { get { return FileName; } }

        public static void Write(string text)
        {
            try
            {
                lock (gate)
                {
                    Directory.CreateDirectory(Dir);
                    if (File.Exists(FileName) && new FileInfo(FileName).Length > 512 * 1024) File.Delete(FileName);
                    string line = DateTime.Now.ToString("MM-dd HH:mm:ss.fff") + " [s" + Process.GetCurrentProcess().SessionId
                        + " p" + Process.GetCurrentProcess().Id + "] " + text + "\r\n";
                    File.AppendAllText(FileName, line, new UTF8Encoding(false));
                }
            }
            catch (Exception) { }
        }

        public static string Tail(int maxChars)
        {
            try
            {
                if (!File.Exists(FileName)) return "";
                string s = File.ReadAllText(FileName, Encoding.UTF8);
                return s.Length <= maxChars ? s : s.Substring(s.Length - maxChars);
            }
            catch (Exception) { return ""; }
        }
    }

    internal static class LockNative
    {
        public const int TokenSessionId = 12;
        public const int SecurityImpersonation = 2;
        public const int TokenPrimary = 1;
        public const uint MAXIMUM_ALLOWED = 0x02000000;
        public const uint TOKEN_QUERY = 0x0008;
        public const uint TOKEN_ADJUST_PRIVILEGES = 0x0020;
        public const uint TOKEN_DUPLICATE = 0x0002;
        public const uint TOKEN_ASSIGN_PRIMARY = 0x0001;
        public const uint SE_PRIVILEGE_ENABLED = 0x00000002;
        public const int ERROR_NOT_ALL_ASSIGNED = 1300;
        public const int ERROR_SERVICE_EXISTS = 1073;
        public const int ERROR_SERVICE_ALREADY_RUNNING = 1056;
        public const uint CREATE_UNICODE_ENVIRONMENT = 0x0400;
        public const uint CREATE_NO_WINDOW = 0x08000000;
        public const uint STARTF_USESHOWWINDOW = 0x00000001;
        public const uint SC_MANAGER_ALL_ACCESS = 0xF003F;
        public const uint SERVICE_ALL_ACCESS = 0xF01FF;
        public const uint SERVICE_WIN32_OWN_PROCESS = 0x00000010;
        public const uint SERVICE_AUTO_START = 0x00000002;
        public const uint SERVICE_ERROR_NORMAL = 0x00000001;
        public const uint SERVICE_CONFIG_DESCRIPTION = 1;
        public const uint SERVICE_CHANGE_CONFIG = 0x0002;
        public const uint SERVICE_QUERY_CONFIG = 0x0001;
        public const uint SERVICE_QUERY_STATUS = 0x0004;
        public const uint SERVICE_START = 0x0010;
        public const uint SERVICE_STOP = 0x0020;
        public const uint SERVICE_CONTROL_STOP = 0x00000001;
        public const uint DELETE = 0x00010000;
        public const int WTS_CURRENT_SERVER_HANDLE = 0;

        public static readonly string[] NeedPrivileges = { "SeTcbPrivilege", "SeAssignPrimaryTokenPrivilege", "SeIncreaseQuotaPrivilege" };

        [StructLayout(LayoutKind.Sequential)]
        public struct LUID { public int Low; public int High; }

        [StructLayout(LayoutKind.Sequential)]
        public struct TOKEN_PRIVILEGES { public int Count; public LUID Luid; public int Attributes; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct STARTUPINFO
        {
            public int cb;
            public IntPtr lpReserved;
            public string lpDesktop;
            public string lpTitle;
            public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
            public short wShowWindow, cbReserved2;
            public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }

        [StructLayout(LayoutKind.Sequential)]
        public struct WTS_SESSION_INFO { public int SessionId; public IntPtr pWinStationName; public int State; }

        [StructLayout(LayoutKind.Sequential)]
        public struct SERVICE_STATUS { public uint dwServiceType, dwCurrentState, dwControlsAccepted, dwWin32ExitCode, dwServiceSpecificExitCode, dwCheckPoint, dwWaitHint; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct SERVICE_DESCRIPTION { public string lpDescription; }

        [DllImport("advapi32.dll", SetLastError = true)]
        public static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

        [DllImport("advapi32.dll", SetLastError = true)]
        public static extern bool DuplicateTokenEx(IntPtr existing, uint access, IntPtr attrs, int impersonationLevel, int tokenType, out IntPtr dup);

        [DllImport("advapi32.dll", SetLastError = true)]
        public static extern bool SetTokenInformation(IntPtr token, int infoClass, ref int info, int len);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool CreateProcessAsUserW(IntPtr token, string app, StringBuilder cmd, IntPtr pa, IntPtr ta, bool inherit,
            uint flags, IntPtr env, string cwd, ref STARTUPINFO si, out PROCESS_INFORMATION pi);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool LookupPrivilegeValue(string system, string name, out LUID luid);

        [DllImport("advapi32.dll", SetLastError = true)]
        public static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref TOKEN_PRIVILEGES newState,
            int len, IntPtr prev, IntPtr retLen);

        [DllImport("wtsapi32.dll", SetLastError = true)]
        public static extern bool WTSEnumerateSessions(IntPtr server, int reserved, int version, out IntPtr info, out int count);

        [DllImport("wtsapi32.dll")]
        public static extern void WTSFreeMemory(IntPtr p);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr h);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr GetThreadDesktop(uint threadId);

        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentThreadId();

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool GetUserObjectInformationW(IntPtr h, int index, StringBuilder buf, int len, out int needed);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetThreadDesktop(IntPtr hDesktop);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool CloseDesktop(IntPtr h);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr OpenSCManagerW(string machine, string db, uint access);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr CreateServiceW(IntPtr scm, string name, string displayName, uint access, uint type,
            uint startType, uint errorControl, string binPath, string loadOrder, IntPtr tagId, string deps, string startName, string password);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr OpenServiceW(IntPtr scm, string name, uint access);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool ChangeServiceConfigW(IntPtr svc, uint type, uint startType, uint errorControl, string binPath,
            string loadOrder, IntPtr tagId, string deps, string startName, string password, string displayName);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool ChangeServiceConfig2W(IntPtr svc, uint infoLevel, ref SERVICE_DESCRIPTION info);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool StartServiceW(IntPtr svc, int argc, IntPtr argv);

        [DllImport("advapi32.dll", SetLastError = true)]
        public static extern bool ControlService(IntPtr svc, uint control, ref SERVICE_STATUS status);

        [DllImport("advapi32.dll", SetLastError = true)]
        public static extern bool DeleteService(IntPtr svc);

        [DllImport("advapi32.dll", SetLastError = true)]
        public static extern bool CloseServiceHandle(IntPtr h);

        public static string DesktopName()
        {
            try
            {
                IntPtr h = GetThreadDesktop(GetCurrentThreadId());
                if (h == IntPtr.Zero) return "?";
                StringBuilder sb = new StringBuilder(260);
                int need;
                return GetUserObjectInformationW(h, 2, sb, sb.Capacity * 2, out need) ? sb.ToString() : "?";
            }
            catch (Exception) { return "?"; }
        }

        /// <summary>当前会话的输入桌面（锁屏时应该是 Winlogon，解锁后是 Default）。</summary>
        public static string ObjectName(IntPtr h)
        {
            if (h == IntPtr.Zero) return "?";
            StringBuilder sb = new StringBuilder(260);
            int need;
            return GetUserObjectInformationW(h, 2, sb, sb.Capacity * 2, out need) ? sb.ToString() : "?";
        }

        public static string InputDesktopName()
        {
            try
            {
                IntPtr h = OpenInputDesktop(0, false, 0x000F01FF);
                if (h == IntPtr.Zero) h = OpenInputDesktop(0, false, 0x0001);
                if (h == IntPtr.Zero) return "<打不开 err=" + Marshal.GetLastWin32Error() + ">";
                try
                {
                    StringBuilder sb = new StringBuilder(260);
                    int need;
                    return GetUserObjectInformationW(h, 2, sb, sb.Capacity * 2, out need) ? sb.ToString() : "<读名失败>";
                }
                finally { CloseDesktop(h); }
            }
            catch (Exception ex) { return "<异常 " + ex.Message + ">"; }
        }

        public static bool EnablePrivileges()
        {
            IntPtr token;
            if (!OpenProcessToken(Process.GetCurrentProcess().Handle, TOKEN_QUERY | TOKEN_ADJUST_PRIVILEGES, out token)) return false;
            try
            {
                bool ok = true;
                foreach (string name in NeedPrivileges)
                {
                    LUID luid;
                    if (!LookupPrivilegeValue(null, name, out luid)) continue;
                    TOKEN_PRIVILEGES tp = new TOKEN_PRIVILEGES();
                    tp.Count = 1;
                    tp.Luid = luid;
                    tp.Attributes = (int)SE_PRIVILEGE_ENABLED;
                    if (!AdjustTokenPrivileges(token, false, ref tp, Marshal.SizeOf(typeof(TOKEN_PRIVILEGES)), IntPtr.Zero, IntPtr.Zero)) ok = false;
                    else if (Marshal.GetLastWin32Error() == ERROR_NOT_ALL_ASSIGNED) ok = false;
                }
                return ok;
            }
            finally { CloseHandle(token); }
        }

        public static int SpawnProcessInSession(string exePath, string args, int sessionId, string desktop, out int error)
        {
            error = 0;
            IntPtr hToken;
            if (!OpenProcessToken(Process.GetCurrentProcess().Handle, TOKEN_QUERY | TOKEN_ADJUST_PRIVILEGES | TOKEN_DUPLICATE | TOKEN_ASSIGN_PRIMARY, out hToken))
            {
                error = Marshal.GetLastWin32Error();
                return 0;
            }
            IntPtr hDup = IntPtr.Zero;
            try
            {
                if (!DuplicateTokenEx(hToken, MAXIMUM_ALLOWED, IntPtr.Zero, SecurityImpersonation, TokenPrimary, out hDup))
                {
                    error = Marshal.GetLastWin32Error();
                    return 0;
                }
                int sid = sessionId;
                if (!SetTokenInformation(hDup, TokenSessionId, ref sid, 4))
                {
                    error = Marshal.GetLastWin32Error();
                    return 0;
                }
                STARTUPINFO si = new STARTUPINFO();
                si.cb = Marshal.SizeOf(typeof(STARTUPINFO));
                si.lpDesktop = desktop;
                si.dwFlags = (int)STARTF_USESHOWWINDOW;
                si.wShowWindow = 0;
                PROCESS_INFORMATION pi;
                StringBuilder cmd = new StringBuilder("\"" + exePath + "\" " + args);
                string cwd = Path.GetDirectoryName(exePath);
                bool ok = CreateProcessAsUserW(hDup, exePath, cmd, IntPtr.Zero, IntPtr.Zero, false,
                    CREATE_UNICODE_ENVIRONMENT | CREATE_NO_WINDOW, IntPtr.Zero, cwd, ref si, out pi);
                if (!ok)
                {
                    error = Marshal.GetLastWin32Error();
                    return 0;
                }
                int pid = pi.dwProcessId;
                CloseHandle(pi.hThread);
                CloseHandle(pi.hProcess);
                return pid;
            }
            finally
            {
                if (hDup != IntPtr.Zero) CloseHandle(hDup);
                CloseHandle(hToken);
            }
        }
    }

    /// <summary>
    /// 让注入线程跟着当前输入桌面走：解锁时呆在 Default（不注入），锁屏 / UAC 时切到 Winlogon（注入）。
    /// SetThreadDesktop 只影响调用线程，所以必须在引擎的轮询线程里调用 Check()。
    /// </summary>
    internal sealed class InputDesktopGate
    {
        private IntPtr attachedHandle;
        private string attachedName = "Default";
        private IntPtr pendingHandle;
        private string pendingName = "";
        private bool leaving;
        private DateTime nextCheck = DateTime.MinValue;
        private DateTime nextFailLog = DateTime.MinValue;

        public bool Check()
        {
            try
            {
                DateTime now = DateTime.UtcNow;
                if (!leaving && now >= nextCheck)
                {
                    nextCheck = now.AddMilliseconds(200);
                    IntPtr h = LockNative.OpenInputDesktop(0, false, 0x000F01FF);
                    if (h == IntPtr.Zero) h = LockNative.OpenInputDesktop(0, false, 0x0001);
                    if (h == IntPtr.Zero)
                    {
                        LogFail("OpenInputDesktop 失败 err=" + Marshal.GetLastWin32Error());
                    }
                    else
                    {
                        string name = LockNative.ObjectName(h);
                        if (name == attachedName)
                        {
                            LockNative.CloseDesktop(h);
                        }
                        else if (attachedName == "Winlogon" && name != "Winlogon")
                        {
                            // 要离开 Winlogon：先让这一帧在 Winlogon 上松开按键，下一帧再切走
                            pendingHandle = h;
                            pendingName = name;
                            leaving = true;
                        }
                        else
                        {
                            SwitchTo(h, name);
                        }
                    }
                }

                if (leaving)
                {
                    // 上一帧已经松过键了，现在切到新的输入桌面
                    IntPtr h = pendingHandle;
                    string name = pendingName;
                    pendingHandle = IntPtr.Zero;
                    leaving = false;
                    if (h != IntPtr.Zero) SwitchTo(h, name);
                    return false;
                }

                return attachedName == "Winlogon";
            }
            catch (Exception ex)
            {
                LogFail("切换桌面异常 " + ex.Message);
                return false;
            }
        }

        private void SwitchTo(IntPtr h, string name)
        {
            if (!LockNative.SetThreadDesktop(h))
            {
                LogFail("SetThreadDesktop(" + name + ") 失败 err=" + Marshal.GetLastWin32Error());
                LockNative.CloseDesktop(h);
                return;
            }
            IntPtr old = attachedHandle;
            string oldName = attachedName;
            attachedHandle = h;
            attachedName = name;
            if (old != IntPtr.Zero) LockNative.CloseDesktop(old);
            LockLog.Write("注入桌面切换：" + oldName + " → " + name);
        }

        private void LogFail(string text)
        {
            DateTime now = DateTime.UtcNow;
            if ((now - nextFailLog).TotalMilliseconds < 3000) return;
            nextFailLog = now;
            LockLog.Write("桌面门控：" + text);
        }
    }

    /// <summary>LocalSystem 服务：给每个活动会话的 Default 桌面养一个 SYSTEM 辅助进程，由它跟着输入桌面切到 Winlogon。</summary>
    internal sealed class LockService : ServiceBase
    {
        private readonly string exePath;
        private readonly string configPath;
        private readonly Dictionary<int, int> helpers = new Dictionary<int, int>();
        private Thread thread;
        private volatile bool running;
        private DateTime configTime = DateTime.MinValue;

        public LockService(string exe, string config)
        {
            exePath = exe;
            configPath = config;
            ServiceName = LockServiceManager.ServiceName;
            CanStop = true;
            CanShutdown = true;
            AutoLog = true;
        }

        protected override void OnStart(string[] args)
        {
            LockLog.Write("服务启动：exe=" + exePath + "，config=" + configPath);
            try { if (File.Exists(configPath)) configTime = File.GetLastWriteTimeUtc(configPath); } catch (Exception) { }
            running = true;
            thread = new Thread(Monitor);
            thread.IsBackground = true;
            thread.Name = "lock-monitor";
            thread.Start();
        }

        protected override void OnStop()
        {
            running = false;
            if (thread != null) thread.Join(2500);
            thread = null;
            KillAll();
            LockLog.Write("服务停止");
        }

        protected override void OnShutdown()
        {
            OnStop();
            base.OnShutdown();
        }

        private void Monitor()
        {
            LockLog.Write("服务监视开始，提权=" + LockNative.EnablePrivileges());
            while (running)
            {
                try
                {
                    DateTime t = File.Exists(configPath) ? File.GetLastWriteTimeUtc(configPath) : DateTime.MinValue;
                    if (t != configTime)
                    {
                        configTime = t;
                        LockLog.Write("配置有变化，重启锁屏辅助");
                        KillAll();
                    }

                    Dictionary<int, int> seen = new Dictionary<int, int>();
                    IntPtr ptr;
                    int count;
                    if (LockNative.WTSEnumerateSessions(IntPtr.Zero, 0, 1, out ptr, out count))
                    {
                        try
                        {
                            int size = Marshal.SizeOf(typeof(LockNative.WTS_SESSION_INFO));
                            for (int i = 0; i < count; i++)
                            {
                                LockNative.WTS_SESSION_INFO si = (LockNative.WTS_SESSION_INFO)Marshal.PtrToStructure(
                                    new IntPtr(ptr.ToInt64() + i * size), typeof(LockNative.WTS_SESSION_INFO));
                                if (si.SessionId <= 0 || si.State != 0) continue;   // WTSActive = 0
                                int pid;
                                if (helpers.TryGetValue(si.SessionId, out pid) && Alive(pid, si.SessionId))
                                {
                                    seen[si.SessionId] = pid;
                                    continue;
                                }
                                int err;
                                int newPid = LockNative.SpawnProcessInSession(exePath, "--lock-helper --config \"" + configPath + "\"",
                                    si.SessionId, "WinSta0\\Default", out err);
                                if (newPid > 0)
                                {
                                    seen[si.SessionId] = newPid;
                                    LockLog.Write("会话 " + si.SessionId + " 启动锁屏辅助 pid=" + newPid);
                                }
                                else if (err != 0)
                                {
                                    LockLog.Write("会话 " + si.SessionId + " 启动锁屏辅助失败 err=" + err);
                                }
                            }
                        }
                        finally { LockNative.WTSFreeMemory(ptr); }
                    }

                    // 断开连接的会话（比如 iPad 断了 RDP）保留辅助进程，重连时正好还在；
                    // 只清理已经结束的进程，以及换了 pid 的旧进程。
                    List<int> old = new List<int>(helpers.Keys);
                    foreach (int s in old)
                    {
                        int pid;
                        if (seen.TryGetValue(s, out pid) && pid == helpers[s]) continue;
                        int oldPid = helpers[s];
                        if (Alive(oldPid, s))
                        {
                            if (seen.ContainsKey(s)) Kill(oldPid, s);
                            else continue;   // 会话没在 Active 列表里：保留
                        }
                        helpers.Remove(s);
                    }
                    foreach (KeyValuePair<int, int> kv in seen) helpers[kv.Key] = kv.Value;
                }
                catch (Exception ex)
                {
                    LockLog.Write("服务监视异常：" + ex.GetType().Name + " " + ex.Message);
                }
                for (int i = 0; i < 15 && running; i++) Thread.Sleep(100);
            }
        }

        private static bool Alive(int pid, int sessionId)
        {
            try
            {
                Process p = Process.GetProcessById(pid);
                return !p.HasExited && p.SessionId == sessionId && p.ProcessName == "GamepadMouse";
            }
            catch (Exception) { return false; }
        }

        private static void Kill(int pid, int sessionId)
        {
            try
            {
                Process p = Process.GetProcessById(pid);
                if (!p.HasExited && p.SessionId == sessionId && p.ProcessName == "GamepadMouse") p.Kill();
            }
            catch (Exception) { }
        }

        private void KillAll()
        {
            foreach (KeyValuePair<int, int> kv in new List<KeyValuePair<int, int>>(helpers)) Kill(kv.Value, kv.Key);
            helpers.Clear();
        }
    }

    /// <summary>锁屏辅助进程：运行在某个会话的 Winlogon 桌面上，直接用同一套引擎注入鼠标。</summary>
    internal static class LockHelper
    {
        public static int Run(string configPath)
        {
            int sessionId = Process.GetCurrentProcess().SessionId;
            bool created;
            Mutex mutex = new Mutex(true, "Global\\GamepadMouseLockHelper_" + sessionId, out created);
            if (!created)
            {
                LockLog.Write("锁屏辅助：本会话已有实例，退出");
                return 0;
            }
            LockLog.Write("锁屏辅助启动：会话=" + sessionId + "，桌面=" + LockNative.DesktopName() + "，config=" + configPath);
            ApplyConfigForHelper();
            try
            {
                while (true)
                {
                    Config cfg;
                    try
                    {
                        cfg = Config.Load(configPath, true);
                    }
                    catch (Exception ex)
                    {
                        LockLog.Write("锁屏辅助读配置失败：" + ex.Message);
                        Thread.Sleep(2000);
                        continue;
                    }
                    // 锁屏辅助监听本机 127.0.0.1 的「锁屏端口」，收普通实例送来的手柄状态；
                    // 没人送的时候就退回自己直接读手柄（在 Winlogon 桌面上能读到的话）。
                    cfg.RemotePort = Engine.LockRelayPort(cfg);
                    cfg.RemoteMode = "recv";
                    cfg.AutoRdpRelay = false;
                    cfg.RemoteHost = "";
                    cfg.GameMode.SuppressDuringGame = false;
                    cfg.Sanitize();

                    DateTime stamp = File.Exists(configPath) ? File.GetLastWriteTimeUtc(configPath) : DateTime.MinValue;
                    Engine engine = new Engine(cfg);
                    engine.RemoteListenLoopbackOnly = true;
                    engine.AllowExit = false;
                    engine.DesktopGate = new InputDesktopGate().Check;
                    Mouse.DebugLog = delegate(string m) { LockLog.Write("注入：" + m); };
                    engine.Log += delegate(string m) { LockLog.Write("锁屏引擎：" + m); };
                    engine.Start();
                    LockLog.Write("锁屏引擎已启动：模式=本地手柄，桌面=" + LockNative.DesktopName());
                    bool lastConnected = false;
                    bool first = true;
                    int checkNo = 0;
                    DateTime nextCheck = DateTime.UtcNow;
                    while (engine.Running)
                    {
                        if (DateTime.UtcNow >= nextCheck)
                        {
                            nextCheck = DateTime.UtcNow.AddSeconds(2);
                            checkNo++;
                            if (first || engine.Connected != lastConnected)
                            {
                                first = false;
                                lastConnected = engine.Connected;
                                LockLog.Write("手柄连接=" + lastConnected + "，后端=" + engine.Backend + "，设备=" + engine.Device);
                            }
                            if (checkNo % 15 == 0)
                            {
                                Mouse ml = engine.MouseLayer;
                                LockLog.Write("状态：桌面=" + LockNative.DesktopName() + "，输入桌面=" + LockNative.InputDesktopName()
                                    + "，连接=" + engine.Connected + "，后端=" + engine.Backend
                                    + "，左杆=" + engine.LiveMoveX.ToString("0.00") + "," + engine.LiveMoveY.ToString("0.00")
                                    + "，右杆=" + engine.LiveScrollX.ToString("0.00") + "," + engine.LiveScrollY.ToString("0.00")
                                    + "，暂停=" + engine.Paused
                                    + "，移动成功/失败=" + ml.RealMoveOk + "/" + ml.RealMoveFail
                                    + "，按键成功/失败=" + ml.RealSendOk + "/" + ml.RealSendFail);
                            }
                            DateTime now = File.Exists(configPath) ? File.GetLastWriteTimeUtc(configPath) : DateTime.MinValue;
                            if (now != stamp) { LockLog.Write("锁屏辅助发现配置变化，重启引擎"); break; }
                        }
                        Thread.Sleep(200);
                    }
                    engine.Dispose();
                    Thread.Sleep(500);
                }
            }
            catch (Exception ex)
            {
                LockLog.Write("锁屏辅助异常：" + ex.GetType().Name + " " + ex.Message);
                return 1;
            }
        }

        private static void ApplyConfigForHelper()
        {
            // 占位：helper 目前不需要额外设置；保留便于以后扩展
        }
    }

    /// <summary>安装 / 卸载 / 查询锁屏服务。安装需要管理员权限。</summary>
    internal static class LockServiceManager
    {
        public const string ServiceName = "GamepadMouseLock";
        public const string DisplayName = "手柄当鼠标锁屏接管";
        public const string Description = "在手柄当鼠标里让手柄控制锁屏、登录界面和 UAC 提示。由 LocalSystem 服务在 Winlogon 桌面运行辅助进程。";

        public static string State()
        {
            try
            {
                using (ServiceController sc = new ServiceController(ServiceName))
                {
                    switch (sc.Status)
                    {
                        case ServiceControllerStatus.Running: return "running";
                        case ServiceControllerStatus.Stopped: return "stopped";
                        case ServiceControllerStatus.StartPending: return "starting";
                        case ServiceControllerStatus.StopPending: return "stopping";
                        default: return sc.Status.ToString().ToLowerInvariant();
                    }
                }
            }
            catch (InvalidOperationException) { return "missing"; }
            catch (Exception) { return "unknown"; }
        }

        public static bool IsInstalled() { string s = State(); return s != "missing" && s != "unknown"; }

        public static string StateText()
        {
            string s = State();
            if (s == "running") return "已启用（服务运行中）";
            if (s == "stopped") return "已安装但没在运行（点一下重新启用）";
            if (s == "missing") return "未启用";
            if (s == "starting") return "正在启动…";
            if (s == "stopping") return "正在停止…";
            return "状态未知（" + s + "）";
        }

        public static string ServiceBinPath(string exePath, string configPath)
        {
            return "\"" + exePath + "\" --service --config \"" + configPath + "\"";
        }

        public static bool Install(string exePath, string configPath, out string message)
        {
            message = "";
            string bin = ServiceBinPath(exePath, configPath);
            IntPtr scm = LockNative.OpenSCManagerW(null, null, LockNative.SC_MANAGER_ALL_ACCESS);
            if (scm == IntPtr.Zero)
            {
                message = "打不开服务管理器，需要管理员权限（错误 " + Marshal.GetLastWin32Error() + "）";
                return false;
            }
            IntPtr svc = IntPtr.Zero;
            try
            {
                svc = LockNative.OpenServiceW(scm, ServiceName, LockNative.SERVICE_ALL_ACCESS);
                if (svc == IntPtr.Zero)
                {
                    int err = Marshal.GetLastWin32Error();
                    if (err != 1060) { message = "打开已有服务失败（错误 " + err + "）"; return false; }
                    svc = LockNative.CreateServiceW(scm, ServiceName, DisplayName, LockNative.SERVICE_ALL_ACCESS,
                        LockNative.SERVICE_WIN32_OWN_PROCESS, LockNative.SERVICE_AUTO_START, LockNative.SERVICE_ERROR_NORMAL,
                        bin, null, IntPtr.Zero, null, null, null);
                    if (svc == IntPtr.Zero)
                    {
                        message = "创建服务失败（错误 " + Marshal.GetLastWin32Error() + "）";
                        return false;
                    }
                }
                else
                {
                    // 已存在：先停掉再更新命令行
                    LockNative.SERVICE_STATUS st = new LockNative.SERVICE_STATUS();
                    if (LockNative.ControlService(svc, LockNative.SERVICE_CONTROL_STOP, ref st) || Marshal.GetLastWin32Error() == 1062)
                    {
                        for (int i = 0; i < 30; i++)
                        {
                            LockNative.ControlService(svc, 0, ref st);
                            if (st.dwCurrentState == 1) break;
                            Thread.Sleep(200);
                        }
                    }
                    LockNative.ChangeServiceConfigW(svc, LockNative.SERVICE_WIN32_OWN_PROCESS, LockNative.SERVICE_AUTO_START,
                        LockNative.SERVICE_ERROR_NORMAL, bin, null, IntPtr.Zero, null, null, null, DisplayName);
                }

                LockNative.SERVICE_DESCRIPTION desc = new LockNative.SERVICE_DESCRIPTION();
                desc.lpDescription = Description;
                LockNative.ChangeServiceConfig2W(svc, LockNative.SERVICE_CONFIG_DESCRIPTION, ref desc);

                if (!LockNative.StartServiceW(svc, 0, IntPtr.Zero))
                {
                    int err = Marshal.GetLastWin32Error();
                    if (err != LockNative.ERROR_SERVICE_ALREADY_RUNNING)
                    {
                        message = "服务已安装，但启动失败（错误 " + err + "）";
                        return false;
                    }
                }
                message = "锁屏接管已启用（服务 " + ServiceName + "）";
                return true;
            }
            finally
            {
                if (svc != IntPtr.Zero) LockNative.CloseServiceHandle(svc);
                LockNative.CloseServiceHandle(scm);
            }
        }

        public static bool Uninstall(out string message)
        {
            message = "";
            IntPtr scm = LockNative.OpenSCManagerW(null, null, LockNative.SC_MANAGER_ALL_ACCESS);
            if (scm == IntPtr.Zero)
            {
                message = "打不开服务管理器，需要管理员权限（错误 " + Marshal.GetLastWin32Error() + "）";
                return false;
            }
            IntPtr svc = IntPtr.Zero;
            try
            {
                svc = LockNative.OpenServiceW(scm, ServiceName, LockNative.SERVICE_STOP | LockNative.DELETE | LockNative.SERVICE_QUERY_STATUS);
                if (svc == IntPtr.Zero)
                {
                    int err = Marshal.GetLastWin32Error();
                    if (err == 1060) { message = "锁屏接管本来就没安装"; return true; }
                    message = "打开服务失败（错误 " + err + "）";
                    return false;
                }
                LockNative.SERVICE_STATUS st = new LockNative.SERVICE_STATUS();
                if (LockNative.ControlService(svc, LockNative.SERVICE_CONTROL_STOP, ref st))
                {
                    for (int i = 0; i < 30; i++)
                    {
                        LockNative.ControlService(svc, 0, ref st);
                        if (st.dwCurrentState == 1) break;
                        Thread.Sleep(200);
                    }
                }
                if (!LockNative.DeleteService(svc))
                {
                    message = "删除服务失败（错误 " + Marshal.GetLastWin32Error() + "）";
                    return false;
                }
                message = "锁屏接管已关闭（服务已卸载）";
                return true;
            }
            finally
            {
                if (svc != IntPtr.Zero) LockNative.CloseServiceHandle(svc);
                LockNative.CloseServiceHandle(scm);
            }
        }

        public static int RunCli(string action, string exePath, string configPath)
        {
            string a = (action ?? "").Trim().ToLowerInvariant();
            string msg;
            if (a == "install" || a == "enable")
            {
                bool ok = Install(exePath, configPath, out msg);
                if (ok) ConsoleHelper.Info(msg); else ConsoleHelper.Error(msg);
                return ok ? 0 : 1;
            }
            if (a == "uninstall" || a == "disable")
            {
                bool ok = Uninstall(out msg);
                if (ok) ConsoleHelper.Info(msg); else ConsoleHelper.Error(msg);
                return ok ? 0 : 1;
            }
            if (a == "status")
            {
                ConsoleHelper.Info("锁屏接管：" + StateText());
                string tail = LockLog.Tail(1200);
                if (tail.Length > 0) ConsoleHelper.Info("最近日志：\r\n" + tail);
                return 0;
            }
            if (a == "log")
            {
                ConsoleHelper.Info(LockLog.Tail(6000));
                return 0;
            }
            ConsoleHelper.Error("未知的 --lock-service 动作：" + action + "（可用 install / uninstall / status / log）");
            return 2;
        }
    }
}

