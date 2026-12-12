using System;
using System.Runtime.InteropServices;

namespace GamepadMouse
{
    /// <summary>鼠标注入层：光标用 SetCursorPos 走绝对定位（不吃系统指针加速），按键/滚轮用 SendInput。</summary>
    internal sealed class Mouse
    {
        private double accX;
        private double accY;

        private bool leftDown;
        private bool rightDown;
        private bool middleDown;

        /// <summary>试运行：只记账不动真格，自检用。</summary>
        public bool DryRun;
        public int EventCount;
        public int WheelCount;
        public int ClickCount;
        /// <summary>真正发生位移的次数（死区测试要看它是 0）。</summary>
        public int MoveCalls;

        public bool LeftHeld { get { return leftDown; } }
        public bool RightHeld { get { return rightDown; } }
        public bool MiddleHeld { get { return middleDown; } }

        public void MoveBy(double dx, double dy)
        {
            accX += dx;
            accY += dy;

            int ix = (int)accX;
            int iy = (int)accY;
            if (ix == 0 && iy == 0) return;

            accX -= ix;
            accY -= iy;
            MoveCalls++;

            if (DryRun) return;

            POINT p;
            if (!Native.GetCursorPos(out p)) return;
            Native.SetCursorPos(p.X + ix, p.Y + iy);
        }

        public void LeftDown() { if (!leftDown) { leftDown = true; Send(Native.MOUSEEVENTF_LEFTDOWN, 0); } }
        public void LeftUp() { if (leftDown) { leftDown = false; Send(Native.MOUSEEVENTF_LEFTUP, 0); } }
        public void RightDown() { if (!rightDown) { rightDown = true; Send(Native.MOUSEEVENTF_RIGHTDOWN, 0); } }
        public void RightUp() { if (rightDown) { rightDown = false; Send(Native.MOUSEEVENTF_RIGHTUP, 0); } }
        public void MiddleDown() { if (!middleDown) { middleDown = true; Send(Native.MOUSEEVENTF_MIDDLEDOWN, 0); } }
        public void MiddleUp() { if (middleDown) { middleDown = false; Send(Native.MOUSEEVENTF_MIDDLEUP, 0); } }

        public void Wheel(int notches, bool horizontal)
        {
            if (notches == 0) return;
            WheelCount++;
            uint data = unchecked((uint)(120 * notches));
            Send(horizontal ? Native.MOUSEEVENTF_HWHEEL : Native.MOUSEEVENTF_WHEEL, data);
        }

        public void DoubleClick(int gapMs)
        {
            ClickCount++;
            LeftDown();
            LeftUp();
            if (gapMs > 0) System.Threading.Thread.Sleep(gapMs);
            LeftDown();
            LeftUp();
        }

        /// <summary>松开所有还按着的键，防止手柄掉线/暂停后鼠标键卡住。</summary>
        public void ReleaseAll()
        {
            LeftUp();
            RightUp();
            MiddleUp();
        }

        private void Send(uint flag, uint data)
        {
            EventCount++;
            if (DryRun) return;

            INPUT[] buf = new INPUT[1];
            buf[0].type = Native.INPUT_MOUSE;
            buf[0].mi.dwFlags = flag;
            buf[0].mi.mouseData = data;
            Native.SendInput(1, buf, Marshal.SizeOf(typeof(INPUT)));
        }
    }
}
