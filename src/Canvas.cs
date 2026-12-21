// A see-through picture the size of the screen, painted in art pixels (x from
// the left, y up from the bottom). Beneath it lies a second picture, the
// ground, which keeps the marks of the fight and is seldom repainted; clearing
// the canvas puts the ground back, and only where something was painted.
using System;

namespace CrabFight
{
    public sealed unsafe class Canvas
    {
        public readonly int Wide, Tall;
        public readonly double Scale;
        public double ShakeX, ShakeY;
        // The part painted since the last Clear, in screen pixels.
        public int Left, Top, Right, Bottom;
        readonly uint* bits;
        readonly uint* ground;

        public Canvas(IntPtr bits, IntPtr ground, int wide, int tall, double scale)
        {
            this.bits = (uint*)bits;
            this.ground = (uint*)ground;
            Wide = wide; Tall = tall; Scale = scale;
            for (long k = 0; k < (long)wide * tall; k++) this.bits[k] = 0;
            Forget();
        }

        void Forget() { Left = Wide; Top = Tall; Right = Bottom = 0; }

        public void Clear()
        {
            long size = Math.Max(0, Right - Left) * 4L;
            for (int y = Top; y < Bottom && size > 0; y++)
            {
                uint* row = bits + (long)y * Wide + Left;
                if (ground != null) { Buffer.MemoryCopy(ground + (long)y * Wide + Left, row, size, size); continue; }
                for (int x = 0; x < Right - Left; x++) row[x] = 0;
            }
            Forget();
        }

        public void Touch(int left, int top, int right, int bottom)
        {
            Left = Math.Min(Left, Math.Max(0, left));
            Top = Math.Min(Top, Math.Max(0, top));
            Right = Math.Max(Right, Math.Min(Wide, right));
            Bottom = Math.Max(Bottom, Math.Min(Tall, bottom));
        }

        // A color with only `part` of its strength.
        public static uint Faint(uint color, double part)
        {
            return ((uint)(Math.Max(0, Math.Min(1, part)) * (color >> 24)) << 24) | (color & 0xffffff);
        }

        public void Box(double x, double y, double w, double h, uint color)
        {
            uint a = color >> 24;
            if (a == 0) return;
            x += ShakeX; y += ShakeY;
            int left = Math.Max(0, (int)Math.Round(x * Scale)), right = Math.Min(Wide, (int)Math.Round((x + w) * Scale));
            int top = Math.Max(0, Tall - (int)Math.Round((y + h) * Scale)), bottom = Math.Min(Tall, Tall - (int)Math.Round(y * Scale));
            if (left >= right || top >= bottom) return;
            Touch(left, top, right, bottom);
            uint r = (color >> 16 & 255) * a / 255, g = (color >> 8 & 255) * a / 255, b = (color & 255) * a / 255, rest = 255 - a;
            uint full = a << 24 | r << 16 | g << 8 | b;
            for (int py = top; py < bottom; py++)
            {
                uint* row = bits + (long)py * Wide;
                if (rest == 0) { for (int px = left; px < right; px++) row[px] = full; continue; }
                for (int px = left; px < right; px++)
                {
                    uint old = row[px];
                    if (old == 0) { row[px] = full; continue; }
                    row[px] = (a + (old >> 24) * rest / 255) << 24 | (r + (old >> 16 & 255) * rest / 255) << 16
                        | (g + (old >> 8 & 255) * rest / 255) << 8 | (b + (old & 255) * rest / 255);
                }
            }
        }

        // One art pixel, on the grid.
        public void Dot(double x, double y, uint color) { Box(Math.Round(x), Math.Round(y), 1, 1, color); }

        public void Line(double x, double y, double turn, double from, double to, uint color)
        {
            double lastX = double.NaN, lastY = double.NaN, cos = Math.Cos(turn), sin = Math.Sin(turn);
            int count = Math.Max(1, (int)Math.Ceiling(Math.Abs(to - from) * 1.2));
            for (int i = 0; i <= count; i++)
            {
                double far = from + (to - from) * i / count, px = Math.Round(x + cos * far), py = Math.Round(y + sin * far);
                if (px == lastX && py == lastY) continue;
                Box(px, py, 1, 1, color);
                lastX = px; lastY = py;
            }
        }

        public void Disc(double x, double y, double r, uint color) { Oval(x, y, r, r, color); }

        // A disc lying on the floor looks flatter: less tall than it is wide.
        public void Oval(double x, double y, double rx, double ry, uint color)
        {
            for (int dy = -(int)ry; dy <= ry; dy++)
            {
                int half = (int)(rx * Math.Sqrt(Math.Max(0, 1 - dy * dy / Math.Max(0.01, ry * ry))));
                Box(Math.Round(x) - half, Math.Round(y) + dy, half * 2 + 1, 1, color);
            }
        }

        public void Ring(double x, double y, double rx, double ry, uint color)
        {
            int count = Math.Max(8, (int)(Math.Max(rx, ry) * 6));
            double lastX = double.NaN, lastY = double.NaN;
            for (int i = 0; i < count; i++)
            {
                double px = Math.Round(x + Math.Cos(i * 2 * Math.PI / count) * rx), py = Math.Round(y + Math.Sin(i * 2 * Math.PI / count) * ry);
                if (px != lastX || py != lastY) Box(px, py, 1, 1, color);
                lastX = px; lastY = py;
            }
        }
    }
}
