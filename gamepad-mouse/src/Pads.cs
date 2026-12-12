using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace GamepadMouse
{
    /// <summary>一帧手柄快照。不同后端统一成这套字段/按钮名，绑定层就不用关心来源。</summary>
    internal sealed class PadState
    {
        public bool Connected;
        public string Backend = "";
        public string DeviceName = "";
        public float MoveX;
        public float MoveY;
        public float ScrollX;
        public float ScrollY;
        /// <summary>XInput 的 dwPacketNumber，用来判断设备到底有没有在刷新；WinMM 恒为 0。</summary>
        public uint Packet;

        public readonly Dictionary<string, bool> Buttons =
            new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        public void Clear()
        {
            Buttons.Clear();
            MoveX = 0f;
            MoveY = 0f;
            ScrollX = 0f;
            ScrollY = 0f;
        }

        public void Add(string name)
        {
            string n = Normalize(name);
            if (n.Length > 0) Buttons[n] = true;
        }

        public bool Pressed(string binding)
        {
            if (binding == null) return false;
            string n = Normalize(binding);
            if (n.Length == 0 || n == "NONE") return false;
            bool v;
            return Buttons.TryGetValue(n, out v) && v;
        }

        public static string Normalize(string s)
        {
            if (s == null) return "";
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '_' || c == '-' || c == ' ' || c == '.') continue;
                sb.Append(char.ToUpperInvariant(c));
            }
            return sb.ToString();
        }
    }

    internal abstract class PadBackend
    {
        public abstract string Name { get; }
        public abstract bool Open(Config cfg, out string status);
        public abstract bool Poll(PadState state);
        public virtual void Close() { }
    }

    internal sealed class XInputBackend : PadBackend
    {
        private static readonly string[] DllNames = { "xinput1_4.dll", "xinput1_3.dll", "xinput9_1_0.dll" };

        private static XInputGetStateProc getState;
        private static string dllName;
        private static bool probed;

        private int slot = -1;

        public override string Name { get { return "XInput"; } }

        public static string DllName { get { return dllName; } }

        private static bool EnsureLoaded()
        {
            if (probed) return getState != null;
            probed = true;
            foreach (string dll in DllNames)
            {
                IntPtr h = Native.LoadLibrary(dll);
                if (h == IntPtr.Zero) continue;
                IntPtr p = Native.GetProcAddress(h, "XInputGetState");
                if (p == IntPtr.Zero) { Native.FreeLibrary(h); continue; }
                getState = (XInputGetStateProc)Marshal.GetDelegateForFunctionPointer(p, typeof(XInputGetStateProc));
                dllName = dll;
                return true;
            }
            return false;
        }

        public override bool Open(Config cfg, out string status)
        {
            if (!EnsureLoaded())
            {
                status = "找不到可用的 XInput DLL（xinput1_4 / 1_3 / 9_1_0）";
                return false;
            }
            slot = FindSlot(cfg.DeviceIndex);
            status = slot >= 0 ? ("XInput 槽位 " + slot + "（" + dllName + "）") : "没有检测到 XInput 手柄";
            return slot >= 0;
        }

        private static int FindSlot(int preferred)
        {
            if (preferred >= 0 && preferred <= 3)
                return IsConnected(preferred) ? preferred : -1;
            for (int i = 0; i < 4; i++)
                if (IsConnected(i)) return i;
            return -1;
        }

        private static bool IsConnected(int idx)
        {
            XINPUT_STATE raw = new XINPUT_STATE();
            return getState((uint)idx, ref raw) == 0;
        }

        public override bool Poll(PadState st)
        {
            st.Clear();
            if (getState == null && !EnsureLoaded()) return false;

            int idx = slot;
            if (idx < 0)
            {
                idx = FindSlot(-1);
                if (idx < 0) return false;
                slot = idx;
            }

            XINPUT_STATE raw = new XINPUT_STATE();
            if (getState((uint)idx, ref raw) != 0)
            {
                slot = -1;
                return false;
            }

            st.Connected = true;
            st.Backend = Name;
            st.DeviceName = "XInput 槽位 " + idx;
            st.Packet = raw.dwPacketNumber;

            ushort b = raw.Gamepad.wButtons;
            if ((b & 0x1000) != 0) { st.Add("A"); }
            if ((b & 0x2000) != 0) { st.Add("B"); }
            if ((b & 0x4000) != 0) { st.Add("X"); }
            if ((b & 0x8000) != 0) { st.Add("Y"); }
            if ((b & 0x0100) != 0) { st.Add("LB"); st.Add("L1"); st.Add("LEFTSHOULDER"); }
            if ((b & 0x0200) != 0) { st.Add("RB"); st.Add("R1"); st.Add("RIGHTSHOULDER"); }
            if ((b & 0x0020) != 0) { st.Add("BACK"); st.Add("VIEW"); st.Add("SELECT"); }
            if ((b & 0x0010) != 0) { st.Add("START"); st.Add("MENU"); }
            if ((b & 0x0040) != 0) { st.Add("LSB"); st.Add("L3"); st.Add("LEFTSTICK"); }
            if ((b & 0x0080) != 0) { st.Add("RSB"); st.Add("R3"); st.Add("RIGHTSTICK"); }
            if ((b & 0x0001) != 0) { st.Add("DPADUP"); st.Add("DPAD_UP"); st.Add("UP"); }
            if ((b & 0x0002) != 0) { st.Add("DPADDOWN"); st.Add("DOWN"); }
            if ((b & 0x0004) != 0) { st.Add("DPADLEFT"); st.Add("LEFT"); }
            if ((b & 0x0008) != 0) { st.Add("DPADRIGHT"); st.Add("RIGHT"); }

            const byte triggerThreshold = 40;
            if (raw.Gamepad.bLeftTrigger > triggerThreshold) { st.Add("LT"); st.Add("L2"); st.Add("TRIGGERLEFT"); }
            if (raw.Gamepad.bRightTrigger > triggerThreshold) { st.Add("RT"); st.Add("R2"); st.Add("TRIGGERRIGHT"); }

            st.MoveX = NormalizeAxis(raw.Gamepad.sThumbLX);
            st.MoveY = NormalizeAxis(raw.Gamepad.sThumbLY);
            st.ScrollX = NormalizeAxis(raw.Gamepad.sThumbRX);
            st.ScrollY = NormalizeAxis(raw.Gamepad.sThumbRY);
            return true;
        }

        private static float NormalizeAxis(short v)
        {
            float f = v > 0 ? v / 32767f : v / 32768f;
            if (f > 1f) f = 1f;
            if (f < -1f) f = -1f;
            return f;
        }

        /// <summary>当前处于"已连接"状态的所有槽位。有的机器上会有合成/虚拟手柄占槽，用来提示用户挑槽。</summary>
        public static List<int> ConnectedSlots()
        {
            List<int> slots = new List<int>();
            if (!EnsureLoaded()) return slots;
            for (int i = 0; i < 4; i++)
                if (IsConnected(i)) slots.Add(i);
            return slots;
        }

        public static List<string> Probe()
        {
            List<string> lines = new List<string>();
            if (!EnsureLoaded())
            {
                lines.Add("XInput：找不到 xinput1_4 / 1_3 / 9_1_0 导出的 XInputGetState");
                return lines;
            }
            lines.Add("XInput：使用 " + dllName);
            bool any = false;
            for (int i = 0; i < 4; i++)
            {
                XINPUT_STATE raw = new XINPUT_STATE();
                if (getState((uint)i, ref raw) != 0) continue;
                any = true;
                lines.Add("  - 槽位 " + i + "：已连接，数据包 " + raw.dwPacketNumber
                          + "，左杆 (" + raw.Gamepad.sThumbLX + ", " + raw.Gamepad.sThumbLY + ")"
                          + "，右杆 (" + raw.Gamepad.sThumbRX + ", " + raw.Gamepad.sThumbRY + ")"
                          + "，按键 0x" + raw.Gamepad.wButtons.ToString("X4"));
            }
            if (!any) lines.Add("  （4 个槽位都没有手柄）");
            return lines;
        }
    }

    internal sealed class WinmmBackend : PadBackend
    {
        private int id = -1;
        private JOYCAPS caps;

        public override string Name { get { return "WinMM"; } }

        public override bool Open(Config cfg, out string status)
        {
            id = FindDevice(cfg.DeviceIndex, out caps);
            status = id >= 0
                ? ("WinMM 设备 " + id + "：" + SafeName(caps))
                : "没有检测到 WinMM 兼容手柄";
            return id >= 0;
        }

        private static string SafeName(JOYCAPS c)
        {
            return string.IsNullOrEmpty(c.szPname) ? "未知设备" : c.szPname;
        }

        private static int FindDevice(int preferred, out JOYCAPS foundCaps)
        {
            foundCaps = new JOYCAPS();
            uint count = Native.joyGetNumDevs();
            if (count > 16) count = 16;

            if (preferred >= 0)
            {
                if (preferred >= count) return -1;
                JOYCAPS c = new JOYCAPS();
                if (Native.joyGetDevCapsA((uint)preferred, ref c, Native.JOYCAPS_SIZE) != 0) return -1;
                if (!IsAlive(preferred)) return -1;
                foundCaps = c;
                return preferred;
            }

            for (int i = 0; i < count; i++)
            {
                JOYCAPS c = new JOYCAPS();
                if (Native.joyGetDevCapsA((uint)i, ref c, Native.JOYCAPS_SIZE) != 0) continue;
                if (!IsAlive(i)) continue;
                foundCaps = c;
                return i;
            }
            return -1;
        }

        private static bool IsAlive(int idx)
        {
            JOYINFOEX ji = new JOYINFOEX();
            ji.dwSize = Native.JOYINFOEX_SIZE;
            ji.dwFlags = Native.JOY_RETURNALL;
            return Native.joyGetPosEx((uint)idx, ref ji) == 0;
        }

        public override bool Poll(PadState st)
        {
            st.Clear();
            if (id < 0) return false;

            JOYINFOEX ji = new JOYINFOEX();
            ji.dwSize = Native.JOYINFOEX_SIZE;
            ji.dwFlags = Native.JOY_RETURNALL;
            uint rc = Native.joyGetPosEx((uint)id, ref ji);
            if (rc != 0)
            {
                if (rc == Native.JOYERR_UNPLUGGED || rc == Native.ERROR_DEVICE_NOT_CONNECTED) id = -1;
                return false;
            }

            st.Connected = true;
            st.Backend = Name;
            st.DeviceName = SafeName(caps);

            float flipY = cfgFlipY ? -1f : 1f;
            st.MoveX = ReadAxis(ji, cfgAxes.MoveX);
            st.MoveY = flipY * ReadAxis(ji, cfgAxes.MoveY);
            st.ScrollX = ReadAxis(ji, cfgAxes.ScrollX);
            st.ScrollY = flipY * ReadAxis(ji, cfgAxes.ScrollY);

            for (int i = 0; i < 32; i++)
                if ((ji.dwButtons & (1u << i)) != 0) st.Add("B" + (i + 1).ToString());

            if (ji.dwPOV != 0xFFFFFFFF && ji.dwPOV != 65535)
            {
                double deg = ji.dwPOV / 100.0;
                if (deg < 45 || deg >= 315) { st.Add("POVUP"); st.Add("UP"); }
                else if (deg < 135) { st.Add("POVRIGHT"); st.Add("RIGHT"); }
                else if (deg < 225) { st.Add("POVDOWN"); st.Add("DOWN"); }
                else { st.Add("POVLEFT"); st.Add("LEFT"); }
            }
            return true;
        }

        // Poll 里用到的配置快照，避免每帧翻 Config 字段
        private bool cfgFlipY = true;
        private WinmmAxes cfgAxes = new WinmmAxes();

        public void ApplyConfig(Config cfg)
        {
            cfgFlipY = cfg.WinmmFlipY;
            cfgAxes = cfg.Axes;
        }

        private float ReadAxis(JOYINFOEX ji, string which)
        {
            if (which == null) return 0f;
            switch (which.Trim().ToUpperInvariant())
            {
                case "X": return Norm(ji.dwXpos, caps.wXmin, caps.wXmax);
                case "Y": return Norm(ji.dwYpos, caps.wYmin, caps.wYmax);
                case "Z": return Norm(ji.dwZpos, caps.wZmin, caps.wZmax);
                case "R": return Norm(ji.dwRpos, caps.wRmin, caps.wRmax);
                case "U": return Norm(ji.dwUpos, caps.wUmin, caps.wUmax);
                case "V": return Norm(ji.dwVpos, caps.wVmin, caps.wVmax);
                default: return 0f;
            }
        }

        private static float Norm(uint pos, uint min, uint max)
        {
            if (max <= min) return 0f;
            float t = (pos - min) / (float)(max - min);
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;
            return t * 2f - 1f;
        }

        public static List<string> Probe()
        {
            List<string> lines = new List<string>();
            uint count = Native.joyGetNumDevs();
            lines.Add("WinMM：joyGetNumDevs = " + count);
            int shown = 0;
            for (int i = 0; i < count && i < 16; i++)
            {
                JOYCAPS c = new JOYCAPS();
                if (Native.joyGetDevCapsA((uint)i, ref c, Native.JOYCAPS_SIZE) != 0) continue;
                bool alive = IsAlive(i);
                shown++;
                lines.Add("  - 设备 " + i + "：" + SafeName(c) + (alive ? "（可读）" : "（无响应）")
                          + "，轴 " + c.wNumAxes + "，按键 " + c.wNumButtons
                          + "，X " + c.wXmin + "~" + c.wXmax
                          + "，Y " + c.wYmin + "~" + c.wYmax
                          + "，Z " + c.wZmin + "~" + c.wZmax
                          + "，R " + c.wRmin + "~" + c.wRmax
                          + "，U " + c.wUmin + "~" + c.wUmax
                          + "，V " + c.wVmin + "~" + c.wVmax);
            }
            if (shown == 0) lines.Add("  （没有注册的 joystick 设备）");
            return lines;
        }
    }

    /// <summary>后端调度：auto 时先 XInput 后 WinMM，掉线会自动换下一个。</summary>
    internal sealed class PadManager
    {
        private readonly Config cfg;
        private readonly List<PadBackend> candidates = new List<PadBackend>();
        private PadBackend current;
        private string lastMessage = "";

        public PadManager(Config config)
        {
            cfg = config;
            string b = (config.Backend ?? "auto").Trim().ToLowerInvariant();
            if (b == "xinput")
            {
                candidates.Add(new XInputBackend());
            }
            else if (b == "winmm")
            {
                WinmmBackend w = new WinmmBackend();
                w.ApplyConfig(cfg);
                candidates.Add(w);
            }
            else
            {
                candidates.Add(new XInputBackend());
                WinmmBackend w = new WinmmBackend();
                w.ApplyConfig(cfg);
                candidates.Add(w);
            }
        }

        /// <summary>返回 true 表示本帧有可用手柄；同时把 lastMessage 设成需要播报的一句话。</summary>
        public bool Poll(PadState st)
        {
            if (current != null)
            {
                if (current.Poll(st))
                {
                    lastMessage = "";
                    return true;
                }
                current.Close();
                lastMessage = current.Name + " 手柄断开";
                current = null;
                st.Connected = false;
            }

            foreach (PadBackend b in candidates)
            {
                string status;
                if (!b.Open(cfg, out status)) continue;
                if (b.Poll(st))
                {
                    current = b;
                    lastMessage = "已连接 " + b.Name + "：「" + st.DeviceName + "」";
                    return true;
                }
                b.Close();
            }

            st.Connected = false;
            if (lastMessage.Length == 0) lastMessage = "等待手柄接入…";
            return false;
        }

        public string TakeMessage()
        {
            string m = lastMessage;
            lastMessage = "";
            return m;
        }

        public bool Connected { get { return current != null; } }
        public string CurrentBackend { get { return current == null ? "-" : current.Name; } }
    }
}
