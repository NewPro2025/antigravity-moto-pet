using System;
using System.Windows;

namespace AntigravityMotoPet
{
    public static class TrackGeometry
    {
        public static double ClampRadius(Rect rect, double radius)
        {
            double maxR = Math.Min(rect.Width, rect.Height) * 0.48;
            if (maxR < 4.0) maxR = 4.0;
            if (radius < 4.0) return 4.0;
            if (radius > maxR) return maxR;
            return radius;
        }

        public static double GetPerimeter(Rect rect, double cornerRadius)
        {
            double r = ClampRadius(rect, cornerRadius);
            double sw = Math.Max(0.0, rect.Width - 2.0 * r);
            double sh = Math.Max(0.0, rect.Height - 2.0 * r);
            return 2.0 * sw + 2.0 * sh + 2.0 * Math.PI * r;
        }

        public static TrackSample SampleLoop(Rect rect, double cornerRadius, double sRaw)
        {
            double r = ClampRadius(rect, cornerRadius);
            double sw = Math.Max(0.0, rect.Width - 2.0 * r);
            double sh = Math.Max(0.0, rect.Height - 2.0 * r);
            double arc = 0.5 * Math.PI * r;
            double total = 2.0 * sw + 2.0 * sh + 4.0 * arc;
            if (total < 1.0) total = 1.0;

            double s = sRaw % total;
            if (s < 0.0) s += total;

            double x, y, tx, ty, nx, ny;
            bool corner = false;

            if (s < sw)
            {
                // Top edge: left -> right
                x = rect.Left + r + s;
                y = rect.Top;
                tx = 1.0; ty = 0.0;
                nx = 0.0; ny = -1.0;
            }
            else if ((s -= sw) < arc)
            {
                // Top-right corner
                double a = -Math.PI * 0.5 + s / r;
                x = rect.Right - r + Math.Cos(a) * r;
                y = rect.Top + r + Math.Sin(a) * r;
                nx = Math.Cos(a); ny = Math.Sin(a);
                tx = -ny; ty = nx;
                corner = true;
            }
            else if ((s -= arc) < sh)
            {
                // Right edge: top -> bottom
                x = rect.Right;
                y = rect.Top + r + s;
                tx = 0.0; ty = 1.0;
                nx = 1.0; ny = 0.0;
            }
            else if ((s -= sh) < arc)
            {
                // Bottom-right corner
                double a = s / r;
                x = rect.Right - r + Math.Cos(a) * r;
                y = rect.Bottom - r + Math.Sin(a) * r;
                nx = Math.Cos(a); ny = Math.Sin(a);
                tx = -ny; ty = nx;
                corner = true;
            }
            else if ((s -= arc) < sw)
            {
                // Bottom edge: right -> left
                x = rect.Right - r - s;
                y = rect.Bottom;
                tx = -1.0; ty = 0.0;
                nx = 0.0; ny = 1.0;
            }
            else if ((s -= sw) < arc)
            {
                // Bottom-left corner
                double a = Math.PI * 0.5 + s / r;
                x = rect.Left + r + Math.Cos(a) * r;
                y = rect.Bottom - r + Math.Sin(a) * r;
                nx = Math.Cos(a); ny = Math.Sin(a);
                tx = -ny; ty = nx;
                corner = true;
            }
            else if ((s -= arc) < sh)
            {
                // Left edge: bottom -> top
                x = rect.Left;
                y = rect.Bottom - r - s;
                tx = 0.0; ty = -1.0;
                nx = -1.0; ny = 0.0;
            }
            else
            {
                // Top-left corner
                s -= sh;
                double a = Math.PI + s / r;
                x = rect.Left + r + Math.Cos(a) * r;
                y = rect.Top + r + Math.Sin(a) * r;
                nx = Math.Cos(a); ny = Math.Sin(a);
                tx = -ny; ty = nx;
                corner = true;
            }

            TrackSample res;
            res.X = x;
            res.Y = y;
            res.Tx = tx;
            res.Ty = ty;
            res.Nx = nx;
            res.Ny = ny;
            res.AngleDeg = Math.Atan2(ty, tx) * 180.0 / Math.PI;
            res.IsCorner = corner;
            return res;
        }

        public static double FindNearestArcLength(Rect rect, double cornerRadius, Point p)
        {
            double total = GetPerimeter(rect, cornerRadius);
            int steps = 96;
            double bestS = 0.0;
            double bestDist2 = double.MaxValue;
            for (int i = 0; i < steps; i++)
            {
                double s = total * i / steps;
                TrackSample sample = SampleLoop(rect, cornerRadius, s);
                double dx = sample.X - p.X;
                double dy = sample.Y - p.Y;
                double d2 = dx * dx + dy * dy;
                if (d2 < bestDist2)
                {
                    bestDist2 = d2;
                    bestS = s;
                }
            }
            return bestS;
        }
    }
}
