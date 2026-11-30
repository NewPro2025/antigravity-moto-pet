using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AntigravityMotoPet
{
    public class SoccerSpark
    {
        public double X;
        public double Y;
        public double Vx;
        public double Vy;
        public double Life;
        public double MaxLife;
        public double Size;
        public Color Color;
    }

    public class SoccerPetEngine
    {
        private readonly Random _rng = new Random();

        private const double T_RUNUP = 1.35;
        private const double T_KICK = 2.05;
        private const double T_DIVE = 2.60;
        private const double T_GOAL = 3.15;
        private const double T_JUMP = 3.95;
        private const double T_LAND = 4.48;
        private const double T_END = 7.00;

        private double _t = 0.0;
        private bool _waitingForTrigger = false;
        private bool _hasTriggeredKickFx = false;
        private bool _hasTriggeredGoalFx = false;
        private bool _hasTriggeredLandFx = false;

        // Ball trail history & visual FX
        private readonly List<Point> _ballTrail = new List<Point>();
        private readonly List<SoccerSpark> _sparks = new List<SoccerSpark>();
        private double _trailFade = 1.0;
        private double _impactFlash = 0.0;
        private double _siuuuShock = 0.0;
        private double _ballSpinRad = 0.0;

        // Ball post-goal tumble inside the soft rope net
        private double _goalBallX;
        private double _goalBallY;
        private double _goalBallVx;
        private double _goalBallVy;

        // === REAL 2D SOFT CLOTH / NYLON ROPE GOAL NET PHYSICS (7 x 7 spring-mass grid!) ===
        // Offsets are stored in normalized goal units (dx, dy) relative to rest positions, scaled by cfg.Scale!
        private const int NET_COLS = 7;
        private const int NET_ROWS = 7;
        private readonly double[,] _netDx = new double[NET_COLS, NET_ROWS];
        private readonly double[,] _netDy = new double[NET_COLS, NET_ROWS];
        private readonly double[,] _netVx = new double[NET_COLS, NET_ROWS];
        private readonly double[,] _netVy = new double[NET_COLS, NET_ROWS];
        private double _ambientWindT = 0.0;

        public double PlayerHitX;
        public double PlayerHitY;

        public void TriggerKickNow()
        {
            _waitingForTrigger = false;
            if (_t < T_RUNUP || _t >= T_END - 0.5)
            {
                ResetCycle(false);
                _t = T_RUNUP - 0.35;
            }
        }

        public void ResetCycle(bool waitIfManual)
        {
            _t = 0.0;
            _waitingForTrigger = waitIfManual;
            _hasTriggeredKickFx = false;
            _hasTriggeredGoalFx = false;
            _hasTriggeredLandFx = false;
            _ballTrail.Clear();
            _trailFade = 1.0;
            _impactFlash = 0.0;
            _siuuuShock = 0.0;
        }

        public void Update(double dt, Rect localTrack, PetConfig cfg, bool typingPulse)
        {
            if (cfg.IsPaused) return;

            double scale = cfg.Scale;
            double speed = Math.Max(0.35, Math.Min(2.2, cfg.SpeedMultiplier));
            _ambientWindT += dt * 2.4;

            if (typingPulse && _waitingForTrigger)
            {
                TriggerKickNow();
            }

            if (!_waitingForTrigger)
            {
                _t += dt * speed;
                if (_t >= T_END)
                {
                    ResetCycle(!cfg.SoccerAutoLoop);
                }
            }

            double left = localTrack.Left;
            double right = localTrack.Right;
            double w = Math.Max(220.0, localTrack.Width);
            double groundY = localTrack.Top;

            double ballR = 6.8 * scale;
            double ballStartX = left + Math.Min(w * 0.24, Math.Max(78.0 * scale, w * 0.20));
            double ballStartY = groundY - ballR;
            double goalFrontX = right - 72.0 * scale;
            double goalBackX = right - 10.0 * scale;
            double goalH = 82.0 * scale;
            double goalTargetX = right - 18.0 * scale;
            double goalTargetY = groundY - 62.0 * scale;
            double celebrateX = left + w * 0.64;

            // Trigger Kick Impact FX
            if (!_hasTriggeredKickFx && _t >= T_KICK)
            {
                _hasTriggeredKickFx = true;
                _impactFlash = 1.0;
                _ballTrail.Clear();
                _trailFade = 1.0;
                SpawnBurst(ballStartX, ballStartY, 12, Color.FromRgb(253, 224, 71), Color.FromRgb(255, 255, 255), 55.0 * scale);
            }

            if (_t >= T_KICK && _t < T_GOAL)
            {
                double u = (_t - T_KICK) / (T_GOAL - T_KICK);
                Point bp = EvalFreeKickCurve(u, ballStartX, ballStartY, goalTargetX, goalTargetY, groundY, scale);
                _ballSpinRad += 34.0 * dt * speed;
                if (_ballTrail.Count == 0 || (bp - _ballTrail[_ballTrail.Count - 1]).Length > 4.0)
                {
                    _ballTrail.Add(bp);
                }
            }
            else if (_t >= T_GOAL)
            {
                if (!_hasTriggeredGoalFx)
                {
                    _hasTriggeredGoalFx = true;
                    _goalBallX = goalTargetX;
                    _goalBallY = goalTargetY;
                    _goalBallVx = 42.0 * scale;
                    _goalBallVy = 15.0 * scale;

                    // Real localized cloth impulse slamming into the upper-back white nylon rope net!
                    for (int c = 2; c < NET_COLS; c++)
                    {
                        for (int r = 1; r < NET_ROWS - 1; r++)
                        {
                            double dist = Math.Sqrt(Math.Pow(c - 5.6, 2) + Math.Pow(r - 1.6, 2));
                            double falloff = Math.Exp(-dist * dist * 0.32);
                            _netVx[c, r] += 265.0 * falloff;
                            _netVy[c, r] += (-65.0 + (r - 1.6) * 28.0) * falloff;
                        }
                    }

                    SpawnBurst(goalTargetX, goalTargetY, 22, Color.FromRgb(239, 68, 68), Color.FromRgb(250, 204, 21), 105.0 * scale);
                    SpawnBurst(goalTargetX, goalTargetY, 10, Color.FromRgb(34, 197, 94), Color.FromRgb(255, 255, 255), 85.0 * scale);
                }

                // Ball catches inside the slack rope net, slows against back rope, and drops softly
                _goalBallX += _goalBallVx * dt;
                _goalBallVx *= Math.Pow(0.08, dt);
                if (_goalBallX > goalBackX - ballR * 0.5)
                {
                    _goalBallX = goalBackX - ballR * 0.5;
                    _goalBallVx = -Math.Abs(_goalBallVx) * 0.25;
                }
                _goalBallVy += 340.0 * scale * dt;
                _goalBallY += _goalBallVy * dt;
                if (_goalBallY > groundY - ballR)
                {
                    _goalBallY = groundY - ballR;
                    _goalBallVy = -Math.Abs(_goalBallVy) * 0.36;
                    if (Math.Abs(_goalBallVy) < 16.0) _goalBallVy = 0.0;
                }

                // While falling inside the back net, gently push nearby rope nodes outward like real loose nylon!
                double ballRowF = ((_goalBallY - (groundY - goalH)) / Math.Max(1.0, goalH)) * (NET_ROWS - 1);
                for (int r = 1; r < NET_ROWS - 1; r++)
                {
                    double dyR = Math.Abs(r - ballRowF);
                    if (dyR < 1.5 && Math.Abs(_goalBallVy) > 15.0)
                    {
                        double push = (1.5 - dyR) * 24.0;
                        _netVx[NET_COLS - 1, r] += push * dt * 10.0;
                        _netVx[NET_COLS - 2, r] += push * dt * 6.0;
                    }
                }

                _ballSpinRad += 7.0 * dt;
                _trailFade = Math.Max(0.0, _trailFade - dt * 0.48);
            }

            // Step 2D soft rope-cloth net spring-mass physics (2 substeps for silky stability)
            StepSoftRopeNet(dt);

            if (!_hasTriggeredLandFx && _t >= T_LAND)
            {
                _hasTriggeredLandFx = true;
                _siuuuShock = 1.0;
                SpawnBurst(celebrateX, groundY - 6.0 * scale, 24, Color.FromRgb(250, 204, 21), Color.FromRgb(220, 38, 38), 115.0 * scale);
                SpawnBurst(celebrateX, groundY - 12.0 * scale, 12, Color.FromRgb(22, 163, 74), Color.FromRgb(255, 255, 255), 95.0 * scale);
            }

            _impactFlash = Math.Max(0.0, _impactFlash - dt * 3.8);
            if (_siuuuShock > 0.001)
            {
                _siuuuShock = Math.Max(0.0, _siuuuShock - dt * 1.85);
            }

            for (int i = _sparks.Count - 1; i >= 0; i--)
            {
                SoccerSpark sp = _sparks[i];
                sp.Life -= dt;
                if (sp.Life <= 0)
                {
                    _sparks.RemoveAt(i);
                    continue;
                }
                sp.X += sp.Vx * dt;
                sp.Y += sp.Vy * dt;
                sp.Vy += 210.0 * scale * dt;
                if (sp.Y > groundY - 1.0)
                {
                    sp.Y = groundY - 1.0;
                    sp.Vy = -Math.Abs(sp.Vy) * 0.35;
                }
                sp.Vx *= 0.96;
            }
        }

        private void StepSoftRopeNet(double dt)
        {
            double subDt = dt * 0.5;
            for (int step = 0; step < 2; step++)
            {
                for (int c = 1; c < NET_COLS; c++)
                {
                    for (int r = 1; r < NET_ROWS - 1; r++)
                    {
                        // Soft neighbor coupling (propagates ripples like real woven nylon ropes!)
                        double avgDx = (_netDx[c - 1, r] + (c + 1 < NET_COLS ? _netDx[c + 1, r] : _netDx[c, r]) + _netDx[c, r - 1] + _netDx[c, r + 1]) * 0.25;
                        double avgDy = (_netDy[c - 1, r] + (c + 1 < NET_COLS ? _netDy[c + 1, r] : _netDy[c, r]) + _netDy[c, r - 1] + _netDy[c, r + 1]) * 0.25;

                        // Gentle stadium breeze flutter so the rope net always feels alive & soft!
                        double breeze = Math.Sin(_ambientWindT + r * 0.7 + c * 0.5) * 0.55 * (c / (double)(NET_COLS - 1));

                        double ax = (avgDx - _netDx[c, r]) * 185.0 - _netDx[c, r] * 28.0 + breeze * 18.0;
                        double ay = (avgDy - _netDy[c, r]) * 185.0 - _netDy[c, r] * 30.0;

                        _netVx[c, r] = (_netVx[c, r] + ax * subDt) * Math.Pow(0.14, subDt);
                        _netVy[c, r] = (_netVy[c, r] + ay * subDt) * Math.Pow(0.14, subDt);
                    }
                }
                for (int c = 1; c < NET_COLS; c++)
                {
                    for (int r = 1; r < NET_ROWS - 1; r++)
                    {
                        _netDx[c, r] = Math.Max(-14.0, Math.Min(34.0, _netDx[c, r] + _netVx[c, r] * subDt));
                        _netDy[c, r] = Math.Max(-16.0, Math.Min(20.0, _netDy[c, r] + _netVy[c, r] * subDt));
                    }
                }
            }
        }

        private static Point EvalFreeKickCurve(double u, double x0, double y0, double x3, double y3, double groundY, double scale)
        {
            if (u < 0.0) u = 0.0;
            if (u > 1.0) u = 1.0;
            double dx = x3 - x0;
            double p1x = x0 + dx * 0.34;
            double p1y = groundY - 128.0 * scale;
            double p2x = x0 + dx * 0.78;
            double p2y = groundY - 114.0 * scale;

            double inv = 1.0 - u;
            double b0 = inv * inv * inv;
            double b1 = 3.0 * inv * inv * u;
            double b2 = 3.0 * inv * u * u;
            double b3 = u * u * u;

            return new Point(
                b0 * x0 + b1 * p1x + b2 * p2x + b3 * x3,
                b0 * y0 + b1 * p1y + b2 * p2y + b3 * y3);
        }

        private void SpawnBurst(double x, double y, int count, Color c1, Color c2, double maxSpd)
        {
            for (int i = 0; i < count; i++)
            {
                if (_sparks.Count > 110) _sparks.RemoveAt(0);
                double a = -Math.PI * 0.95 + _rng.NextDouble() * Math.PI * 0.90;
                double sp = maxSpd * (0.35 + _rng.NextDouble() * 0.75);
                _sparks.Add(new SoccerSpark
                {
                    X = x, Y = y,
                    Vx = Math.Cos(a) * sp,
                    Vy = Math.Sin(a) * sp,
                    Life = 0.45 + _rng.NextDouble() * 0.55,
                    MaxLife = 1.0,
                    Size = 1.8 + _rng.NextDouble() * 2.1,
                    Color = (i % 2 == 0) ? c1 : c2
                });
            }
        }

        public void Render(DrawingContext dc, Rect localTrack, PetConfig cfg)
        {
            double scale = cfg.Scale;
            double left = localTrack.Left;
            double right = localTrack.Right;
            double w = Math.Max(220.0, localTrack.Width);
            double groundY = localTrack.Top;

            double ballR = 6.8 * scale;
            double ballStartX = left + Math.Min(w * 0.24, Math.Max(78.0 * scale, w * 0.20));
            double ballStartY = groundY - ballR;
            double stanceX = Math.Max(left + 22.0 * scale, ballStartX - 58.0 * scale);
            double wallX = left + w * 0.47;
            double goalFrontX = right - 72.0 * scale;
            double goalBackX = right - 10.0 * scale;
            double goalH = 82.0 * scale;
            double goalTargetX = right - 18.0 * scale;
            double goalTargetY = groundY - 62.0 * scale;
            double celebrateX = left + w * 0.64;

            if (cfg.ShowTrackGuide)
            {
                Pen gPen = new Pen(new SolidColorBrush(Color.FromArgb(95, 34, 197, 94)), 2.0);
                gPen.DashStyle = new DashStyle(new double[] { 6.0, 5.0 }, 0.0);
                gPen.Freeze();
                dc.DrawLine(gPen, new Point(left + 12, groundY), new Point(right - 12, groundY));
            }

            // 1) Draw Soft White Woven Nylon Rope Goal Net (behind goalpost, goalkeeper & ball!)
            DrawSoftRopeGoalNet(dc, goalFrontX, goalBackX, groundY, goalH, scale);

            // 2) Draw 4 INDIVIDUAL Cel-Shaded 2018 Spain Defenders with staggered jump timings & distinct poses!
            if (cfg.SoccerShowWall && w > 310.0)
            {
                double wallOpacity = (_t >= T_GOAL) ? Math.Max(0.24, 1.0 - (_t - T_GOAL) * 0.95) : 1.0;
                dc.PushOpacity(wallOpacity);
                DrawSpainWallDefenders(dc, wallX, groundY, scale);
                dc.Pop();
            }

            // 3) Draw 2018 Free-Kick Trajectory Arc
            if (cfg.SoccerShowTrajectory)
            {
                DrawTrajectoryArc(dc, ballStartX, ballStartY, goalTargetX, goalTargetY, groundY, scale);
            }

            // 4) Draw 2018 Adidas Telstar 18 Football
            Point ballPos;
            bool ballInAir = false;
            if (_t < T_KICK)
            {
                ballPos = new Point(ballStartX, ballStartY);
            }
            else if (_t < T_GOAL)
            {
                double u = (_t - T_KICK) / (T_GOAL - T_KICK);
                ballPos = EvalFreeKickCurve(u, ballStartX, ballStartY, goalTargetX, goalTargetY, groundY, scale);
                ballInAir = true;
            }
            else
            {
                ballPos = new Point(_goalBallX, _goalBallY);
            }
            DrawTelstar18Ball(dc, ballPos, ballR, _ballSpinRad, ballInAir);

            if (_impactFlash > 0.02)
            {
                double ir = (1.0 - _impactFlash) * 26.0 * scale + 6.0 * scale;
                Pen ip = new Pen(new SolidColorBrush(Color.FromArgb((byte)(_impactFlash * 220), 253, 224, 71)), 2.2);
                ip.Freeze();
                dc.DrawEllipse(null, ip, new Point(ballStartX, ballStartY), ir, ir * 0.72);
            }

            // 5) Draw Glossy White Cylindrical Goalpost & Crossbar in front of net & ball
            DrawGoalFrontPost(dc, goalFrontX, goalBackX, groundY, goalH, scale);

            // 6) Draw REAL Cel-Shaded 2018 Spain #1 Goalkeeper standing OUT in front of goal mouth!
            DrawDeGeaSprite(dc, goalFrontX - 20.0 * scale, groundY, scale);

            // 7) Draw CR7 6-Pose Cel-Shaded Sprite
            DrawCR7(dc, stanceX, ballStartX, celebrateX, groundY, scale);

            // 8) SIUUU Landing Shockwave Ring
            if (_siuuuShock > 0.02)
            {
                double progress = 1.0 - _siuuuShock;
                double rx = (18.0 + progress * 72.0) * scale;
                double ry = (5.0 + progress * 16.0) * scale;
                byte a = (byte)(_siuuuShock * 210);
                Pen shockPen = new Pen(new SolidColorBrush(Color.FromArgb(a, 250, 204, 21)), 2.5 * _siuuuShock + 0.6);
                shockPen.Freeze();
                dc.DrawEllipse(null, shockPen, new Point(celebrateX, groundY), rx, ry);

                Pen shockInner = new Pen(new SolidColorBrush(Color.FromArgb((byte)(a * 0.75), 220, 38, 38)), 1.5);
                shockInner.Freeze();
                dc.DrawEllipse(null, shockInner, new Point(celebrateX, groundY), rx * 0.68, ry * 0.68);
            }

            // 9) Celebration Confetti / Sparks
            for (int i = 0; i < _sparks.Count; i++)
            {
                SoccerSpark sp = _sparks[i];
                double a = Math.Max(0.0, Math.Min(1.0, sp.Life / sp.MaxLife));
                SolidColorBrush br = new SolidColorBrush(Color.FromArgb((byte)(a * 245), sp.Color.R, sp.Color.G, sp.Color.B));
                br.Freeze();
                dc.DrawEllipse(br, null, new Point(sp.X, sp.Y), sp.Size, sp.Size);
            }
        }

        private void DrawSoftRopeGoalNet(DrawingContext dc, double frontX, double backX, double groundY, double goalH, double scale)
        {
            double topY = groundY - goalH;
            double backTopY = topY + 11.0 * scale;

            // Compute live world coordinates of every (c, r) rope-cloth node with natural gravity sag!
            Point[,] pts = new Point[NET_COLS, NET_ROWS];
            for (int c = 0; c < NET_COLS; c++)
            {
                double fc = c / (double)(NET_COLS - 1);
                for (int r = 0; r < NET_ROWS; r++)
                {
                    double fr = r / (double)(NET_ROWS - 1);
                    // Natural slack rope sag: roof drapes gently downward, back vertical drapes slightly inward!
                    double baseX = frontX + (backX - frontX) * fc;
                    double yTopAtC = topY + (backTopY - topY) * fc;
                    double baseY = yTopAtC + (groundY - yTopAtC) * fr;

                    // Gravity catenary sag on roof & middle of slack nylon net
                    double roofSag = Math.Sin(Math.PI * fc) * (1.0 - fr) * 6.5 * scale;
                    double backDrapeX = -Math.Sin(Math.PI * fr) * fc * 5.2 * scale; // soft inward hang of slack back rope!
                    double midSagY = Math.Sin(Math.PI * fc) * Math.Sin(Math.PI * fr) * 4.5 * scale;

                    pts[c, r] = new Point(
                        baseX + backDrapeX + _netDx[c, r] * scale,
                        baseY + roofSag + midSagY + _netDy[c, r] * scale);
                }
            }

            // Very soft translucent interior depth shade following the billowing cloth outline (NO hard cage!)
            StreamGeometry clothShade = new StreamGeometry();
            using (StreamGeometryContext g = clothShade.Open())
            {
                g.BeginFigure(pts[0, 0], true, true);
                for (int c = 1; c < NET_COLS; c++) g.LineTo(pts[c, 0], false, true);
                for (int r = 1; r < NET_ROWS; r++) g.LineTo(pts[NET_COLS - 1, r], false, true);
                for (int c = NET_COLS - 2; c >= 0; c--) g.LineTo(pts[c, NET_ROWS - 1], false, true);
            }
            clothShade.Freeze();
            SolidColorBrush softShade = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255));
            softShade.Freeze();
            dc.DrawGeometry(softShade, null, clothShade);

            // Soft rope drop-shadow pen + warm off-white braided nylon rope pen!
            Pen ropeShadow = new Pen(new SolidColorBrush(Color.FromArgb(75, 0, 0, 0)), 1.9);
            ropeShadow.StartLineCap = PenLineCap.Round;
            ropeShadow.EndLineCap = PenLineCap.Round;
            ropeShadow.Freeze();

            Pen ropeWhite = new Pen(new SolidColorBrush(Color.FromArgb(175, 244, 247, 250)), 1.15);
            ropeWhite.StartLineCap = PenLineCap.Round;
            ropeWhite.EndLineCap = PenLineCap.Round;
            ropeWhite.Freeze();

            Pen ropeEdgeThick = new Pen(new SolidColorBrush(Color.FromArgb(210, 248, 250, 252)), 1.65);
            ropeEdgeThick.StartLineCap = PenLineCap.Round;
            ropeEdgeThick.EndLineCap = PenLineCap.Round;
            ropeEdgeThick.Freeze();

            // Draw smooth sagging curved horizontal & vertical nylon rope strands (NO stiff straight grid!)
            // First pass: soft dark shadow (+1px down) so white braided cord pops naturally on any dark/light UI
            DrawRopeMeshPass(dc, pts, ropeShadow, ropeShadow, 0.8, 1.0);
            // Second pass: crisp off-white soft braided nylon ropes + slightly thicker slack top/back border cords
            DrawRopeMeshPass(dc, pts, ropeWhite, ropeEdgeThick, 0.0, 0.0);

            // Tiny woven rope knot beads at interior intersections for authentic knotted rope-net feel!
            SolidColorBrush knotBrush = new SolidColorBrush(Color.FromArgb(165, 255, 255, 255));
            knotBrush.Freeze();
            for (int c = 1; c < NET_COLS; c++)
            {
                for (int r = 1; r < NET_ROWS - 1; r++)
                {
                    dc.DrawEllipse(knotBrush, null, pts[c, r], 1.15, 1.15);
                }
            }
        }

        private static void DrawRopeMeshPass(DrawingContext dc, Point[,] pts, Pen innerPen, Pen borderCordPen, double ox, double oy)
        {
            // Horizontal sagging rope cords (smooth curved splines through cloth nodes!)
            for (int r = 0; r < NET_ROWS; r++)
            {
                StreamGeometry g = new StreamGeometry();
                using (StreamGeometryContext ctx = g.Open())
                {
                    ctx.BeginFigure(new Point(pts[0, r].X + ox, pts[0, r].Y + oy), false, false);
                    for (int c = 1; c < NET_COLS; c++)
                    {
                        Point prev = pts[c - 1, r];
                        Point cur = pts[c, r];
                        // Subtle individual catenary rope dip between knots!
                        Point ctrl = new Point((prev.X + cur.X) * 0.5 + ox, (prev.Y + cur.Y) * 0.5 + 1.4 + oy);
                        ctx.QuadraticBezierTo(ctrl, new Point(cur.X + ox, cur.Y + oy), true, true);
                    }
                }
                g.Freeze();
                dc.DrawGeometry(null, (r == 0 || r == NET_ROWS - 1) ? borderCordPen : innerPen, g);
            }

            // Vertical draping rope cords (curvy slack nylon, NOT rigid iron bars!)
            for (int c = 1; c < NET_COLS; c++)
            {
                StreamGeometry g = new StreamGeometry();
                using (StreamGeometryContext ctx = g.Open())
                {
                    ctx.BeginFigure(new Point(pts[c, 0].X + ox, pts[c, 0].Y + oy), false, false);
                    for (int r = 1; r < NET_ROWS; r++)
                    {
                        Point prev = pts[c, r - 1];
                        Point cur = pts[c, r];
                        Point ctrl = new Point((prev.X + cur.X) * 0.5 - 0.6 + ox, (prev.Y + cur.Y) * 0.5 + oy);
                        ctx.QuadraticBezierTo(ctrl, new Point(cur.X + ox, cur.Y + oy), true, true);
                    }
                }
                g.Freeze();
                dc.DrawGeometry(null, (c == NET_COLS - 1) ? borderCordPen : innerPen, g);
            }
        }

        private static void DrawGoalFrontPost(DrawingContext dc, double frontX, double backX, double groundY, double goalH, double scale)
        {
            double topY = groundY - goalH;
            // Cylindrical shaded glossy white stadium aluminum goalpost
            Pen postShadow = new Pen(new SolidColorBrush(Color.FromArgb(120, 15, 23, 42)), 4.6 * scale);
            postShadow.StartLineCap = PenLineCap.Round;
            postShadow.EndLineCap = PenLineCap.Round;
            postShadow.Freeze();
            dc.DrawLine(postShadow, new Point(frontX + 0.8, groundY), new Point(frontX + 0.8, topY));

            Pen postWhite = new Pen(new SolidColorBrush(Color.FromRgb(248, 250, 252)), 3.5 * scale);
            postWhite.StartLineCap = PenLineCap.Round;
            postWhite.EndLineCap = PenLineCap.Round;
            postWhite.Freeze();
            dc.DrawLine(postWhite, new Point(frontX, groundY), new Point(frontX, topY));
            // Perspective crossbar stub angled cleanly back-left
            dc.DrawLine(postWhite, new Point(frontX, topY), new Point(frontX + 18.0 * scale, topY - 4.0 * scale));
        }

        private void DrawDeGeaSprite(DrawingContext dc, double baseX, double groundY, double scale)
        {
            string res = "degea_ready.png";
            double px = baseX;
            double py = groundY;
            double rotDeg = 0.0;
            double keeperH = 66.0 * scale;

            if (_t < T_DIVE)
            {
                // Athletic crouched goalkeeper ready stance with tense lateral anticipation bounce!
                res = "degea_ready.png";
                double readyBob = Math.Sin(_t * 6.5) * 1.4 * scale;
                px = baseX + Math.Sin(_t * 2.4) * 2.0 * scale;
                py = groundY + Math.Min(0.0, readyBob);
            }
            else if (_t < T_GOAL + 0.72)
            {
                // Dramatic airborne full-stretch diving save reaching desperately toward the top-right corner!
                double u = (_t - T_DIVE) / ((T_GOAL + 0.72) - T_DIVE);
                if (u < 0.0) u = 0.0;
                if (u > 1.0) u = 1.0;
                res = "degea_dive.png";
                keeperH = 66.0 * scale;
                double arc = Math.Sin(Math.PI * Math.Min(1.0, u * 1.08));
                px = baseX + u * 20.0 * scale;
                py = groundY - arc * 15.0 * scale;
                rotDeg = -6.0 + u * 24.0; // leaps back toward goal mouth, fingertips grazing under crossbar!
            }
            else
            {
                // Lands cleanly just outside goal line watching CR7 celebrate
                res = "degea_ready.png";
                px = baseX + 8.0 * scale;
                py = groundY;
            }

            BitmapSource sprite = MotoRenderer.GetSprite(res);
            if (sprite == null) return;

            double aspect = sprite.PixelWidth / (double)sprite.PixelHeight;
            double drawW = keeperH * aspect;
            double drawH = keeperH;

            double hAbove = Math.Max(0.0, groundY - py);
            double shScale = Math.Max(0.4, 1.0 - hAbove / (70.0 * scale));
            RadialGradientBrush shGrad = new RadialGradientBrush(
                Color.FromArgb((byte)(100 * shScale), 0, 0, 0),
                Color.FromArgb(0, 0, 0, 0));
            shGrad.Freeze();
            dc.DrawEllipse(shGrad, null, new Point(px, groundY + 0.6), 18.0 * scale * shScale, 3.2 * scale * shScale);

            dc.PushTransform(new TranslateTransform(px, py));
            dc.PushTransform(new RotateTransform(rotDeg));
            dc.DrawImage(sprite, new Rect(-drawW * 0.5, -drawH, drawW, drawH));
            dc.Pop();
            dc.Pop();
        }

        private void DrawSpainWallDefenders(DrawingContext dc, double wallX, double groundY, double scale)
        {
            // 4 separate defenders spaced naturally apart, each with unique reaction delay, jump height, pose, and body tilt!
            double[] dxOffsets = new double[] { -38.0, -13.0, 13.0, 38.0 };
            double[] baseHeights = new double[] { 64.0, 68.0, 66.0, 65.0 };
            double[] delays = new double[] { 0.05, 0.12, 0.21, 0.30 };
            double[] durations = new double[] { 0.52, 0.72, 0.66, 0.58 };
            double[] jumpHeights = new double[] { 5.0, 26.0, 17.0, 10.0 };
            double[] airTilts = new double[] { -4.0, 2.0, 6.5, 9.0 };
            double[] breathPhases = new double[] { 0.0, 1.4, 2.8, 4.3 };
            string[] readySprites = new string[] { "wall_d1.png", "wall_d4.png", "wall_d1.png", "wall_d4.png" };
            string[] actionSprites = new string[] { "wall_d1.png", "wall_d2.png", "wall_d3.png", "wall_d4.png" };

            for (int i = 0; i < 4; i++)
            {
                double px = wallX + dxOffsets[i] * scale;
                double h = baseHeights[i] * scale;
                double jumpStart = T_KICK + delays[i];
                double jumpEnd = jumpStart + durations[i];

                string res = readySprites[i];
                double jumpY = 0.0;
                double rotDeg = (i == 0) ? -1.5 : (i == 3 ? 2.0 : 0.0);
                double sx = (i == 2) ? 0.94 : 1.0;
                double sy = 1.0;

                if (_t < jumpStart)
                {
                    // Pre-kick: individual subtle breathing & anticipation crouch just before liftoff!
                    double preCrouch = (jumpStart - _t);
                    if (_t >= T_KICK && preCrouch > 0.0 && preCrouch < 0.09)
                    {
                        double cu = 1.0 - (preCrouch / 0.09);
                        sy = 1.0 - cu * 0.07;
                        sx *= 1.0 + cu * 0.04;
                    }
                    else
                    {
                        sy = 1.0 + Math.Sin(_t * 3.8 + breathPhases[i]) * 0.015;
                    }
                }
                else if (_t <= jumpEnd)
                {
                    double u = (_t - jumpStart) / durations[i];
                    double arc = Math.Sin(Math.PI * u);
                    res = actionSprites[i];
                    jumpY = arc * jumpHeights[i] * scale;
                    rotDeg = airTilts[i] * arc;
                    if (i == 1) sy = 1.0 + arc * 0.04; // tallest explosive stretch
                    else if (i == 2) sy = 1.0 - arc * 0.03; // tucked bent-knee jump
                }
                else if (_t < jumpEnd + 0.14)
                {
                    // Soft staggered landing cushion
                    double lu = (_t - jumpEnd) / 0.14;
                    double sq = Math.Sin(Math.PI * lu) * 0.07;
                    res = readySprites[i];
                    sy = 1.0 - sq;
                    sx *= 1.0 + sq * 0.5;
                }

                BitmapSource sprite = MotoRenderer.GetSprite(res);
                if (sprite == null) continue;
                double drawW = h * (sprite.PixelWidth / (double)sprite.PixelHeight);

                // Individual ground shadow shrinking independently with each defender's jump height
                double shScale = Math.Max(0.35, 1.0 - jumpY / (55.0 * scale));
                RadialGradientBrush shGrad = new RadialGradientBrush(
                    Color.FromArgb((byte)(100 * shScale), 0, 0, 0),
                    Color.FromArgb(0, 0, 0, 0));
                shGrad.Freeze();
                dc.DrawEllipse(shGrad, null, new Point(px, groundY + 0.7), 12.5 * scale * shScale, 3.0 * scale * shScale);

                dc.PushTransform(new TranslateTransform(px, groundY - jumpY));
                dc.PushTransform(new RotateTransform(rotDeg));
                dc.PushTransform(new ScaleTransform(sx, sy));
                dc.DrawImage(sprite, new Rect(-drawW * 0.5, -h, drawW, h));
                dc.Pop();
                dc.Pop();
                dc.Pop();
            }
        }

        private void DrawCR7(DrawingContext dc, double stanceX, double ballStartX, double celebrateX, double groundY, double scale)
        {
            string resName = "cr7_stance.png";
            double px = stanceX;
            double py = groundY;
            double sx = 1.0;
            double sy = 1.0;
            double rotDeg = 0.0;
            double playerH = 74.0 * scale;

            if (_t < T_RUNUP)
            {
                resName = "cr7_stance.png";
                px = stanceX;
                sy = 1.0 + Math.Sin(_t * 4.5) * 0.018;
            }
            else if (_t < T_KICK)
            {
                double u = (_t - T_RUNUP) / (T_KICK - T_RUNUP);
                resName = "cr7_run.png";
                px = stanceX + (ballStartX - 16.0 * scale - stanceX) * (u * u);
                py = groundY - Math.Abs(Math.Sin(u * Math.PI * 3.0)) * 4.5 * scale;
                rotDeg = 4.0 * u;
            }
            else if (_t < T_GOAL)
            {
                double u = (_t - T_KICK) / (T_GOAL - T_KICK);
                resName = "cr7_kick.png";
                px = ballStartX - 12.0 * scale + Math.Min(1.0, u * 2.5) * 14.0 * scale;
                rotDeg = -4.0 * Math.Max(0.0, 1.0 - u * 2.2);
            }
            else if (_t < T_JUMP)
            {
                double u = (_t - T_GOAL) / (T_JUMP - T_GOAL);
                resName = "cr7_joy_run.png";
                double startRunX = ballStartX + 4.0 * scale;
                px = startRunX + (celebrateX - startRunX) * u;
                py = groundY - Math.Abs(Math.Sin(u * Math.PI * 3.5)) * 6.5 * scale;
            }
            else if (_t < T_LAND)
            {
                double u = (_t - T_JUMP) / (T_LAND - T_JUMP);
                resName = "cr7_jump_spin.png";
                px = celebrateX;
                double jumpArc = Math.Sin(Math.PI * u) * 44.0 * scale;
                py = groundY - jumpArc;
                // Natural athletic spin without paper-thin horizontal squashing!
                double spinCos = Math.Cos(Math.PI * u);
                sx = (spinCos >= 0 ? 1.0 : -1.0) * Math.Max(0.64, Math.Abs(spinCos));
                rotDeg = Math.Sin(Math.PI * u) * -7.0;
            }
            else
            {
                double u = (_t - T_LAND) / (T_END - T_LAND);
                resName = "cr7_siuuu.png";
                px = celebrateX;
                py = groundY;
                if (u < 0.14)
                {
                    double bu = u / 0.14;
                    double squish = Math.Sin(Math.PI * bu) * 0.12;
                    sy = 1.0 - squish;
                    sx = 1.0 + squish * 0.65;
                }
            }

            BitmapSource sprite = MotoRenderer.GetSprite(resName);
            if (sprite == null) return;

            double aspect = sprite.PixelWidth / (double)sprite.PixelHeight;
            double drawW = playerH * aspect;
            double drawH = playerH;

            PlayerHitX = px;
            PlayerHitY = py - drawH * 0.5;

            double heightAboveGround = Math.Max(0.0, groundY - py);
            double shScale = Math.Max(0.35, 1.0 - heightAboveGround / (90.0 * scale));
            RadialGradientBrush shGrad = new RadialGradientBrush(
                Color.FromArgb((byte)(115 * shScale), 0, 0, 0),
                Color.FromArgb(0, 0, 0, 0));
            shGrad.Freeze();
            dc.DrawEllipse(shGrad, null, new Point(px, groundY + 0.8), 19.0 * scale * shScale, 3.6 * scale * shScale);

            dc.PushTransform(new TranslateTransform(px, py));
            dc.PushTransform(new RotateTransform(rotDeg));
            dc.PushTransform(new ScaleTransform(sx, sy));
            dc.DrawImage(sprite, new Rect(-drawW * 0.5, -drawH, drawW, drawH));
            dc.Pop();
            dc.Pop();
            dc.Pop();
        }

        private void DrawTrajectoryArc(DrawingContext dc, double x0, double y0, double x3, double y3, double groundY, double scale)
        {
            if (_t < T_KICK)
            {
                StreamGeometry aim = new StreamGeometry();
                using (StreamGeometryContext g = aim.Open())
                {
                    for (int i = 0; i <= 24; i++)
                    {
                        Point p = EvalFreeKickCurve(i / 24.0, x0, y0, x3, y3, groundY, scale);
                        if (i == 0) g.BeginFigure(p, false, false);
                        else g.LineTo(p, true, true);
                    }
                }
                aim.Freeze();
                Pen aimPen = new Pen(new SolidColorBrush(Color.FromArgb(62, 250, 204, 21)), 1.5);
                aimPen.DashStyle = new DashStyle(new double[] { 4.0, 6.0 }, 0.0);
                aimPen.Freeze();
                dc.DrawGeometry(null, aimPen, aim);
            }

            if (_ballTrail.Count >= 2 && _trailFade > 0.02)
            {
                StreamGeometry curve = new StreamGeometry();
                using (StreamGeometryContext g = curve.Open())
                {
                    g.BeginFigure(_ballTrail[0], false, false);
                    for (int i = 1; i < _ballTrail.Count; i++)
                    {
                        g.LineTo(_ballTrail[i], true, true);
                    }
                }
                curve.Freeze();

                byte aOuter = (byte)(_trailFade * 125);
                byte aCore = (byte)(_trailFade * 225);
                LinearGradientBrush outerGrad = new LinearGradientBrush(
                    Color.FromArgb(0, 220, 38, 38),
                    Color.FromArgb(aOuter, 239, 68, 68),
                    new Point(0, 0.5), new Point(1, 0.5));
                outerGrad.Freeze();
                Pen outerPen = new Pen(outerGrad, 5.2 * scale);
                outerPen.StartLineCap = PenLineCap.Round;
                outerPen.EndLineCap = PenLineCap.Round;
                outerPen.Freeze();
                dc.DrawGeometry(null, outerPen, curve);

                LinearGradientBrush coreGrad = new LinearGradientBrush(
                    Color.FromArgb(0, 250, 204, 21),
                    Color.FromArgb(aCore, 254, 240, 138),
                    new Point(0, 0.5), new Point(1, 0.5));
                coreGrad.Freeze();
                Pen corePen = new Pen(coreGrad, 2.2 * scale);
                corePen.StartLineCap = PenLineCap.Round;
                corePen.EndLineCap = PenLineCap.Round;
                corePen.Freeze();
                dc.DrawGeometry(null, corePen, curve);
            }
        }

        private static void DrawTelstar18Ball(DrawingContext dc, Point center, double r, double spinRad, bool inAir)
        {
            if (inAir)
            {
                RadialGradientBrush aura = new RadialGradientBrush(
                    Color.FromArgb(135, 253, 224, 71),
                    Color.FromArgb(0, 253, 224, 71));
                aura.Freeze();
                dc.DrawEllipse(aura, null, center, r * 1.9, r * 1.9);
            }

            dc.PushTransform(new TranslateTransform(center.X, center.Y));

            RadialGradientBrush sphereGrad = new RadialGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromRgb(255, 255, 255), 0.0),
                    new GradientStop(Color.FromRgb(235, 240, 246), 0.62),
                    new GradientStop(Color.FromRgb(148, 163, 184), 1.0)
                });
            sphereGrad.GradientOrigin = new Point(0.32, 0.28);
            sphereGrad.Center = new Point(0.38, 0.35);
            sphereGrad.Freeze();
            Pen outline = new Pen(new SolidColorBrush(Color.FromRgb(30, 41, 59)), 0.9);
            outline.Freeze();
            dc.DrawEllipse(sphereGrad, outline, new Point(0, 0), r, r);

            EllipseGeometry clip = new EllipseGeometry(new Point(0, 0), r - 0.5, r - 0.5);
            clip.Freeze();
            dc.PushClip(clip);
            dc.PushTransform(new RotateTransform(spinRad * 180.0 / Math.PI));

            SolidColorBrush pDark = new SolidColorBrush(Color.FromRgb(24, 24, 27));
            pDark.Freeze();
            SolidColorBrush pGray = new SolidColorBrush(Color.FromRgb(100, 116, 139));
            pGray.Freeze();

            dc.DrawRectangle(pDark, null, new Rect(-r * 0.28, -r * 0.28, r * 0.56, r * 0.48));
            dc.DrawRectangle(pGray, null, new Rect(-r * 0.95, -r * 0.30, r * 0.45, r * 0.52));
            dc.DrawRectangle(pDark, null, new Rect(r * 0.48, -r * 0.22, r * 0.48, r * 0.48));
            dc.DrawRectangle(pGray, null, new Rect(-r * 0.22, r * 0.46, r * 0.50, r * 0.45));
            dc.DrawRectangle(pDark, null, new Rect(-r * 0.26, -r * 0.95, r * 0.48, r * 0.42));

            dc.Pop();
            dc.Pop();
            dc.Pop();
        }
    }
}
