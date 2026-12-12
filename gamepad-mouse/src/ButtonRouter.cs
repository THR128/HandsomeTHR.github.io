using System;

namespace GamepadMouse
{
    /// <summary>按键绑定与边沿检测：按下/松开、双击、灵敏度加减、暂停、按住退出。</summary>
    internal sealed class ButtonRouter
    {
        private readonly Config cfg;
        private readonly Mouse mouse;

        public bool Paused { get; private set; }
        public bool ExitRequested { get; private set; }
        public double Sensitivity { get; private set; }
        public string Note { get; private set; }

        private bool prevLeft;
        private bool prevRight;
        private bool prevMiddle;
        private bool prevDouble;
        private bool prevSensDown;
        private bool prevSensUp;
        private bool prevPause;

        private bool exitHeld;
        private DateTime exitSince;

        public ButtonRouter(Config config, Mouse m)
        {
            cfg = config;
            mouse = m;
            Sensitivity = config.Sensitivity;
        }

        public void Update(PadState st, DateTime now)
        {
            Note = null;

            bool pause = st.Pressed(cfg.Bindings.Pause);
            if (pause && !prevPause && !ExitRequested)
            {
                Paused = !Paused;
                mouse.ReleaseAll();
                Note = Paused ? "已暂停：光标不再响应手柄开关" : "已恢复";
            }
            prevPause = pause;

            bool exitBtn = st.Pressed(cfg.Bindings.Exit);
            if (exitBtn && !ExitRequested)
            {
                if (!exitHeld) { exitHeld = true; exitSince = now; }
                bool due = cfg.ExitHoldMs <= 0 || (now - exitSince).TotalMilliseconds >= cfg.ExitHoldMs;
                if (due)
                {
                    ExitRequested = true;
                    mouse.ReleaseAll();
                    Note = "收到退出指令";
                }
            }
            else if (!exitBtn)
            {
                exitHeld = false;
            }

            bool sensDown = st.Pressed(cfg.Bindings.SensitivityDown);
            if (sensDown && !prevSensDown) StepSensitivity(-cfg.SensitivityStep);
            prevSensDown = sensDown;

            bool sensUp = st.Pressed(cfg.Bindings.SensitivityUp);
            if (sensUp && !prevSensUp) StepSensitivity(cfg.SensitivityStep);
            prevSensUp = sensUp;

            bool left = st.Pressed(cfg.Bindings.LeftClick);
            bool right = st.Pressed(cfg.Bindings.RightClick);
            bool middle = st.Pressed(cfg.Bindings.MiddleClick);
            bool dbl = st.Pressed(cfg.Bindings.DoubleClick);

            if (Paused)
            {
                mouse.ReleaseAll();
                prevLeft = left;
                prevRight = right;
                prevMiddle = middle;
                prevDouble = dbl;
                return;
            }

            if (left != prevLeft) { if (left) mouse.LeftDown(); else mouse.LeftUp(); prevLeft = left; }
            if (right != prevRight) { if (right) mouse.RightDown(); else mouse.RightUp(); prevRight = right; }
            if (middle != prevMiddle) { if (middle) mouse.MiddleDown(); else mouse.MiddleUp(); prevMiddle = middle; }

            if (dbl && !prevDouble) mouse.DoubleClick(cfg.DoubleClickMs);
            prevDouble = dbl;
        }

        private void StepSensitivity(double delta)
        {
            double v = Sensitivity + delta;
            if (v < cfg.SensitivityMin) v = cfg.SensitivityMin;
            if (v > cfg.SensitivityMax) v = cfg.SensitivityMax;
            if (Math.Abs(v - Sensitivity) < 0.0001) return;
            Sensitivity = v;
            Note = "灵敏度 " + Sensitivity.ToString("0.00") + "（速度 " + (cfg.MaxSpeed * Sensitivity).ToString("0") + " px/s）";
        }

        /// <summary>界面上改映射后清边沿状态，避免下一帧把旧状态当成"刚按下"。</summary>
        public void Reset()
        {
            prevLeft = false;
            prevRight = false;
            prevMiddle = false;
            prevDouble = false;
            prevSensDown = false;
            prevSensUp = false;
            prevPause = false;
            exitHeld = false;
        }

        public void SetSensitivity(double value)
        {
            if (value < cfg.SensitivityMin) value = cfg.SensitivityMin;
            if (value > cfg.SensitivityMax) value = cfg.SensitivityMax;
            Sensitivity = value;
        }
    }
}
