using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace GamepadMouse
{
    internal sealed class Bindings
    {
        public string LeftClick = "A";
        public string RightClick = "B";
        public string DoubleClick = "X";
        public string MiddleClick = "Y";
        public string SensitivityDown = "LB";
        public string SensitivityUp = "RB";
        public string Pause = "Back";
        public string Exit = "Start";
    }

    internal sealed class WinmmAxes
    {
        public string MoveX = "X";
        public string MoveY = "Y";
        public string ScrollX = "Z";
        public string ScrollY = "R";
    }

    internal sealed class GameModeSettings
    {
        public bool Enabled = true;
        public bool SuppressDuringGame = true;
        public bool DetectD3DFullscreen = true;
        public bool DetectBorderlessFullscreen = true;
        public string[] GameProcesses = new string[0];
        public string[] IgnoreProcesses = new string[] { "explorer.exe", "GamepadMouse.exe" };
    }

    internal sealed class Config
    {
        public string Backend = "auto";        // auto | xinput | winmm
        public int DeviceIndex = -1;           // -1 = 自动选第一个
        public int PollHz = 200;

        public double Deadzone = 0.18;         // 左摇杆死区（0~1）
        public double Curve = 1.8;             // 响应曲线指数，越大越"线性偏慢、末端快"
        public double MaxSpeed = 1600;         // 满杆速度（像素/秒）
        public double Sensitivity = 1.0;       // 当前灵敏度倍率
        public double SensitivityStep = 0.25;
        public double SensitivityMin = 0.25;
        public double SensitivityMax = 4.0;

        public bool InvertMoveX = false;
        public bool InvertMoveY = false;

        public double ScrollDeadzone = 0.30;   // 右摇杆死区
        public double ScrollRate = 5.0;        // 满杆滚轮格数/秒
        public bool InvertScrollX = false;
        public bool InvertScrollY = false;

        public int DoubleClickMs = 40;         // 双击两次点击之间的间隔
        public int ExitHoldMs = 800;           // Start 按住多久退出，0 = 一按就退

        public bool WinmmFlipY = true;         // WinMM 轴向下为正，翻成"上为正"
        public WinmmAxes Axes = new WinmmAxes();
        public Bindings Bindings = new Bindings();
        public GameModeSettings GameMode = new GameModeSettings();

        // 远程桥（Windows App / 远程桌面不转发手柄，靠这个把状态送过去）
        public string RemoteMode = "off";     // off | send | recv
        public string RemoteHost = "";        // 发送端填接收端 IP
        public int RemotePort = 50505;
        /// <summary>控制台会话自动把状态发到 127.0.0.1:端口，远程桌面会话里的实例自动收下并注入。</summary>
        public bool AutoRdpRelay = true;

        public readonly List<string> Warnings = new List<string>();

        private static readonly HashSet<string> KnownKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "backend", "deviceIndex", "pollHz", "deadzone", "curve", "maxSpeed",
            "sensitivity", "sensitivityStep", "sensitivityMin", "sensitivityMax",
            "invertMoveX", "invertMoveY", "scrollDeadzone", "scrollRate",
            "invertScrollX", "invertScrollY", "doubleClickMs", "exitHoldMs",
            "winmmFlipY", "winmmAxes", "bindings", "gameMode",
            "remoteMode", "remoteHost", "remotePort", "autoRdpRelay"
        };

        private static readonly HashSet<string> KnownGameModeKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "enabled", "suppressDuringGame", "detectD3DFullscreen",
            "detectBorderlessFullscreen", "gameProcesses", "ignoreProcesses"
        };

        private static readonly HashSet<string> KnownAxisKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "moveX", "moveY", "scrollX", "scrollY"
        };

        private static readonly HashSet<string> KnownBindingKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "leftClick", "rightClick", "doubleClick", "middleClick",
            "sensitivityDown", "sensitivityUp", "pause", "exit"
        };

        public static Config Load(string path, bool createIfMissing)
        {
            Config c = new Config();
            if (!File.Exists(path))
            {
                if (createIfMissing)
                {
                    File.WriteAllText(path, c.ToJson(), new UTF8Encoding(false));
                    c.Warnings.Add("首次运行，已生成默认配置：" + path);
                }
                return c;
            }

            string text;
            try { text = File.ReadAllText(path); }
            catch (Exception ex)
            {
                c.Warnings.Add("读取配置失败（使用默认值）：" + ex.Message);
                return c;
            }

            object root;
            try { root = Json.Parse(text); }
            catch (Exception ex)
            {
                c.Warnings.Add("配置文件格式有误（使用默认值）：" + ex.Message);
                return c;
            }

            Dictionary<string, object> d = root as Dictionary<string, object>;
            if (d == null)
            {
                c.Warnings.Add("配置文件顶层应为 JSON 对象（使用默认值）");
                return c;
            }

            foreach (string key in d.Keys)
                if (!KnownKeys.Contains(key)) c.Warnings.Add("未知配置项，已忽略：" + key);

            c.Backend = ReadString(d, "backend", c.Backend, c.Warnings);
            c.DeviceIndex = ReadInt(d, "deviceIndex", c.DeviceIndex, c.Warnings);
            c.PollHz = ReadInt(d, "pollHz", c.PollHz, c.Warnings);

            c.Deadzone = ReadDouble(d, "deadzone", c.Deadzone, c.Warnings);
            c.Curve = ReadDouble(d, "curve", c.Curve, c.Warnings);
            c.MaxSpeed = ReadDouble(d, "maxSpeed", c.MaxSpeed, c.Warnings);
            c.Sensitivity = ReadDouble(d, "sensitivity", c.Sensitivity, c.Warnings);
            c.SensitivityStep = ReadDouble(d, "sensitivityStep", c.SensitivityStep, c.Warnings);
            c.SensitivityMin = ReadDouble(d, "sensitivityMin", c.SensitivityMin, c.Warnings);
            c.SensitivityMax = ReadDouble(d, "sensitivityMax", c.SensitivityMax, c.Warnings);

            c.InvertMoveX = ReadBool(d, "invertMoveX", c.InvertMoveX, c.Warnings);
            c.InvertMoveY = ReadBool(d, "invertMoveY", c.InvertMoveY, c.Warnings);

            c.ScrollDeadzone = ReadDouble(d, "scrollDeadzone", c.ScrollDeadzone, c.Warnings);
            c.ScrollRate = ReadDouble(d, "scrollRate", c.ScrollRate, c.Warnings);
            c.InvertScrollX = ReadBool(d, "invertScrollX", c.InvertScrollX, c.Warnings);
            c.InvertScrollY = ReadBool(d, "invertScrollY", c.InvertScrollY, c.Warnings);

            c.DoubleClickMs = ReadInt(d, "doubleClickMs", c.DoubleClickMs, c.Warnings);
            c.ExitHoldMs = ReadInt(d, "exitHoldMs", c.ExitHoldMs, c.Warnings);
            c.WinmmFlipY = ReadBool(d, "winmmFlipY", c.WinmmFlipY, c.Warnings);

            Dictionary<string, object> axes = GetObject(d, "winmmAxes", c.Warnings);
            if (axes != null)
            {
                foreach (string key in axes.Keys)
                    if (!KnownAxisKeys.Contains(key)) c.Warnings.Add("未知的 winmmAxes 项，已忽略：" + key);
                c.Axes.MoveX = ReadString(axes, "moveX", c.Axes.MoveX, c.Warnings);
                c.Axes.MoveY = ReadString(axes, "moveY", c.Axes.MoveY, c.Warnings);
                c.Axes.ScrollX = ReadString(axes, "scrollX", c.Axes.ScrollX, c.Warnings);
                c.Axes.ScrollY = ReadString(axes, "scrollY", c.Axes.ScrollY, c.Warnings);
            }

            Dictionary<string, object> binding = GetObject(d, "bindings", c.Warnings);
            if (binding != null)
            {
                foreach (string key in binding.Keys)
                    if (!KnownBindingKeys.Contains(key)) c.Warnings.Add("未知的 bindings 项，已忽略：" + key);
                c.Bindings.LeftClick = ReadString(binding, "leftClick", c.Bindings.LeftClick, c.Warnings);
                c.Bindings.RightClick = ReadString(binding, "rightClick", c.Bindings.RightClick, c.Warnings);
                c.Bindings.DoubleClick = ReadString(binding, "doubleClick", c.Bindings.DoubleClick, c.Warnings);
                c.Bindings.MiddleClick = ReadString(binding, "middleClick", c.Bindings.MiddleClick, c.Warnings);
                c.Bindings.SensitivityDown = ReadString(binding, "sensitivityDown", c.Bindings.SensitivityDown, c.Warnings);
                c.Bindings.SensitivityUp = ReadString(binding, "sensitivityUp", c.Bindings.SensitivityUp, c.Warnings);
                c.Bindings.Pause = ReadString(binding, "pause", c.Bindings.Pause, c.Warnings);
                c.Bindings.Exit = ReadString(binding, "exit", c.Bindings.Exit, c.Warnings);
            }

            Dictionary<string, object> gm = GetObject(d, "gameMode", c.Warnings);
            if (gm != null)
            {
                foreach (string key in gm.Keys)
                    if (!KnownGameModeKeys.Contains(key)) c.Warnings.Add("未知的 gameMode 项，已忽略：" + key);
                c.GameMode.Enabled = ReadBool(gm, "enabled", c.GameMode.Enabled, c.Warnings);
                c.GameMode.SuppressDuringGame = ReadBool(gm, "suppressDuringGame", c.GameMode.SuppressDuringGame, c.Warnings);
                c.GameMode.DetectD3DFullscreen = ReadBool(gm, "detectD3DFullscreen", c.GameMode.DetectD3DFullscreen, c.Warnings);
                c.GameMode.DetectBorderlessFullscreen = ReadBool(gm, "detectBorderlessFullscreen",
                    c.GameMode.DetectBorderlessFullscreen, c.Warnings);
                c.GameMode.GameProcesses = ReadStringArray(gm, "gameProcesses", c.GameMode.GameProcesses, c.Warnings);
                c.GameMode.IgnoreProcesses = ReadStringArray(gm, "ignoreProcesses", c.GameMode.IgnoreProcesses, c.Warnings);
            }

            c.RemoteMode = ReadString(d, "remoteMode", c.RemoteMode, c.Warnings);
            c.RemoteHost = ReadString(d, "remoteHost", c.RemoteHost, c.Warnings);
            c.RemotePort = ReadInt(d, "remotePort", c.RemotePort, c.Warnings);
            c.AutoRdpRelay = ReadBool(d, "autoRdpRelay", c.AutoRdpRelay, c.Warnings);

            c.Sanitize();
            return c;
        }

        public void Sanitize()
        {
            if (DeviceIndex < -1) DeviceIndex = -1;
            if (PollHz < 20) PollHz = 20;
            if (PollHz > 1000) PollHz = 1000;

            if (RemoteMode == null) RemoteMode = "off";
            RemoteMode = RemoteMode.Trim().ToLowerInvariant();
            if (RemoteMode != "off" && RemoteMode != "send" && RemoteMode != "recv")
            {
                Warnings.Add("remoteMode 只能是 off / send / recv，已改用 off");
                RemoteMode = "off";
            }
            if (RemoteHost == null) RemoteHost = "";
            RemoteHost = RemoteHost.Trim();
            if (RemotePort < 1 || RemotePort > 65535) RemotePort = 50505;

            Deadzone = Clamp01(Deadzone);
            ScrollDeadzone = Clamp01(ScrollDeadzone);
            if (Curve < 1.0) Curve = 1.0;
            if (Curve > 5.0) Curve = 5.0;
            if (MaxSpeed < 50) MaxSpeed = 50;
            if (MaxSpeed > 20000) MaxSpeed = 20000;
            if (Sensitivity <= 0) Sensitivity = 1.0;
            if (SensitivityStep <= 0) SensitivityStep = 0.25;
            if (SensitivityMin <= 0) SensitivityMin = 0.25;
            if (SensitivityMax < SensitivityMin) SensitivityMax = SensitivityMin;
            Sensitivity = Math.Min(Math.Max(Sensitivity, SensitivityMin), SensitivityMax);

            if (ScrollRate < 0) ScrollRate = 0;
            if (ScrollRate > 60) ScrollRate = 60;
            if (DoubleClickMs < 5) DoubleClickMs = 5;
            if (DoubleClickMs > 500) DoubleClickMs = 500;
            if (ExitHoldMs < 0) ExitHoldMs = 0;

            if (Backend == null) Backend = "auto";
            Backend = Backend.Trim().ToLowerInvariant();
            if (Backend != "auto" && Backend != "xinput" && Backend != "winmm")
            {
                Warnings.Add("backend 只能是 auto / xinput / winmm，已改用 auto");
                Backend = "auto";
            }
        }

        private static double Clamp01(double v)
        {
            if (v < 0) return 0;
            if (v > 0.95) return 0.95;
            return v;
        }

        public string ToJson()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"backend\": \"").Append(Backend).Append("\",\n");
            sb.Append("  \"deviceIndex\": ").Append(DeviceIndex.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"pollHz\": ").Append(PollHz.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"deadzone\": ").Append(Fmt(Deadzone)).Append(",\n");
            sb.Append("  \"curve\": ").Append(Fmt(Curve)).Append(",\n");
            sb.Append("  \"maxSpeed\": ").Append(Fmt(MaxSpeed)).Append(",\n");
            sb.Append("  \"sensitivity\": ").Append(Fmt(Sensitivity)).Append(",\n");
            sb.Append("  \"sensitivityStep\": ").Append(Fmt(SensitivityStep)).Append(",\n");
            sb.Append("  \"sensitivityMin\": ").Append(Fmt(SensitivityMin)).Append(",\n");
            sb.Append("  \"sensitivityMax\": ").Append(Fmt(SensitivityMax)).Append(",\n");
            sb.Append("  \"invertMoveX\": ").Append(B(IsInvertMoveX())).Append(",\n");
            sb.Append("  \"invertMoveY\": ").Append(B(IsInvertMoveY())).Append(",\n");
            sb.Append("  \"scrollDeadzone\": ").Append(Fmt(ScrollDeadzone)).Append(",\n");
            sb.Append("  \"scrollRate\": ").Append(Fmt(ScrollRate)).Append(",\n");
            sb.Append("  \"invertScrollX\": ").Append(B(IsInvertScrollX())).Append(",\n");
            sb.Append("  \"invertScrollY\": ").Append(B(IsInvertScrollY())).Append(",\n");
            sb.Append("  \"doubleClickMs\": ").Append(DoubleClickMs.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"exitHoldMs\": ").Append(ExitHoldMs.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"winmmFlipY\": ").Append(B(WinmmFlipY)).Append(",\n");
            sb.Append("  \"winmmAxes\": {\n");
            sb.Append("    \"moveX\": \"").Append(Axes.MoveX).Append("\",\n");
            sb.Append("    \"moveY\": \"").Append(Axes.MoveY).Append("\",\n");
            sb.Append("    \"scrollX\": \"").Append(Axes.ScrollX).Append("\",\n");
            sb.Append("    \"scrollY\": \"").Append(Axes.ScrollY).Append("\"\n");
            sb.Append("  },\n");
            sb.Append("  \"bindings\": {\n");
            sb.Append("    \"leftClick\": \"").Append(Bindings.LeftClick).Append("\",\n");
            sb.Append("    \"rightClick\": \"").Append(Bindings.RightClick).Append("\",\n");
            sb.Append("    \"doubleClick\": \"").Append(Bindings.DoubleClick).Append("\",\n");
            sb.Append("    \"middleClick\": \"").Append(Bindings.MiddleClick).Append("\",\n");
            sb.Append("    \"sensitivityDown\": \"").Append(Bindings.SensitivityDown).Append("\",\n");
            sb.Append("    \"sensitivityUp\": \"").Append(Bindings.SensitivityUp).Append("\",\n");
            sb.Append("    \"pause\": \"").Append(Bindings.Pause).Append("\",\n");
            sb.Append("    \"exit\": \"").Append(Bindings.Exit).Append("\"\n");
            sb.Append("  },\n");
            sb.Append("  \"gameMode\": {\n");
            sb.Append("    \"enabled\": ").Append(B(GameMode.Enabled)).Append(",\n");
            sb.Append("    \"suppressDuringGame\": ").Append(B(GameMode.SuppressDuringGame)).Append(",\n");
            sb.Append("    \"detectD3DFullscreen\": ").Append(B(GameMode.DetectD3DFullscreen)).Append(",\n");
            sb.Append("    \"detectBorderlessFullscreen\": ").Append(B(GameMode.DetectBorderlessFullscreen)).Append(",\n");
            sb.Append("    \"gameProcesses\": ").Append(JsonArray(GameMode.GameProcesses)).Append(",\n");
            sb.Append("    \"ignoreProcesses\": ").Append(JsonArray(GameMode.IgnoreProcesses)).Append("\n");
            sb.Append("  },\n");
            sb.Append("  \"remoteMode\": \"").Append(Escape(RemoteMode)).Append("\",\n");
            sb.Append("  \"remoteHost\": \"").Append(Escape(RemoteHost)).Append("\",\n");
            sb.Append("  \"remotePort\": ").Append(RemotePort.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"autoRdpRelay\": ").Append(B(AutoRdpRelay)).Append("\n");
            sb.Append("}\n");
            return sb.ToString();
        }

        private static string JsonArray(string[] items)
        {
            if (items == null || items.Length == 0) return "[]";
            StringBuilder sb = new StringBuilder("[");
            for (int i = 0; i < items.Length; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append('"').Append(Escape(items[i])).Append('"');
            }
            sb.Append(']');
            return sb.ToString();
        }

        private static string Escape(string s)
        {
            if (s == null) return "";
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '"' || c == '\\') sb.Append('\\');
                sb.Append(c);
            }
            return sb.ToString();
        }

        // 让 ToJson 输出与当前实例一致，同时避免把 null 写进 JSON
        private bool IsInvertMoveX() { return InvertMoveX; }
        private bool IsInvertMoveY() { return InvertMoveY; }
        private bool IsInvertScrollX() { return InvertScrollX; }
        private bool IsInvertScrollY() { return InvertScrollY; }

        private static string B(bool v) { return v ? "true" : "false"; }

        private static string Fmt(double v)
        {
            if (Math.Abs(v - Math.Round(v)) < 0.0000001)
                return ((long)Math.Round(v)).ToString(CultureInfo.InvariantCulture);
            return v.ToString("0.####", CultureInfo.InvariantCulture);
        }

        private static string[] ReadStringArray(Dictionary<string, object> d, string key, string[] def, List<string> warn)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return def;
            System.Collections.Generic.List<object> list = v as System.Collections.Generic.List<object>;
            if (list == null)
            {
                warn.Add("配置项 " + key + " 应为字符串数组，已保留默认值");
                return def;
            }
            System.Collections.Generic.List<string> outp = new System.Collections.Generic.List<string>();
            foreach (object o in list)
            {
                string s = o as string;
                if (s != null && s.Trim().Length > 0) outp.Add(s.Trim());
            }
            return outp.ToArray();
        }

        private static Dictionary<string, object> GetObject(Dictionary<string, object> d, string key, List<string> warn)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return null;
            Dictionary<string, object> o = v as Dictionary<string, object>;
            if (o == null) { warn.Add("配置项 " + key + " 应为对象，已忽略"); return null; }
            return o;
        }

        private static string ReadString(Dictionary<string, object> d, string key, string def, List<string> warn)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return def;
            string s = v as string;
            if (s == null) { warn.Add("配置项 " + key + " 应为字符串，已保留默认值 " + def); return def; }
            return s;
        }

        private static double ReadDouble(Dictionary<string, object> d, string key, double def, List<string> warn)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return def;
            if (v is double) return (double)v;
            string s = v as string;
            double parsed;
            if (s != null && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) return parsed;
            warn.Add("配置项 " + key + " 应为数字，已保留默认值 " + def.ToString(CultureInfo.InvariantCulture));
            return def;
        }

        private static int ReadInt(Dictionary<string, object> d, string key, int def, List<string> warn)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return def;
            if (v is double)
            {
                double dv = (double)v;
                if (Math.Abs(dv - Math.Round(dv)) > 0.0001)
                {
                    warn.Add("配置项 " + key + " 应为整数，已四舍五入");
                }
                return (int)Math.Round(dv);
            }
            string s = v as string;
            int parsed;
            if (s != null && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)) return parsed;
            warn.Add("配置项 " + key + " 应为整数，已保留默认值 " + def.ToString(CultureInfo.InvariantCulture));
            return def;
        }

        private static bool ReadBool(Dictionary<string, object> d, string key, bool def, List<string> warn)        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return def;
            if (v is bool) return (bool)v;
            string s = v as string;
            if (s != null)
            {
                if (string.Equals(s, "true", StringComparison.OrdinalIgnoreCase) || s == "1") return true;
                if (string.Equals(s, "false", StringComparison.OrdinalIgnoreCase) || s == "0") return false;
            }
            warn.Add("配置项 " + key + " 应为 true / false，已保留默认值 " + (def ? "true" : "false"));
            return def;
        }
    }
}
