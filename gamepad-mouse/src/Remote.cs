using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace GamepadMouse
{
    /// <summary>
    /// 远程模式的协议：固定 20 字节小包，TCP 上跑。
    /// 0 magic 'G' | 1 version | 2 flags(bit0=手柄连接) | 3 reserved |
    /// 4..7 seq | 8..11 buttons | 12..13 moveX | 14..15 moveY | 16..17 scrollX | 18..19 scrollY
    /// </summary>
    internal static class RemoteCodec
    {
        public const byte Magic = 0x47;
        public const byte Version = 1;
        public const int PacketSize = 20;

        private static readonly string[] WireButtons =
        {
            "A", "B", "X", "Y", "LB", "RB", "BACK", "START",
            "LSB", "RSB", "DPADUP", "DPADDOWN", "DPADLEFT", "DPADRIGHT", "LT", "RT"
        };

        public static byte[] Encode(PadState st, bool connected, int seq)
        {
            byte[] b = new byte[PacketSize];
            b[0] = Magic;
            b[1] = Version;
            b[2] = (byte)(connected ? 1 : 0);
            WriteInt32(b, 4, seq);

            uint mask = 0;
            if (connected && st != null)
            {
                for (int i = 0; i < WireButtons.Length; i++)
                    if (st.Pressed(WireButtons[i])) mask |= (1u << i);

                for (int i = 0; i < 16; i++)
                    if (st.Pressed("B" + (i + 1))) mask |= (1u << (16 + i));

                // WinMM 的 POV 名字统一并到四个方向位上
                if (st.Pressed("POVUP")) mask |= 1u << 10;
                if (st.Pressed("POVDOWN")) mask |= 1u << 11;
                if (st.Pressed("POVLEFT")) mask |= 1u << 12;
                if (st.Pressed("POVRIGHT")) mask |= 1u << 13;
            }
            WriteUInt32(b, 8, mask);

            if (st != null && connected)
            {
                WriteInt16(b, 12, ToInt16(st.MoveX));
                WriteInt16(b, 14, ToInt16(st.MoveY));
                WriteInt16(b, 16, ToInt16(st.ScrollX));
                WriteInt16(b, 18, ToInt16(st.ScrollY));
            }
            return b;
        }

        public static bool Decode(byte[] b, int off, PadState st, out int seq)
        {
            seq = 0;
            if (b == null || b.Length - off < PacketSize) return false;
            if (b[off] != Magic || b[off + 1] != Version) return false;

            bool connected = (b[off + 2] & 1) != 0;
            st.Clear();
            st.Connected = connected;
            seq = ReadInt32(b, off + 4);
            if (!connected) return true;

            uint mask = ReadUInt32(b, off + 8);
            for (int i = 0; i < WireButtons.Length; i++)
                if ((mask & (1u << i)) != 0) st.Add(WireButtons[i]);
            for (int i = 0; i < 16; i++)
                if ((mask & (1u << (16 + i))) != 0) st.Add("B" + (i + 1));

            if (st.Pressed("DPADUP")) st.Add("POVUP");
            if (st.Pressed("DPADDOWN")) st.Add("POVDOWN");
            if (st.Pressed("DPADLEFT")) st.Add("POVLEFT");
            if (st.Pressed("DPADRIGHT")) st.Add("POVRIGHT");

            st.MoveX = Clamp(ReadInt16(b, off + 12) / 32767f);
            st.MoveY = Clamp(ReadInt16(b, off + 14) / 32767f);
            st.ScrollX = Clamp(ReadInt16(b, off + 16) / 32767f);
            st.ScrollY = Clamp(ReadInt16(b, off + 18) / 32767f);
            return true;
        }

        private static float Clamp(float v)
        {
            if (v < -1f) return -1f;
            if (v > 1f) return 1f;
            return v;
        }

        private static short ToInt16(float v)
        {
            if (v < -1f) v = -1f;
            if (v > 1f) v = 1f;
            return (short)Math.Round(v * 32767.0);
        }

        private static void WriteInt16(byte[] b, int off, short v)
        {
            b[off] = (byte)(v & 0xFF);
            b[off + 1] = (byte)((v >> 8) & 0xFF);
        }

        private static short ReadInt16(byte[] b, int off)
        {
            return (short)(b[off] | (b[off + 1] << 8));
        }

        private static void WriteInt32(byte[] b, int off, int v)
        {
            for (int i = 0; i < 4; i++) b[off + i] = (byte)((v >> (8 * i)) & 0xFF);
        }

        private static int ReadInt32(byte[] b, int off)
        {
            return b[off] | (b[off + 1] << 8) | (b[off + 2] << 16) | (b[off + 3] << 24);
        }

        private static void WriteUInt32(byte[] b, int off, uint v)
        {
            for (int i = 0; i < 4; i++) b[off + i] = (byte)((v >> (8 * i)) & 0xFF);
        }

        private static uint ReadUInt32(byte[] b, int off)
        {
            return (uint)(b[off] | (b[off + 1] << 8) | (b[off + 2] << 16) | (b[off + 3] << 24));
        }
    }

    /// <summary>发送端：把本机手柄状态送到远端（不控制本机鼠标）。带断线重连。</summary>
    internal sealed class RemoteSender
    {
        private readonly string host;
        private readonly int port;
        private readonly object gate = new object();
        private byte[] pending;
        private Thread thread;
        private volatile bool running;

        public volatile bool Connected;
        public volatile string Status = "未连接";

        public RemoteSender(string h, int p)
        {
            host = h;
            port = p;
        }

        public void Start()
        {
            if (running) return;
            running = true;
            thread = new Thread(Loop);
            thread.IsBackground = true;
            thread.Name = "remote-send";
            thread.Start();
        }

        public void Stop()
        {
            running = false;
            Thread t = thread;
            if (t != null && t.IsAlive) t.Join(1000);
            thread = null;
            Connected = false;
            Status = "已停止";
        }

        public void Offer(PadState st, bool connected, int seq)
        {
            byte[] pkt = RemoteCodec.Encode(st, connected, seq);
            lock (gate) pending = pkt;
        }

        private void Loop()
        {
            while (running)
            {
                TcpClient client = null;
                try
                {
                    client = new TcpClient();
                    IAsyncResult ar = client.BeginConnect(host, port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(2000))
                    {
                        try { client.Close(); } catch (Exception) { }
                        Status = "连不上 " + host + ":" + port + "，重试中…";
                        Thread.Sleep(1500);
                        continue;
                    }
                    client.EndConnect(ar);
                    client.NoDelay = true;

                    Connected = true;
                    Status = "已连接 " + host + ":" + port;
                    NetworkStream ns = client.GetStream();
                    byte[] lastSent = null;

                    while (running)
                    {
                        byte[] pkt = null;
                        lock (gate)
                        {
                            if (pending != null && !Same(pending, lastSent))
                            {
                                pkt = pending;
                                lastSent = pending;
                            }
                        }
                        if (pkt != null) ns.Write(pkt, 0, pkt.Length);
                        Thread.Sleep(8);
                    }
                }
                catch (Exception)
                {
                    Status = "连接断开，重连中…";
                }
                finally
                {
                    Connected = false;
                    try { if (client != null) client.Close(); } catch (Exception) { }
                }
                if (running)
                {
                    if (Status != "连接断开，重连中…") Status = "重连中…";
                    Thread.Sleep(1500);
                }
            }
        }

        private static bool Same(byte[] a, byte[] b)
        {
            if (a == null || b == null) return false;
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }
    }

    /// <summary>接收端：在被控电脑上监听，收手柄状态并注入本机鼠标（RDP 会话里注入照样生效）。</summary>
    internal sealed class RemoteReceiver
    {
        private readonly int port;
        private readonly IPAddress bindAddress;
        private TcpListener listener;
        private Thread thread;
        private volatile bool running;
        private TcpClient currentClient;

        private readonly object gate = new object();
        private readonly PadState latest = new PadState();
        private bool latestConnected;
        private DateTime lastPacketUtc = DateTime.MinValue;
        private volatile string status = "等待发送端…";
        private volatile string peer = "";

        public volatile bool Connected;
        public string Status { get { return status; } }
        public int Port { get { return port; } }

        public RemoteReceiver(int p, bool loopbackOnly)
        {
            port = p;
            bindAddress = loopbackOnly ? IPAddress.Loopback : IPAddress.Any;
        }

        public bool Start(out string error)
        {
            error = "";
            try
            {
                listener = new TcpListener(bindAddress, port);
                listener.Start();
            }
            catch (Exception ex)
            {
                error = "监听 TCP " + port + " 失败：" + ex.Message;
                try { if (listener != null) listener.Stop(); } catch (Exception) { }
                return false;
            }
            running = true;
            thread = new Thread(AcceptLoop);
            thread.IsBackground = true;
            thread.Name = "remote-recv";
            thread.Start();
            return true;
        }

        public void Stop()
        {
            running = false;
            try { if (listener != null) listener.Stop(); } catch (Exception) { }
            try { if (currentClient != null) currentClient.Close(); } catch (Exception) { }
            Thread t = thread;
            if (t != null && t.IsAlive) t.Join(1000);
            thread = null;
            Connected = false;
        }

        private void AcceptLoop()
        {
            while (running)
            {
                TcpClient client = null;
                try
                {
                    client = listener.AcceptTcpClient();
                    currentClient = client;
                    client.NoDelay = true;
                    peer = client.Client.RemoteEndPoint.ToString();
                    status = "已连接：" + peer;

                    NetworkStream ns = client.GetStream();
                    byte[] buf = new byte[RemoteCodec.PacketSize];
                    int pos = 0;

                    while (running)
                    {
                        int got = ns.Read(buf, pos, buf.Length - pos);
                        if (got <= 0) break;
                        pos += got;
                        if (pos == buf.Length)
                        {
                            PadState tmp = new PadState();
                            int seq;
                            if (RemoteCodec.Decode(buf, 0, tmp, out seq))
                            {
                                lock (gate)
                                {
                                    CopyInto(tmp, latest);
                                    latestConnected = tmp.Connected;
                                    lastPacketUtc = DateTime.UtcNow;
                                }
                            }
                            pos = 0;
                        }
                    }
                }
                catch (Exception) { }
                finally
                {
                    try { if (client != null) client.Close(); } catch (Exception) { }
                    currentClient = null;
                    peer = "";
                    lock (gate) { latestConnected = false; lastPacketUtc = DateTime.MinValue; }
                    status = "等待发送端…";
                }
            }
        }

        /// <summary>取最新一帧。发送端断开或 1.5 秒没包就当没连接。</summary>
        public bool Poll(PadState st)
        {
            st.Clear();
            lock (gate)
            {
                bool fresh = lastPacketUtc != DateTime.MinValue
                    && (DateTime.UtcNow - lastPacketUtc).TotalMilliseconds < 1500;
                if (!fresh || !latestConnected)
                {
                    Connected = false;
                    return false;
                }

                st.Connected = true;
                st.Backend = "Remote";
                st.DeviceName = "远程手柄 " + peer;
                st.MoveX = latest.MoveX;
                st.MoveY = latest.MoveY;
                st.ScrollX = latest.ScrollX;
                st.ScrollY = latest.ScrollY;
                foreach (string k in latest.Buttons.Keys) st.Add(k);
            }
            Connected = true;
            return true;
        }

        private static void CopyInto(PadState src, PadState dst)
        {
            dst.Clear();
            dst.Connected = src.Connected;
            dst.MoveX = src.MoveX;
            dst.MoveY = src.MoveY;
            dst.ScrollX = src.ScrollX;
            dst.ScrollY = src.ScrollY;
            foreach (string k in src.Buttons.Keys) dst.Add(k);
        }
    }
}
