using System;

namespace GamepadMouse
{
    /// <summary>摇杆 -> 光标/滚轮的数学层，带死区、曲线和亚像素/亚格累积。</summary>
    internal sealed class Pointer
    {
        private readonly Config cfg;
        private readonly Mouse mouse;

        private double accScrollX;
        private double accScrollY;

        public Pointer(Config config, Mouse m)
        {
            cfg = config;
            mouse = m;
        }

        public void Apply(PadState st, double sensitivity, double dt)
        {
            if (dt <= 0) dt = 0.001;
            if (dt > 0.1) dt = 0.1;

            double ax = Shape(st.MoveX, cfg.Deadzone, cfg.Curve);
            double ay = Shape(st.MoveY, cfg.Deadzone, cfg.Curve);
            if (cfg.InvertMoveX) ax = -ax;
            if (cfg.InvertMoveY) ay = -ay;

            double speed = cfg.MaxSpeed * sensitivity;
            mouse.MoveBy(ax * speed * dt, -ay * speed * dt);

            double sx = Shape(st.ScrollX, cfg.ScrollDeadzone, cfg.Curve);
            double sy = Shape(st.ScrollY, cfg.ScrollDeadzone, cfg.Curve);
            if (cfg.InvertScrollX) sx = -sx;
            if (cfg.InvertScrollY) sy = -sy;

            accScrollX += sx * cfg.ScrollRate * dt;
            accScrollY += sy * cfg.ScrollRate * dt;

            int nx = (int)accScrollX;
            if (nx != 0)
            {
                accScrollX -= nx;
                mouse.Wheel(nx, true);
            }

            int ny = (int)accScrollY;
            if (ny != 0)
            {
                accScrollY -= ny;
                mouse.Wheel(ny, false);
            }
        }

        /// <summary>死区内为 0，死区外按曲线放大到 ±1。输入输出同号。</summary>
        public static double Shape(double v, double deadzone, double curve)
        {
            double a = Math.Abs(v);
            if (a <= deadzone || a <= 0.0001) return 0.0;
            double t = (a - deadzone) / (1.0 - deadzone);
            if (t > 1.0) t = 1.0;
            double shaped = curve <= 1.0 ? t : Math.Pow(t, curve);
            return v < 0 ? -shaped : shaped;
        }
    }
}
