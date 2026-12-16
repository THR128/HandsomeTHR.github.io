using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace GamepadMouse
{
    internal sealed class Options
    {
        public bool Help;
        public bool List;
        public bool Monitor;
        public bool SelfTest;
        public bool WriteConfig;
        public bool DryRun;
        public bool Ui;
        public bool GameCheck;
        public bool StartMinimized;
        public bool Service;
        public bool LockHelper;
        public string LockService;
        public bool RemoteRecv;
        public string RemoteSendHost;
        public int RemotePort = int.MinValue;
        public string Backend;
        public int DeviceIndex = int.MinValue;
        public int PollHz = int.MinValue;
        public double Sensitivity = double.NaN;
        public double Speed = double.NaN;
        public double Seconds = double.NaN;
        public string ConfigPath;

        public readonly List<string> Errors = new List<string>();

        public static Options Parse(string[] args)
        {
            Options o = new Options();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                string inline = null;
                int eq = a.IndexOf('=');
                if (a.StartsWith("--", StringComparison.Ordinal) && eq > 0)
                {
                    inline = a.Substring(eq + 1);
                    a = a.Substring(0, eq);
                }

                switch (a.ToLowerInvariant())
                {
                    case "-h":
                    case "--help":
                        o.Help = true;
                        break;
                    case "--list":
                        o.List = true;
                        break;
                    case "--monitor":
                        o.Monitor = true;
                        break;
                    case "--selftest":
                        o.SelfTest = true;
                        break;
                    case "--write-config":
                        o.WriteConfig = true;
                        break;
                    case "--dry-run":
                        o.DryRun = true;
                        break;
                    case "--ui":
                        o.Ui = true;
                        break;
                    case "--gamecheck":
                        o.GameCheck = true;
                        break;
                    case "--start-minimized":
                    case "--minimized":
                        o.StartMinimized = true;
                        break;
                    case "--service":
                        o.Service = true;
                        break;
                    case "--lock-helper":
                        o.LockHelper = true;
                        break;
                    case "--lock-service":
                        {
                            string v = inline ?? Next(args, ref i);
                            if (v == null) o.Errors.Add("--lock-service 需要 install / uninstall / status / log");
                            else o.LockService = v;
                        }
                        break;
                    case "--remote-recv":
                        o.RemoteRecv = true;
                        break;
                    case "--remote-send":
                        {
                            string v = inline ?? Next(args, ref i);
                            if (v == null) o.Errors.Add("--remote-send 需要远端地址，例如 192.168.1.50 或 192.168.1.50:50505");
                            else o.RemoteSendHost = v;
                        }
                        break;
                    case "--remote-port":
                        {
                            string v = inline ?? Next(args, ref i);
                            int n;
                            if (v != null && int.TryParse(v, System.Globalization.NumberStyles.Integer,
                                    System.Globalization.CultureInfo.InvariantCulture, out n)) o.RemotePort = n;
                            else o.Errors.Add("--remote-port 需要一个整数（1~65535）");
                        }
                        break;
                    case "--config":
                        {
                            string v = inline ?? Next(args, ref i);
                            if (v == null) o.Errors.Add("--config 需要一个文件路径");
                            else o.ConfigPath = v;
                        }
                        break;
                    case "--backend":
                        {
                            string v = inline ?? Next(args, ref i);
                            if (v == null) o.Errors.Add("--backend 需要 auto / xinput / winmm");
                            else o.Backend = v;
                        }
                        break;
                    case "--device":
                        {
                            string v = inline ?? Next(args, ref i);
                            int n;
                            if (v != null && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) o.DeviceIndex = n;
                            else o.Errors.Add("--device 需要一个整数（槽位/设备号，-1 表示自动）");
                        }
                        break;
                    case "--poll-hz":
                        {
                            string v = inline ?? Next(args, ref i);
                            int n;
                            if (v != null && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) o.PollHz = n;
                            else o.Errors.Add("--poll-hz 需要一个整数");
                        }
                        break;
                    case "--sensitivity":
                        {
                            string v = inline ?? Next(args, ref i);
                            double d;
                            if (v != null && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) o.Sensitivity = d;
                            else o.Errors.Add("--sensitivity 需要一个数字，例如 1.5");
                        }
                        break;
                    case "--speed":
                        {
                            string v = inline ?? Next(args, ref i);
                            double d;
                            if (v != null && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) o.Speed = d;
                            else o.Errors.Add("--speed 需要一个数字（像素/秒），例如 2000");
                        }
                        break;
                    case "--seconds":
                        {
                            string v = inline ?? Next(args, ref i);
                            double d;
                            if (v != null && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) o.Seconds = d;
                            else o.Errors.Add("--seconds 需要一个数字，例如 10");
                        }
                        break;
                    default:
                        o.Errors.Add("无法识别的参数：" + args[i]);
                        break;
                }
            }
            return o;
        }

        private static string Next(string[] args, ref int i)
        {
            if (i + 1 >= args.Length) return null;
            i++;
            return args[i];
        }
    }

    internal static class ConsoleHelper
    {
        /// <summary>
        /// 这是个 GUI 子系统程序（winexe），本身不带控制台。命令行模式下：
        /// 父进程给了 stdout 句柄（重定向/管道）就直接用，否则附着到父控制台。
        /// </summary>
        public static void Init()
        {
            IntPtr h = Native.GetStdHandle(-11);
            bool hasHandle = h != IntPtr.Zero && h.ToInt64() != -1;
            if (!hasHandle) Native.AttachConsole(-1);

            try
            {
                StreamWriter w = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
                w.AutoFlush = true;
                Console.SetOut(w);
                Console.SetError(w);
            }
            catch (Exception) { }
        }

        private static void Write(string prefix, string text, ConsoleColor color)
        {
            bool colored = false;
            try { colored = !Console.IsOutputRedirected; } catch (Exception) { }
            if (colored) Console.ForegroundColor = color;
            Console.WriteLine(prefix + text);
            if (colored) Console.ResetColor();
        }

        public static void Line(string text) { Write("", text, ConsoleColor.Gray); }
        public static void Info(string text) { Write("", text, ConsoleColor.Gray); }
        public static void Warn(string text) { Write("[提示] ", text, ConsoleColor.Yellow); }
        public static void Error(string text) { Write("[错误] ", text, ConsoleColor.Red); }
    }

    internal static class Program
    {
        private static volatile bool cancelRequested;

        [STAThread]
        private static int Main(string[] args)
        {
            Options opt = Options.Parse(args);

            // 服务 / 锁屏辅助 / 服务管理：不进界面，也不走普通控制台初始化
            if (opt.Service)
            {
                string svcCfg = opt.ConfigPath ?? DefaultConfigPath();
                ServiceBase.Run(new LockService(Assembly.GetExecutingAssembly().Location, svcCfg));
                return 0;
            }
            if (opt.LockHelper)
            {
                return LockHelper.Run(opt.ConfigPath ?? DefaultConfigPath());
            }
            if (!string.IsNullOrEmpty(opt.LockService))
            {
                ConsoleHelper.Init();
                return LockServiceManager.RunCli(opt.LockService, Assembly.GetExecutingAssembly().Location,
                    opt.ConfigPath ?? DefaultConfigPath());
            }

            // 只有"纯命令行动作"才走控制台；--config / --backend 这类也算界面参数
            bool cliAction = opt.Help || opt.List || opt.Monitor || opt.SelfTest
                             || opt.GameCheck || opt.WriteConfig
                             || opt.DryRun || !double.IsNaN(opt.Seconds);
            bool uiMode = opt.Ui || (!cliAction && opt.Errors.Count == 0);

            if (uiMode)
            {
                return RunUi(opt);
            }

            ConsoleHelper.Init();

            if (opt.Help)
            {
                PrintUsage();
                return 0;
            }
            if (opt.Errors.Count > 0)
            {
                foreach (string e in opt.Errors) ConsoleHelper.Error(e);
                Console.WriteLine();
                PrintUsage();
                return 2;
            }

            string configPath = opt.ConfigPath ?? DefaultConfigPath();
            Config cfg = Config.Load(configPath, true);

            if (opt.Backend != null) cfg.Backend = opt.Backend;
            if (opt.DeviceIndex != int.MinValue) cfg.DeviceIndex = opt.DeviceIndex;
            if (opt.PollHz != int.MinValue) cfg.PollHz = opt.PollHz;
            if (!double.IsNaN(opt.Sensitivity)) cfg.Sensitivity = opt.Sensitivity;
            if (!double.IsNaN(opt.Speed)) cfg.MaxSpeed = opt.Speed;

            if (opt.RemoteRecv) cfg.RemoteMode = "recv";
            if (opt.RemoteSendHost != null)
            {
                string h = opt.RemoteSendHost.Trim();
                int p;
                int colon = h.LastIndexOf(':');
                if (colon > 0 && int.TryParse(h.Substring(colon + 1), System.Globalization.NumberStyles.Integer,
                        System.Globalization.CultureInfo.InvariantCulture, out p))
                {
                    h = h.Substring(0, colon);
                    cfg.RemotePort = p;
                }
                cfg.RemoteHost = h;
                cfg.RemoteMode = "send";
            }
            if (opt.RemotePort != int.MinValue) cfg.RemotePort = opt.RemotePort;

            cfg.Sanitize();

            foreach (string w in cfg.Warnings) ConsoleHelper.Warn(w);

            if (opt.WriteConfig)
            {
                try
                {
                    File.WriteAllText(configPath, cfg.ToJson(), new UTF8Encoding(false));
                    ConsoleHelper.Info("配置已写入：" + configPath);
                }
                catch (Exception ex)
                {
                    ConsoleHelper.Error("写入配置失败：" + ex.Message);
                    return 1;
                }
            }

            if (opt.List)
            {
                PrintList();
                return 0;
            }
            if (opt.SelfTest)
            {
                return SelfTest.Run(cfg, configPath);
            }
            if (opt.Monitor)
            {
                return RunMonitor(cfg, opt.Seconds);
            }
            if (opt.GameCheck)
            {
                PrintGameCheck(cfg);
                return 0;
            }
            if (opt.WriteConfig && !opt.List && !opt.SelfTest && !opt.Monitor)
            {
                return 0;
            }

            return RunLoop(cfg, configPath, opt.Seconds, opt.DryRun);
        }

        private static int RunUi(Options opt)
        {
            string configPath = opt.ConfigPath ?? DefaultConfigPath();
            try
            {
                Config cfg = Config.Load(configPath, true);

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                using (MainForm form = new MainForm(cfg, configPath, opt.StartMinimized))
                {
                    Application.Run(form);
                }
                return 0;
            }
            catch (Exception ex)
            {
                // GUI 子系统没有控制台，异常必须弹出来，不能悄悄死掉
                try
                {
                    MessageBox.Show("启动失败：\n" + ex.GetType().Name + ": " + ex.Message
                        + "\n\n配置：" + configPath, "手柄当鼠标",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                catch (Exception) { }
                return 1;
            }
        }

        private static string DefaultConfigPath()
        {            string dir = null;
            try { dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location); }
            catch (Exception) { }
            if (string.IsNullOrEmpty(dir)) dir = Environment.CurrentDirectory;
            return Path.Combine(dir, "config.json");
        }

        private static void PrintUsage()
        {
            Console.WriteLine("手柄当鼠标（GamepadMouse）");
            Console.WriteLine();
            Console.WriteLine("用法：GamepadMouse.exe [选项]");
            Console.WriteLine();
            Console.WriteLine("  （无选项）        打开图形界面");
            Console.WriteLine("  --ui              打开图形界面");
            Console.WriteLine("  --list            列出手柄后端与已连接设备");
            Console.WriteLine("  --monitor         监视模式：实时打印摇杆与按键，排查映射用");
            Console.WriteLine("  --gamecheck       看游戏模式现在判定成什么、依据是什么");
            Console.WriteLine("  --remote-recv     远程桥接收端：在被控电脑上监听（默认端口 50505）");
            Console.WriteLine("  --remote-send <host[:port]>  远程桥发送端：把本机手柄发给远端");
            Console.WriteLine("  --remote-port <n> 远程桥端口（默认 50505）");
            Console.WriteLine("  --start-minimized 启动后只驻留托盘，不弹窗口（开机自启用）");
            Console.WriteLine("  --lock-service install|uninstall|status|log  锁屏/登录界面接管（需管理员）");
            Console.WriteLine("  --selftest        自检：结构体、注入、死区、滚轮、按键、配置");
            Console.WriteLine("  --write-config    写出配置文件后退出");
            Console.WriteLine("  --config <路径>   指定配置文件（默认 exe 同目录 config.json）");
            Console.WriteLine("  --backend <name>  auto | xinput | winmm");
            Console.WriteLine("  --device <n>      指定槽位/设备号，-1 自动");
            Console.WriteLine("  --sensitivity <x> 起始灵敏度倍率");
            Console.WriteLine("  --speed <n>       满杆速度（像素/秒）");
            Console.WriteLine("  --poll-hz <n>     轮询频率（默认 200）");
            Console.WriteLine("  --seconds <n>     跑 N 秒后自动退出（也适用于监视模式）");
            Console.WriteLine("  --dry-run         真机跑但不真的动鼠标，只看日志");
            Console.WriteLine("  -h, --help        显示本帮助");
            Console.WriteLine();
            Console.WriteLine("运行中：Ctrl+C 退出；手柄 Start 按住 0.8 秒也会退出。");
        }

        private static void PrintGameCheck(Config cfg)
        {
            int state = 0;
            int hr = 1;
            try { hr = Native.SHQueryUserNotificationState(out state); }
            catch (Exception) { }

            IntPtr fg = Native.GetForegroundWindow();
            string proc = GameDetector.ProcessNameOfWindow(fg);
            bool fullscreen = GameDetector.IsFullscreenWindow(fg);

            string reason;
            bool active = GameDetector.Decide(state == 3, fullscreen, proc, cfg, out reason);

            ConsoleHelper.Info("== 游戏模式探测 ==");
            ConsoleHelper.Info("SHQueryUserNotificationState = " + state
                + (hr == 0 ? "" : "（调用失败 hr=" + hr + "）")
                + (state == 3 ? "，处于独占全屏 D3D" : ""));
            ConsoleHelper.Info("前台进程：" + (proc.Length == 0 ? "（读不到）" : proc));
            ConsoleHelper.Info("全屏窗口：" + (fullscreen ? "是" : "否"));
            ConsoleHelper.Info("游戏列表：" + (cfg.GameMode.GameProcesses.Length == 0
                ? "（空）" : string.Join(", ", cfg.GameMode.GameProcesses)));
            ConsoleHelper.Info("忽略列表：" + string.Join(", ", cfg.GameMode.IgnoreProcesses));
            ConsoleHelper.Info("开关：enabled=" + cfg.GameMode.Enabled
                + "，D3D 全屏=" + cfg.GameMode.DetectD3DFullscreen
                + "，无边框全屏=" + cfg.GameMode.DetectBorderlessFullscreen
                + "，游戏中让路=" + cfg.GameMode.SuppressDuringGame);
            ConsoleHelper.Info("判定：" + (active ? "游戏进行中 → 手柄让路" : "不是游戏 → 正常接管"));
            if (reason.Length > 0) ConsoleHelper.Info("依据：" + reason);
            ConsoleHelper.Info("");
            ConsoleHelper.Info("误判就往 config.json 的 gameMode.gameProcesses / ignoreProcesses 里加进程名。");
        }

        private static void PrintList()        {
            Console.WriteLine("== 已注册的手柄后端 ==");
            foreach (string line in XInputBackend.Probe()) Console.WriteLine(line);
            Console.WriteLine();
            foreach (string line in WinmmBackend.Probe()) Console.WriteLine(line);
            Console.WriteLine();
            Console.WriteLine("提示：--backend 固定后端；--device 指定槽位；不指定则自动挑第一个。");
        }

        private static string Describe(PadState st, double seconds)
        {
            List<string> names = new List<string>(st.Buttons.Keys);
            names.Sort(StringComparer.OrdinalIgnoreCase);
            string buttons = names.Count == 0 ? "-" : string.Join(" ", names.ToArray());

            return string.Format(
                CultureInfo.InvariantCulture,
                "{0,6:0.00}s {1,-7} pkt {2,-6} 左杆 {3,5:0.00},{4,5:0.00}  右杆 {5,5:0.00},{6,5:0.00}  键 {7}",
                seconds, st.Backend, st.Packet, st.MoveX, st.MoveY, st.ScrollX, st.ScrollY, buttons);
        }

        private static int RunMonitor(Config cfg, double seconds)
        {
            PadManager pads = new PadManager(cfg);
            PadState st = new PadState();
            Stopwatch sw = Stopwatch.StartNew();
            double nextPrint = 0;
            string lastMsg = "";

            ConsoleHelper.Info("监视模式：动动摇杆、按按键，Ctrl+C 结束"
                + (double.IsNaN(seconds) ? "" : "（" + seconds.ToString("0.#", CultureInfo.InvariantCulture) + " 秒后自动结束）"));

            while (!cancelRequested)
            {
                bool ok = pads.Poll(st);
                string msg = pads.TakeMessage();
                if (msg.Length > 0 && msg != lastMsg) { ConsoleHelper.Info(msg); lastMsg = msg; }
                if (msg.Length == 0) lastMsg = "";

                double t = sw.Elapsed.TotalSeconds;
                if (!double.IsNaN(seconds) && t >= seconds) break;

                if (ok && t >= nextPrint)
                {
                    nextPrint = t + 0.2;
                    Console.WriteLine(Describe(st, t));
                }
                Thread.Sleep(20);
            }
            return 0;
        }

        private static int RunLoop(Config cfg, string configPath, double seconds, bool dryRun)
        {
            Console.CancelKeyPress += delegate(object sender, ConsoleCancelEventArgs e)
            {
                e.Cancel = true;
                cancelRequested = true;
            };

            ConsoleHelper.Info("== 手柄当鼠标 ==");
            ConsoleHelper.Info("配置：" + configPath);
            ConsoleHelper.Info("后端：" + cfg.Backend + "（auto = 先 XInput，找不到再 WinMM）");
            ConsoleHelper.Info("左摇杆 = 移动光标    右摇杆 = 滚轮");
            ConsoleHelper.Info("按键：" + BindSummary(cfg));
            ConsoleHelper.Info("灵敏度 " + cfg.Sensitivity.ToString("0.00", CultureInfo.InvariantCulture)
                + "，满杆 " + (cfg.MaxSpeed * cfg.Sensitivity).ToString("0", CultureInfo.InvariantCulture) + " px/s");
            ConsoleHelper.Info("提示：不带参数直接运行会打开图形界面，界面上点「改」就能重绑按键。");
            if (dryRun) ConsoleHelper.Warn("试运行模式：只打日志，不会真的移动光标或点击。");
            if (cfg.Backend == "auto" || cfg.Backend == "xinput")
            {
                List<int> slots = XInputBackend.ConnectedSlots();
                if (slots.Count > 1)
                {
                    string[] names = new string[slots.Count];
                    for (int i = 0; i < slots.Count; i++) names[i] = slots[i].ToString();
                    ConsoleHelper.Warn("检测到多个 XInput 槽位（" + string.Join("/", names)
                        + "），当前用槽位 " + slots[0] + "。要是动的是别的手柄，就改 deviceIndex 或加 --device。");
                }
                else if (slots.Count == 1 && cfg.DeviceIndex < 0)
                {
                    ConsoleHelper.Info("提示：槽位 " + slots[0] + " 报「已连接」。有些机器上这是合成/虚拟手柄（读数永远不动），真手柄接到别的槽位时用 --device 指定。");
                }
            }
            if (!double.IsNaN(seconds))
                ConsoleHelper.Info("将在 " + seconds.ToString("0.#", CultureInfo.InvariantCulture) + " 秒后自动退出。");
            ConsoleHelper.Info("Ctrl+C 退出。");
            ConsoleHelper.Info("");

            Engine engine = new Engine(cfg);
            engine.SetDryRun(dryRun);
            engine.Log += delegate(string m)
            {
                if (!string.IsNullOrEmpty(m)) ConsoleHelper.Info(m);
            };

            Stopwatch sw = Stopwatch.StartNew();
            double nextHeartbeat = 10;
            engine.Start();

            try
            {
                while (!cancelRequested)
                {
                    if (!double.IsNaN(seconds) && sw.Elapsed.TotalSeconds >= seconds)
                    {
                        ConsoleHelper.Info("已到指定运行时长，自动退出。");
                        break;
                    }
                    if (engine.ExitRequested) break;

                    if (sw.Elapsed.TotalSeconds >= nextHeartbeat)
                    {
                        nextHeartbeat += 10;
                        ConsoleHelper.Info("运行中：" + engine.Backend + "，灵敏度 "
                            + engine.Sensitivity.ToString("0.00", CultureInfo.InvariantCulture)
                            + (engine.Paused ? "，已暂停" : ""));
                    }

                    Thread.Sleep(100);
                }
            }
            finally
            {
                engine.Stop();
            }

            ConsoleHelper.Info("已退出，鼠标按键都已释放。");
            return 0;
        }

        private static string BindSummary(Config cfg)
        {
            return cfg.Bindings.LeftClick + "=左键  "
                + cfg.Bindings.RightClick + "=右键  "
                + cfg.Bindings.DoubleClick + "=双击  "
                + cfg.Bindings.MiddleClick + "=中键  "
                + cfg.Bindings.SensitivityDown + "/" + cfg.Bindings.SensitivityUp + "=灵敏度  "
                + cfg.Bindings.Pause + "=暂停  "
                + cfg.Bindings.Exit + "=按住退出";
        }
    }
}
