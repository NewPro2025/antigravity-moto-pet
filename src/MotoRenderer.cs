using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AntigravityMotoPet
{
    public struct BikeRenderState
    {
        public double X;
        public double Y;
        public double AngleDeg;
        public double Scale;
        public double WheelAngleRad;
        public double WheelieDeg;
        public double BounceY;
        public double SquishY;
        public double SpeedNorm;
        public bool FlipX;
        public bool NitroActive;
        public bool AntiGravActive;
        public bool IsDragged;
        public bool IsCornering;
        public double TimeSec;
        public BikeSkin Skin;
    }

    public static class MotoRenderer
    {
        public const double BaseSpriteWidth = 108.0;

        private static readonly Dictionary<string, BitmapSource> SpriteCache = new Dictionary<string, BitmapSource>();

        public static BitmapSource GetSprite(string resourceName)
        {
            if (string.IsNullOrEmpty(resourceName)) return null;
            BitmapSource cached;
            if (SpriteCache.TryGetValue(resourceName, out cached))
            {
                return cached;
            }

            BitmapSource loaded = null;
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream(resourceName))
                {
                    if (s != null)
                    {
                        BitmapImage bi = new BitmapImage();
                        bi.BeginInit();
                        bi.CacheOption = BitmapCacheOption.OnLoad;
                        bi.StreamSource = s;
                        bi.EndInit();
                        bi.Freeze();
                        loaded = bi;
                    }
                }

                if (loaded == null)
                {
                    string exeDir = Path.GetDirectoryName(asm.Location) ?? "";
                    string path = Path.Combine(Path.Combine(exeDir, "assets"), resourceName);
                    if (File.Exists(path))
                    {
                        BitmapImage bi = new BitmapImage();
                        bi.BeginInit();
                        bi.CacheOption = BitmapCacheOption.OnLoad;
                        bi.UriSource = new Uri(path, UriKind.Absolute);
                        bi.EndInit();
                        bi.Freeze();
                        loaded = bi;
                    }
                }
            }
            catch
            {
            }

            SpriteCache[resourceName] = loaded;
            return loaded;
        }

        public static void DrawTrackGuide(DrawingContext dc, Rect trackRect, double radius, BikeSkin skin, bool boosting)
        {
            double r = TrackGeometry.ClampRadius(trackRect, radius);
            byte alpha = boosting ? (byte)115 : (byte)65;
            Color c = boosting ? skin.AntiGravGlow : skin.AccentColor;
            Pen pen = new Pen(new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B)), boosting ? 2.0 : 1.5);
            pen.DashStyle = new DashStyle(new double[] { 6.0, 6.0 }, 0.0);
            pen.Freeze();
            dc.DrawRoundedRectangle(null, pen, trackRect, r, r);
        }

        public static void DrawParticles(DrawingContext dc, List<Particle> particles)
        {
            for (int i = 0; i < particles.Count; i++)
            {
                Particle p = particles[i];
                double alpha = p.Life / p.MaxLife;
                if (alpha <= 0.01) continue;
                if (alpha > 1.0) alpha = 1.0;

                byte a = (byte)(alpha * p.Color.A);
                if (p.Kind == ParticleKind.SpeedLine)
                {
                    Pen linePen = new Pen(new SolidColorBrush(Color.FromArgb(a, p.Color.R, p.Color.G, p.Color.B)), 1.0);
                    linePen.StartLineCap = PenLineCap.Round;
                    linePen.EndLineCap = PenLineCap.Round;
                    linePen.Freeze();
                    double dirSign = p.Vx < 0 ? -1.0 : 1.0;
                    dc.DrawLine(linePen, new Point(p.X, p.Y), new Point(p.X - dirSign * p.Size, p.Y));
                }
                else
                {
                    SolidColorBrush br = new SolidColorBrush(Color.FromArgb(a, p.Color.R, p.Color.G, p.Color.B));
                    br.Freeze();
                    dc.DrawEllipse(br, null, new Point(p.X, p.Y), p.Size, p.Size);
                }
            }
        }

        public static void DrawMotorcycle(DrawingContext dc, BikeRenderState st)
        {
            BikeSkin skin = st.Skin;
            BitmapSource sprite = GetSprite(skin.ResourceName);
            if (sprite == null) return;

            BitmapSource rearWheel = GetSprite(skin.RearWheelResource);
            BitmapSource frontWheel = GetSprite(skin.FrontWheelResource);

            double sw = BaseSpriteWidth;
            double sh = sw * (sprite.PixelHeight / (double)sprite.PixelWidth);
            double halfW = sw * 0.5;
            double rearX = -halfW + sw * skin.RearAxleX;
            double rearY = -sh + sh * skin.RearAxleY;
            double rearR = sh * skin.RearWheelR;
            double frontX = -halfW + sw * skin.FrontAxleX;
            double frontY = -sh + sh * skin.FrontAxleY;
            double frontR = sh * skin.FrontWheelR;

            dc.PushTransform(new TranslateTransform(st.X, st.Y));
            dc.PushTransform(new RotateTransform(st.AngleDeg));
            double sx = st.FlipX ? -st.Scale : st.Scale;
            double sy = st.Scale * (1.0 - st.SquishY * 0.10);
            dc.PushTransform(new ScaleTransform(sx, sy));

            // 1) Subtle realistic ground contact shadow directly under both tires
            if (!st.IsDragged)
            {
                RadialGradientBrush shGrad = new RadialGradientBrush(
                    Color.FromArgb(115, 0, 0, 0),
                    Color.FromArgb(0, 0, 0, 0));
                shGrad.Freeze();
                dc.DrawEllipse(shGrad, null, new Point(0.0, 0.8), halfW * 0.86, 3.8);
            }

            // 2) Anti-gravity magnetic rim glow ONLY when riding vertically/upside-down in 360° mode
            if (st.AntiGravActive && !st.IsDragged)
            {
                RadialGradientBrush agBrush = new RadialGradientBrush(
                    Color.FromArgb(185, skin.AntiGravGlow.R, skin.AntiGravGlow.G, skin.AntiGravGlow.B),
                    Color.FromArgb(0, skin.AntiGravGlow.R, skin.AntiGravGlow.G, skin.AntiGravGlow.B));
                agBrush.Freeze();
                dc.DrawEllipse(agBrush, null, new Point(rearX, -1.5), 14.0, 7.5);
                dc.DrawEllipse(agBrush, null, new Point(frontX, -1.5), 13.0, 7.0);
            }

            // 3) Wheelie pivot strictly around rear tire ground contact (0 deg when riding normally!)
            dc.PushTransform(new RotateTransform(-st.WheelieDeg, rearX, 0.0));

            // 4) Subtle realistic exhaust plasma flame (ONLY during active boost/nitro, tight to muffler)
            if (st.NitroActive)
            {
                double exX = -halfW + sw * skin.ExhaustTipX;
                double exY = -sh + sh * skin.ExhaustTipY + st.BounceY;
                double flicker = Math.Sin(st.TimeSec * 90.0) * 3.2;
                double fl = 14.5 + flicker;
                double dx = -0.86, dy = -0.51;
                double px = -dy, py = dx;

                Point base1 = new Point(exX + px * 1.9, exY + py * 1.9);
                Point base2 = new Point(exX - px * 1.9, exY - py * 1.9);
                Point tip = new Point(exX + dx * fl, exY + dy * fl);
                Point ctrl1 = new Point(exX + dx * fl * 0.42 + px * 3.0, exY + dy * fl * 0.42 + py * 3.0);
                Point ctrl2 = new Point(exX + dx * fl * 0.42 - px * 3.0, exY + dy * fl * 0.42 - py * 3.0);

                LinearGradientBrush flameGrad = new LinearGradientBrush(
                    new GradientStopCollection
                    {
                        new GradientStop(Color.FromArgb(235, 255, 255, 255), 0.0),
                        new GradientStop(Color.FromArgb(210, 56, 189, 248), 0.35),
                        new GradientStop(Color.FromArgb(165, 249, 115, 22), 0.75),
                        new GradientStop(Color.FromArgb(0, 239, 68, 68), 1.0)
                    },
                    new Point(1.0, 1.0), new Point(0.0, 0.0));
                flameGrad.Freeze();

                StreamGeometry fg = new StreamGeometry();
                using (StreamGeometryContext g = fg.Open())
                {
                    g.BeginFigure(base1, true, true);
                    g.QuadraticBezierTo(ctrl1, tip, false, false);
                    g.QuadraticBezierTo(ctrl2, base2, false, false);
                }
                fg.Freeze();
                dc.DrawGeometry(flameGrad, null, fg);
            }

            // 5) REAL EXTRACTED SPINNING REAR & FRONT WHEELS (rotating behind the forks/calipers/swingarm!)
            double deg = st.WheelAngleRad * 180.0 / Math.PI;
            if (rearWheel != null)
            {
                dc.PushTransform(new RotateTransform(deg, rearX, rearY));
                dc.DrawImage(rearWheel, new Rect(rearX - rearR, rearY - rearR, rearR * 2.0, rearR * 2.0));
                dc.Pop();
            }
            if (frontWheel != null)
            {
                dc.PushTransform(new RotateTransform(deg, frontX, frontY));
                dc.DrawImage(frontWheel, new Rect(frontX - frontR, frontY - frontR, frontR * 2.0, frontR * 2.0));
                dc.Pop();
            }

            // 6) Sprung Motorcycle Chassis & Rider Body (micro engine bounce independent of wheels!)
            dc.PushTransform(new TranslateTransform(0.0, st.BounceY));
            dc.DrawImage(sprite, new Rect(-halfW, -sh, sw, sh));
            dc.Pop(); // bounce

            dc.Pop(); // wheelie
            dc.Pop(); // scale
            dc.Pop(); // rotate
            dc.Pop(); // translate
        }
    }
}
