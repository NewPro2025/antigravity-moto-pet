using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using WinForms = System.Windows.Forms;

namespace AntigravityMotoPet
{
    public class PetRenderHost : FrameworkElement
    {
        public Action<DrawingContext> RenderCallback;

        public PetRenderHost()
        {
            IsHitTestVisible = false;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            if (RenderCallback != null)
            {
                RenderCallback(drawingContext);
            }
        }
    }

    public class OverlayWindow : Window
    {
        private readonly PetConfig _config;
        private readonly WindowTracker _tracker;
        private readonly SoccerPetEngine _soccer = new SoccerPetEngine();
        private readonly PetRenderHost _renderHost;
        private readonly Grid _rootGrid;
        private readonly Canvas _calibLayer;
        private readonly Border _calibBox;
        private readonly Border _calibToolbar;
        private readonly TextBlock _calibInfoText;
        private readonly Random _rng = new Random();

        private WinForms.NotifyIcon _trayIcon;
        private Icon _trayHIcon;
        private ControlPanelWindow _controlPanel;
        private const int HOTKEY_ID = 9001;

        // Track & window coordinates (in screen DIPs)
        private Rect _trackScreenDip;
        private double _activeCornerRadiusDip = 20.0;
        private Rect _lastAgyWinDip = Rect.Empty;
        private bool _hasAgyWindow;
        private bool _isAgyActive;
        private bool _hasLockedFirstTrack;
        private double _windowMargin = 115.0;

        // Motorcycle physics & rider posture state
        private double _arcS = 80.0;
        private double _orbitPhase = 0.0;
        private double _orbitScaleFactor = 1.0;
        private double _orbitBankDeg = 0.0;
        private bool _currentFlipX = false;
        private int _dir = 1;
        private double _speed = 115.0;
        private double _wheelAngleRad;
        private double _wheelieDeg;
        private double _wheelieVel;
        private double _squishY;
        private double _tuckAmount;
        private double _typingEnergy;
        private double _nitroTimer;
        private double _totalTime;
        private bool _parked;

        // Local coordinates of bike center inside this overlay window (for hit-testing)
        private double _bikeLocalX = 200.0;
        private double _bikeLocalY = 120.0;
        private double _bikeLocalContactX = 200.0;
        private double _bikeLocalContactY = 120.0;

        // Drag-to-pick-up state
        private bool _mouseDownOnBike;
        private bool _isDraggingBike;
        private System.Windows.Point _mouseDownLocal;
        private System.Windows.Point _dragLocalPos;
        private double _dragVelX;
        private DateTime _lastClickTime = DateTime.MinValue;

        // Calibration mode state
        private bool _calibrating;
        private Rect _calibRectDip;
        private double _calibCornerRadius = 20.0;
        private string _calibDragMode;
        private System.Windows.Point _calibDragStart;
        private Rect _calibStartRect;

        // Particles (subtle exhaust wisps + corner sparks — NO floating text bubbles!)
        private readonly List<Particle> _particles = new List<Particle>();

        private DateTime _lastFrameTime = DateTime.UtcNow;
        private DateTime _lastWindowSync = DateTime.MinValue;

        public OverlayWindow()
        {
            _config = PetConfig.Load();
            _tracker = new WindowTracker();
            _tracker.SetEnableAutoDetect(_config.AutoDetectInputBox);

            Title = "Antigravity 雅马哈摩托车宠物";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = System.Windows.Media.Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;

            _trackScreenDip = new Rect(_config.FreeLeft, _config.FreeTop, _config.FreeWidth, _config.FreeHeight);
            _activeCornerRadiusDip = _config.AnchorCornerRadius;
            _calibCornerRadius = _config.AnchorCornerRadius;

            _rootGrid = new Grid();
            _rootGrid.Background = null;

            _renderHost = new PetRenderHost();
            _renderHost.RenderCallback = RenderFrame;
            _rootGrid.Children.Add(_renderHost);

            // Calibration overlay UI (hidden unless user invokes manual calibration)
            _calibLayer = new Canvas();
            _calibLayer.Visibility = Visibility.Collapsed;
            _calibLayer.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(35, 15, 23, 42));

            _calibBox = new Border();
            _calibBox.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(56, 189, 248));
            _calibBox.BorderThickness = new Thickness(2.5);
            _calibBox.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(40, 56, 189, 248));
            _calibBox.CornerRadius = new CornerRadius(_calibCornerRadius);
            _calibBox.Cursor = Cursors.SizeAll;

            _calibBox.MouseLeftButtonDown += OnCalibBoxMouseDown;
            _calibBox.MouseMove += OnCalibBoxMouseMove;
            _calibBox.MouseLeftButtonUp += OnCalibBoxMouseUp;
            _calibLayer.Children.Add(_calibBox);

            _calibToolbar = new Border();
            _calibToolbar.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(240, 15, 23, 42));
            _calibToolbar.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(56, 189, 248));
            _calibToolbar.BorderThickness = new Thickness(1.5);
            _calibToolbar.CornerRadius = new CornerRadius(12);
            _calibToolbar.Padding = new Thickness(12, 8, 12, 8);

            StackPanel barStack = new StackPanel();
            barStack.Orientation = Orientation.Horizontal;

            _calibInfoText = new TextBlock();
            _calibInfoText.Foreground = System.Windows.Media.Brushes.White;
            _calibInfoText.VerticalAlignment = VerticalAlignment.Center;
            _calibInfoText.Margin = new Thickness(0, 0, 12, 0);
            _calibInfoText.FontSize = 12;
            barStack.Children.Add(_calibInfoText);

            Button rMinus = MakeToolButton("圆角 -", delegate { AdjustCalibRadius(-4); });
            Button rPlus = MakeToolButton("圆角 +", delegate { AdjustCalibRadius(4); });
            Button btnSave = MakeToolButton("✓ 确认锁定", FinishCalibration);
            btnSave.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(37, 99, 235));
            Button btnCancel = MakeToolButton("取消", CancelCalibration);

            barStack.Children.Add(rMinus);
            barStack.Children.Add(rPlus);
            barStack.Children.Add(btnSave);
            barStack.Children.Add(btnCancel);
            _calibToolbar.Child = barStack;
            _calibLayer.Children.Add(_calibToolbar);

            _rootGrid.Children.Add(_calibLayer);
            Content = _rootGrid;

            MouseLeftButtonDown += OnWindowMouseLeftDown;
            MouseMove += OnWindowMouseMove;
            MouseLeftButtonUp += OnWindowMouseLeftUp;
            MouseRightButtonUp += OnWindowMouseRightUp;

            SourceInitialized += OnWindowSourceInitialized;
            Loaded += OnWindowLoaded;
            Closed += OnWindowClosed;

            SetupTrayIcon();
        }

        private static Button MakeToolButton(string text, Action onClick)
        {
            Button b = new Button();
            b.Content = text;
            b.Foreground = System.Windows.Media.Brushes.White;
            b.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(51, 65, 85));
            b.BorderThickness = new Thickness(0);
            b.Padding = new Thickness(10, 5, 10, 5);
            b.Margin = new Thickness(4, 0, 0, 0);
            b.Cursor = Cursors.Hand;
            b.Click += delegate { onClick(); };
            return b;
        }

        private void OnWindowSourceInitialized(object sender, EventArgs e)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            ApplyClickThroughStyle();

            HwndSource src = HwndSource.FromHwnd(hwnd);
            if (src != null)
            {
                src.AddHook(WndProcHook);
            }

            // Global hotkey Ctrl+Alt+M to toggle Control Panel anytime!
            NativeMethods.RegisterHotKey(hwnd, HOTKEY_ID, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, NativeMethods.VK_M);
        }

        public void ApplyClickThroughStyle()
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            long exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE);
            exStyle |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
            bool passThrough = !_calibrating && !_config.DisableClickThrough;
            if (passThrough)
            {
                exStyle |= NativeMethods.WS_EX_TRANSPARENT;
            }
            else
            {
                exStyle &= ~((long)NativeMethods.WS_EX_TRANSPARENT);
            }
            NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, exStyle);
        }

        private IntPtr WndProcHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt32() == HOTKEY_ID)
            {
                ToggleControlPanel();
                handled = true;
                return IntPtr.Zero;
            }
            if (msg == NativeMethods.WM_NCHITTEST)
            {
                if (_calibrating)
                {
                    return IntPtr.Zero;
                }
                if (!_config.DisableClickThrough)
                {
                    handled = true;
                    return new IntPtr(NativeMethods.HTTRANSPARENT);
                }
                if (_isDraggingBike || _mouseDownOnBike)
                {
                    return IntPtr.Zero;
                }

                int sx = (short)(lParam.ToInt64() & 0xFFFF);
                int sy = (short)((lParam.ToInt64() >> 16) & 0xFFFF);
                try
                {
                    System.Windows.Point local = PointFromScreen(new System.Windows.Point(sx, sy));
                    double hitX = ((PetKind)_config.PetKindIndex == PetKind.CR7FreeKick) ? _soccer.PlayerHitX : _bikeLocalX;
                    double hitY = ((PetKind)_config.PetKindIndex == PetKind.CR7FreeKick) ? _soccer.PlayerHitY : _bikeLocalY;
                    double dx = local.X - hitX;
                    double dy = local.Y - hitY;
                    double hitR = 48.0 * _config.Scale;
                    if (dx * dx + dy * dy <= hitR * hitR)
                    {
                        return IntPtr.Zero;
                    }
                }
                catch
                {
                }

                handled = true;
                return new IntPtr(NativeMethods.HTTRANSPARENT);
            }
            return IntPtr.Zero;
        }

        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            SyncOverlayBoundsToTrack(true);
            CompositionTarget.Rendering += OnCompositionRendering;

            // Show floating Control Panel immediately on startup so user can Pause / adjust easily!
            _controlPanel = new ControlPanelWindow(this, _config);
            _controlPanel.Show();
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            CompositionTarget.Rendering -= OnCompositionRendering;
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero) NativeMethods.UnregisterHotKey(hwnd, HOTKEY_ID);
            }
            catch
            {
            }
            if (_controlPanel != null)
            {
                _controlPanel.ForceClose();
                _controlPanel = null;
            }
            if (_tracker != null) _tracker.Dispose();
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
            if (_trayHIcon != null) _trayHIcon.Dispose();
            _config.Save();
        }

        public void ToggleControlPanel()
        {
            if (_controlPanel == null)
            {
                _controlPanel = new ControlPanelWindow(this, _config);
            }
            if (_controlPanel.IsVisible)
            {
                _controlPanel.Hide();
            }
            else
            {
                _controlPanel.SyncFromConfig();
                _controlPanel.Show();
                _controlPanel.Activate();
            }
        }

        public void TogglePause()
        {
            _config.IsPaused = !_config.IsPaused;
            if (_config.IsPaused) _speed = 0.0;
            _config.Save();
        }

        public void ReverseDirection()
        {
            _dir = -_dir;
        }

        public void ApplyPetKind(PetKind kind)
        {
            _config.PetKindIndex = (int)kind;
            _config.Save();
            if (kind == PetKind.CR7FreeKick)
            {
                _soccer.ResetCycle(false);
            }
            SyncOverlayBoundsToTrack(true);
        }

        public void TriggerSoccerKick()
        {
            _config.IsPaused = false;
            _soccer.TriggerKickNow();
        }

        public void ApplySkin(int idx)
        {
            SetSkin(idx);
        }

        public void ApplyTrackMode(TrackMode mode)
        {
            SetTrackMode(mode);
        }

        public void OnVisualSettingsChanged()
        {
            _config.Save();
            SyncTargetWindow();
            SyncOverlayBoundsToTrack(true);
        }

        public void ResetAutoTrack()
        {
            _config.HasCalibratedAnchor = false;
            _config.AutoDetectInputBox = true;
            _config.OffsetX = 0.0;
            _config.OffsetY = 0.0;
            _tracker.SetEnableAutoDetect(true);
            _tracker.ResetCache();
            _hasLockedFirstTrack = false;
            _config.Save();
        }

        public void QuitApplication()
        {
            Close();
        }

        private Matrix GetFromDeviceMatrix()
        {
            PresentationSource src = PresentationSource.FromVisual(this);
            if (src != null && src.CompositionTarget != null)
            {
                return src.CompositionTarget.TransformFromDevice;
            }
            return Matrix.Identity;
        }

        private Rect PxToDip(Rect px)
        {
            Matrix m = GetFromDeviceMatrix();
            System.Windows.Point tl = m.Transform(new System.Windows.Point(px.Left, px.Top));
            System.Windows.Point br = m.Transform(new System.Windows.Point(px.Right, px.Bottom));
            return new Rect(tl, br);
        }

        private void SyncTargetWindow()
        {
            if (_calibrating) return;

            WindowTrackSnapshot snap = _tracker.GetSnapshot();
            _hasAgyWindow = snap.FoundAntigravity;
            _isAgyActive = snap.IsAntigravityActive;

            if (_config.FollowAntigravity && snap.FoundAntigravity)
            {
                if (snap.IsAntigravityMinimized || (_config.HideWhenAntigravityInactive && !snap.IsAntigravityActive))
                {
                    if (Visibility != Visibility.Hidden) Visibility = Visibility.Hidden;
                    return;
                }
                if (Visibility != Visibility.Visible) Visibility = Visibility.Visible;

                Rect winDip = PxToDip(snap.AntigravityWindowPx);
                _lastAgyWinDip = winDip;

                Rect targetTrack;
                if (_config.HasCalibratedAnchor)
                {
                    double cx = winDip.Left + winDip.Width * _config.AnchorCenterXRatio;
                    double w = Math.Min(_config.AnchorWidth, Math.Max(160.0, winDip.Width - 24.0));
                    double h = _config.AnchorHeight;
                    double left = cx - w * 0.5;
                    double top = winDip.Bottom - _config.AnchorBottomMargin - h;
                    if (left < winDip.Left + 6) left = winDip.Left + 6;
                    if (left + w > winDip.Right - 6) left = Math.Max(winDip.Left + 6, winDip.Right - 6 - w);
                    if (top < winDip.Top + 40) top = winDip.Top + 40;
                    targetTrack = new Rect(left, top, w, h);
                    _activeCornerRadiusDip = _config.AnchorCornerRadius;
                }
                else if (_config.AutoDetectInputBox && snap.FoundInputBox)
                {
                    targetTrack = PxToDip(snap.InputBoxPx);
                    Matrix m = GetFromDeviceMatrix();
                    double rDip = snap.DetectedCornerRadiusPx * m.M11;
                    _activeCornerRadiusDip = Math.Max(12.0, Math.Min(28.0, rDip));
                }
                else
                {
                    double w = Math.Min(720.0, Math.Max(320.0, winDip.Width * 0.42));
                    double h = 96.0;
                    double cx = winDip.Left + winDip.Width * 0.54;
                    double left = cx - w * 0.5;
                    if (left + w > winDip.Right - 20) left = winDip.Right - 20 - w;
                    if (left < winDip.Left + 20) left = winDip.Left + 20;
                    double top = winDip.Bottom - h - 26.0;
                    targetTrack = new Rect(left, top, w, h);
                    _activeCornerRadiusDip = 20.0;
                }

                // Apply user live fine-tuning X/Y offsets from Control Panel!
                targetTrack = new Rect(
                    targetTrack.Left + _config.OffsetX,
                    targetTrack.Top + _config.OffsetY,
                    targetTrack.Width,
                    targetTrack.Height);

                if (!_hasLockedFirstTrack)
                {
                    _trackScreenDip = targetTrack;
                    _hasLockedFirstTrack = true;
                }
                else
                {
                    _trackScreenDip = new Rect(
                        Lerp(_trackScreenDip.Left, targetTrack.Left, 0.45),
                        Lerp(_trackScreenDip.Top, targetTrack.Top, 0.45),
                        Lerp(_trackScreenDip.Width, targetTrack.Width, 0.45),
                        Lerp(_trackScreenDip.Height, targetTrack.Height, 0.45));
                }
            }
            else
            {
                if (Visibility != Visibility.Visible) Visibility = Visibility.Visible;
                _trackScreenDip = new Rect(_config.FreeLeft, _config.FreeTop, _config.FreeWidth, _config.FreeHeight);
                _activeCornerRadiusDip = _config.FreeCornerRadius;
            }

            SyncOverlayBoundsToTrack(false);
        }

        private void SyncOverlayBoundsToTrack(bool force)
        {
            if (_calibrating) return;
            double baseMargin = ((PetKind)_config.PetKindIndex == PetKind.CR7FreeKick) ? 160.0 : _windowMargin;
            double m = baseMargin * _config.Scale;
            double wantL = _trackScreenDip.Left - m;
            double wantT = _trackScreenDip.Top - m;
            double wantW = _trackScreenDip.Width + 2.0 * m;
            double wantH = _trackScreenDip.Height + 2.0 * m;

            if (force || Math.Abs(Left - wantL) > 1.0 || Math.Abs(Top - wantT) > 1.0 ||
                Math.Abs(Width - wantW) > 1.0 || Math.Abs(Height - wantH) > 1.0)
            {
                Left = wantL;
                Top = wantT;
                Width = wantW;
                Height = wantH;
            }
        }

        private static double Lerp(double a, double b, double t)
        {
            if (Math.Abs(a - b) < 0.6) return b;
            return a + (b - a) * t;
        }

        private void OnCompositionRendering(object sender, EventArgs e)
        {
            DateTime now = DateTime.UtcNow;
            double dt = (now - _lastFrameTime).TotalSeconds;
            _lastFrameTime = now;
            if (dt <= 0.0) return;
            if (dt > 0.05) dt = 0.05;
            _totalTime += dt;

            if ((now - _lastWindowSync).TotalMilliseconds >= 100)
            {
                _lastWindowSync = now;
                SyncTargetWindow();
            }

            if (Visibility != Visibility.Visible) return;

            UpdatePhysics(dt);
            _renderHost.InvalidateVisual();
        }

        private void UpdatePhysics(double dt)
        {
            bool typingNow = _tracker.PollTypingPulse(_isAgyActive || !_hasAgyWindow);
            if (typingNow)
            {
                _parked = false;
                _typingEnergy = Math.Min(1.0, _typingEnergy + 0.28);
            }
            else
            {
                _typingEnergy = Math.Max(0.0, _typingEnergy - dt * 0.30);
            }

            double idleSec = _tracker.GetIdleSeconds();
            if (idleSec > 32.0 && _nitroTimer <= 0 && _typingEnergy < 0.05 && !_isDraggingBike)
            {
                _parked = true;
            }
            else if (idleSec < 2.0)
            {
                _parked = false;
            }

            if (_nitroTimer > 0) _nitroTimer = Math.Max(0.0, _nitroTimer - dt);

            // Wheelie spring physics
            _wheelieDeg += _wheelieVel * dt * 28.0;
            _wheelieVel -= _wheelieDeg * 0.42 * dt * 28.0;
            _wheelieVel *= Math.Pow(0.18, dt);
            if (_wheelieDeg < 0)
            {
                _wheelieDeg = 0;
                _wheelieVel *= -0.22;
            }

            _squishY = Math.Max(0.0, _squishY - dt * 3.8);

            // Smooth MotoGP aerodynamic rider tuck when typing fast or nitro boosting
            bool boosting = (_nitroTimer > 0 || _typingEnergy > 0.32) && !_parked;
            double targetTuck = _parked ? 0.0 : (boosting ? 1.0 : Math.Min(0.65, _typingEnergy * 1.4));
            _tuckAmount += (targetTuck - _tuckAmount) * Math.Min(1.0, dt * 6.5);

            Rect localTrack = new Rect(
                _trackScreenDip.Left - Left,
                _trackScreenDip.Top - Top,
                _trackScreenDip.Width,
                _trackScreenDip.Height);

            if ((PetKind)_config.PetKindIndex == PetKind.CR7FreeKick)
            {
                _soccer.Update(dt, localTrack, _config, typingNow);
                return;
            }

            double cornerR = _activeCornerRadiusDip;
            TrackMode mode = (TrackMode)_config.TrackModeIndex;

            double baseSpeed = 112.0 * _config.SpeedMultiplier;
            double targetSpeed;
            if (_config.IsPaused)
            {
                targetSpeed = 0.0;
                _speed = 0.0;
            }
            else if (mode == TrackMode.StationarySpeed)
            {
                // High-RPM stationary dyno/burnout speed! (wheel spin & wind lines rush past while bike stays put!)
                targetSpeed = 340.0 * _config.SpeedMultiplier + _typingEnergy * 240.0 + (_nitroTimer > 0 ? 200.0 : 0.0);
            }
            else if (mode == TrackMode.SprintOnType)
            {
                bool activeSprint = (_nitroTimer > 0 || _typingEnergy > 0.08);
                targetSpeed = activeSprint ? (155.0 * _config.SpeedMultiplier + _typingEnergy * 235.0 + (_nitroTimer > 0 ? 170.0 : 0.0)) : 0.0;
            }
            else
            {
                targetSpeed = _parked ? 0.0 : (baseSpeed + _typingEnergy * 215.0 + (_nitroTimer > 0 ? 170.0 : 0.0));
            }
            if (!_config.IsPaused)
            {
                _speed += (targetSpeed - _speed) * Math.Min(1.0, dt * 6.0);
            }

            _orbitScaleFactor = 1.0;
            _orbitBankDeg = 0.0;

            if (_isDraggingBike)
            {
                _wheelAngleRad += 26.0 * dt;
                _bikeLocalContactX = _dragLocalPos.X;
                _bikeLocalContactY = _dragLocalPos.Y + 14.0 * _config.Scale;
                _bikeLocalX = _dragLocalPos.X;
                _bikeLocalY = _dragLocalPos.Y;
            }
            else
            {
                TrackSample sample;
                if (mode == TrackMode.FullLoop)
                {
                    _arcS += _speed * dt * _dir;
                    sample = TrackGeometry.SampleLoop(localTrack, cornerR, _arcS);
                    _currentFlipX = false;
                }
                else if (mode == TrackMode.Orbit25D)
                {
                    // 2.5D upright perspective ellipse around/above the input box (NEVER upside-down!)
                    double rx = Math.Max(60.0, localTrack.Width * 0.50);
                    double ry = Math.Max(22.0, Math.Min(52.0, localTrack.Height * 0.42));
                    double cx = localTrack.Left + localTrack.Width * 0.5;
                    double cy = localTrack.Top + 14.0;
                    double angSpeed = (_speed / Math.Max(90.0, rx)) * _dir;
                    _orbitPhase += angSpeed * dt;
                    double px = cx + Math.Cos(_orbitPhase) * rx;
                    double py = cy + Math.Sin(_orbitPhase) * ry;
                    double vx = -Math.Sin(_orbitPhase) * rx * _dir;
                    double vy = Math.Cos(_orbitPhase) * ry * _dir;
                    double depth = (Math.Sin(_orbitPhase) + 1.0) * 0.5; // 0 = far back (higher), 1 = near front (lower)
                    _orbitScaleFactor = 0.80 + depth * 0.28;
                    _currentFlipX = (vx < 0.0);
                    // Gentle lean into the two hairpins
                    _orbitBankDeg = Math.Sin(2.0 * _orbitPhase) * 6.5 * _dir;
                    bool nearTurn = Math.Abs(Math.Cos(_orbitPhase)) > 0.88;
                    sample = new TrackSample
                    {
                        X = px, Y = py,
                        Tx = vx >= 0 ? 1.0 : -1.0, Ty = 0.0,
                        Nx = 0.0, Ny = -1.0,
                        AngleDeg = _orbitBankDeg,
                        IsCorner = nearTurn
                    };
                }
                else if (mode == TrackMode.StationarySpeed)
                {
                    // Stays anchored cleanly in place on the top edge (drag bike or X slider to place anywhere!)
                    double r = TrackGeometry.ClampRadius(localTrack, cornerR);
                    double sw = Math.Max(20.0, localTrack.Width - 2.0 * r);
                    if (_arcS < 0.0) _arcS = 0.0;
                    if (_arcS > sw) _arcS = sw;
                    _currentFlipX = (_dir < 0);
                    sample = new TrackSample
                    {
                        X = localTrack.Left + r + _arcS,
                        Y = localTrack.Top,
                        Tx = 1.0, Ty = 0.0, Nx = 0.0, Ny = -1.0,
                        AngleDeg = 0.0, IsCorner = false
                    };
                }
                else
                {
                    // TopPatrol & SprintOnType: ride cleanly back-and-forth ONLY along the top edge!
                    double r = TrackGeometry.ClampRadius(localTrack, cornerR);
                    double sw = Math.Max(20.0, localTrack.Width - 2.0 * r);
                    _arcS += _speed * dt * _dir;
                    if (_arcS >= sw)
                    {
                        _arcS = sw;
                        _dir = -1;
                        EmitCornerDriftSmoke(localTrack.Left + r + sw, localTrack.Top - 2.0, 1.0);
                        if (mode == TrackMode.SprintOnType) _wheelieVel = Math.Max(_wheelieVel, 3.8);
                    }
                    else if (_arcS <= 0.0)
                    {
                        _arcS = 0.0;
                        _dir = 1;
                        EmitCornerDriftSmoke(localTrack.Left + r, localTrack.Top - 2.0, -1.0);
                    }
                    _currentFlipX = (_dir < 0);
                    sample = new TrackSample
                    {
                        X = localTrack.Left + r + _arcS,
                        Y = localTrack.Top,
                        Tx = 1.0, Ty = 0.0, Nx = 0.0, Ny = -1.0,
                        AngleDeg = 0.0, IsCorner = false
                    };
                }

                _wheelAngleRad += (_speed * dt) / (15.0 * _config.Scale);
                _bikeLocalContactX = sample.X;
                _bikeLocalContactY = sample.Y;
                _bikeLocalX = sample.X + sample.Nx * 28.0 * _config.Scale * _orbitScaleFactor;
                _bikeLocalY = sample.Y + sample.Ny * 28.0 * _config.Scale * _orbitScaleFactor;

                // Subtle, clean exhaust wisps & corner sparks aligned to real exhaust tip!
                BikeSkin curSkin = BikeSkin.Presets[_config.SkinIndex % BikeSkin.Presets.Length];
                bool flipX = _currentFlipX;
                double fwdX = (mode == TrackMode.FullLoop) ? sample.Tx : (flipX ? -1.0 : 1.0);
                double fwdY = (mode == TrackMode.FullLoop) ? sample.Ty : 0.0;
                double exBack = (0.5 - curSkin.ExhaustTipX) * MotoRenderer.BaseSpriteWidth * _config.Scale * _orbitScaleFactor;
                double exUp = (1.0 - curSkin.ExhaustTipY) * (MotoRenderer.BaseSpriteWidth * 0.58) * _config.Scale * _orbitScaleFactor;
                double exX = sample.X - fwdX * exBack + sample.Nx * exUp;
                double exY = sample.Y - fwdY * exBack + sample.Ny * exUp;

                if (!_parked && _rng.NextDouble() < (boosting ? 0.35 : 0.10))
                {
                    SpawnParticle(new Particle
                    {
                        Kind = ParticleKind.Smoke,
                        X = exX, Y = exY,
                        Vx = -fwdX * (22.0 + _rng.NextDouble() * 24.0) + sample.Nx * (6.0 + _rng.NextDouble() * 10.0),
                        Vy = -fwdY * (22.0 + _rng.NextDouble() * 24.0) + sample.Ny * (6.0 + _rng.NextDouble() * 10.0),
                        Life = boosting ? 0.28 : 0.38,
                        MaxLife = boosting ? 0.28 : 0.38,
                        Size = (boosting ? 2.6 : 2.0) * _config.Scale,
                        Color = boosting
                            ? System.Windows.Media.Color.FromArgb(90, 125, 211, 252)
                            : System.Windows.Media.Color.FromArgb(65, 148, 163, 184)
                    });
                }

                // Stationary high-speed mode: ultra-clean delicate racing wind lines + subtle rear sparks!
                if (mode == TrackMode.StationarySpeed && !_config.IsPaused && _speed > 40.0)
                {
                    double sc = _config.Scale;
                    if (_rng.NextDouble() < (boosting ? 0.65 : 0.40))
                    {
                        double yOff = -8.0 - _rng.NextDouble() * 52.0;
                        double xAhead = (38.0 + _rng.NextDouble() * 34.0) * sc;
                        SpawnParticle(new Particle
                        {
                            Kind = ParticleKind.SpeedLine,
                            X = sample.X + fwdX * xAhead,
                            Y = sample.Y + yOff * sc,
                            Vx = -fwdX * (320.0 + _rng.NextDouble() * 190.0) * _config.SpeedMultiplier,
                            Vy = 0.0,
                            Life = 0.22, MaxLife = 0.22,
                            Size = (18.0 + _rng.NextDouble() * 24.0) * sc,
                            Color = boosting
                                ? System.Windows.Media.Color.FromArgb(115, 147, 197, 253)
                                : System.Windows.Media.Color.FromArgb(72, 226, 232, 240)
                        });
                    }
                    // Tiny crisp sparks kicking straight back from rear tire contact patch!
                    if (_rng.NextDouble() < (boosting ? 0.40 : 0.16))
                    {
                        double rearBack = (0.5 - curSkin.RearAxleX) * MotoRenderer.BaseSpriteWidth * sc;
                        SpawnParticle(new Particle
                        {
                            Kind = ParticleKind.Spark,
                            X = sample.X - fwdX * rearBack,
                            Y = sample.Y - 1.0 * sc,
                            Vx = -fwdX * (150.0 + _rng.NextDouble() * 110.0),
                            Vy = -(10.0 + _rng.NextDouble() * 28.0),
                            Life = 0.20, MaxLife = 0.20,
                            Size = 1.15 * sc,
                            Color = System.Windows.Media.Color.FromArgb(220, 251, 191, 36)
                        });
                    }
                }

                if (!_parked && sample.IsCorner && _speed > 110.0 && _rng.NextDouble() < 0.42)
                {
                    SpawnParticle(new Particle
                    {
                        Kind = ParticleKind.Spark,
                        X = sample.X - fwdX * 14.0 * _config.Scale,
                        Y = sample.Y - fwdY * 14.0 * _config.Scale,
                        Vx = -fwdX * 52.0 + sample.Nx * (14.0 + _rng.NextDouble() * 28.0),
                        Vy = -fwdY * 52.0 + sample.Ny * (14.0 + _rng.NextDouble() * 28.0),
                        Life = 0.26, MaxLife = 0.26,
                        Size = 1.9 * _config.Scale,
                        Color = System.Windows.Media.Color.FromArgb(240, 251, 191, 36)
                    });
                }
            }

            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                Particle p = _particles[i];
                p.Life -= dt;
                if (p.Life <= 0)
                {
                    _particles.RemoveAt(i);
                    continue;
                }
                p.X += p.Vx * dt;
                p.Y += p.Vy * dt;
                if (p.Kind != ParticleKind.SpeedLine)
                {
                    p.Vx *= 0.94;
                    p.Vy *= 0.94;
                }
                if (p.Kind == ParticleKind.Smoke) p.Size += dt * 5.0;
            }
        }

        private void RenderFrame(DrawingContext dc)
        {
            Rect localTrack = new Rect(
                _trackScreenDip.Left - Left,
                _trackScreenDip.Top - Top,
                _trackScreenDip.Width,
                _trackScreenDip.Height);

            if ((PetKind)_config.PetKindIndex == PetKind.CR7FreeKick)
            {
                _soccer.Render(dc, localTrack, _config);
                return;
            }

            double cornerR = _activeCornerRadiusDip;
            BikeSkin skin = BikeSkin.Presets[_config.SkinIndex % BikeSkin.Presets.Length];
            bool boosting = (_nitroTimer > 0 || _typingEnergy > 0.32) && !_parked;

            if (_config.ShowTrackGuide && !_calibrating)
            {
                MotoRenderer.DrawTrackGuide(dc, localTrack, cornerR, skin, boosting);
            }

            MotoRenderer.DrawParticles(dc, _particles);

            TrackMode mode = (TrackMode)_config.TrackModeIndex;
            TrackSample sample;
            if (mode == TrackMode.FullLoop)
            {
                sample = TrackGeometry.SampleLoop(localTrack, cornerR, _arcS);
            }
            else if (mode == TrackMode.Orbit25D)
            {
                sample = new TrackSample
                {
                    X = _bikeLocalContactX, Y = _bikeLocalContactY,
                    Tx = _currentFlipX ? -1.0 : 1.0, Ty = 0.0,
                    Nx = 0.0, Ny = -1.0,
                    AngleDeg = _orbitBankDeg, IsCorner = false
                };
            }
            else
            {
                double r = TrackGeometry.ClampRadius(localTrack, cornerR);
                sample = new TrackSample
                {
                    X = localTrack.Left + r + _arcS,
                    Y = localTrack.Top,
                    Tx = 1.0, Ty = 0.0, Nx = 0.0, Ny = -1.0,
                    AngleDeg = 0.0, IsCorner = false
                };
            }

            bool flipX = !_isDraggingBike && _currentFlipX;
            double angleDeg = _isDraggingBike ? Math.Max(-28.0, Math.Min(28.0, _dragVelX * 0.45)) : sample.AngleDeg;

            double bounce = (_parked || _isDraggingBike || _speed < 5.0) ? 0.0
                : Math.Sin(_totalTime * (boosting || mode == TrackMode.StationarySpeed ? 48.0 : 20.0)) * (boosting ? 0.75 : (mode == TrackMode.StationarySpeed ? 0.55 : 0.35));

            // Keep BOTH tires 100% flat, level, and balanced (0 deg) unless user triggers Wheelie!
            BikeRenderState rs = new BikeRenderState
            {
                X = _bikeLocalContactX,
                Y = _bikeLocalContactY,
                AngleDeg = angleDeg,
                Scale = _config.Scale * _orbitScaleFactor,
                WheelAngleRad = _wheelAngleRad,
                WheelieDeg = _isDraggingBike ? 0.0 : Math.Min(32.0, _wheelieDeg),
                BounceY = bounce,
                SquishY = _squishY,
                SpeedNorm = Math.Min(1.0, _speed / 160.0),
                FlipX = flipX,
                NitroActive = boosting && !_isDraggingBike && _speed > 20.0,
                AntiGravActive = (mode == TrackMode.FullLoop) && (sample.Ny > -0.75),
                IsDragged = _isDraggingBike,
                IsCornering = sample.IsCorner,
                TimeSec = _totalTime,
                Skin = skin
            };

            MotoRenderer.DrawMotorcycle(dc, rs);
        }

        private void SpawnParticle(Particle p)
        {
            if (_particles.Count > 65) _particles.RemoveAt(0);
            _particles.Add(p);
        }

        private void EmitCornerDriftSmoke(double x, double y, double dirSign)
        {
            for (int i = 0; i < 3; i++)
            {
                SpawnParticle(new Particle
                {
                    Kind = ParticleKind.Smoke,
                    X = x, Y = y,
                    Vx = dirSign * (16.0 + _rng.NextDouble() * 20.0),
                    Vy = -10.0 - _rng.NextDouble() * 14.0,
                    Life = 0.36, MaxLife = 0.36,
                    Size = 3.0 + _rng.NextDouble() * 2.2,
                    Color = System.Windows.Media.Color.FromArgb(100, 226, 232, 240)
                });
            }
        }

        public void TriggerWheelie()
        {
            _parked = false;
            _wheelieVel = 5.4;
            for (int i = 0; i < 6; i++)
            {
                double a = _rng.NextDouble() * Math.PI * 2.0;
                double sp = 28.0 + _rng.NextDouble() * 55.0;
                SpawnParticle(new Particle
                {
                    Kind = ParticleKind.Spark,
                    X = _bikeLocalContactX, Y = _bikeLocalContactY,
                    Vx = Math.Cos(a) * sp, Vy = Math.Sin(a) * sp,
                    Life = 0.40, MaxLife = 0.40,
                    Size = 2.1 * _config.Scale,
                    Color = System.Windows.Media.Color.FromArgb(245, 253, 224, 71)
                });
            }
        }

        public void TriggerNitro(double seconds)
        {
            _parked = false;
            _nitroTimer = Math.Max(_nitroTimer, seconds);
            _typingEnergy = Math.Min(1.0, _typingEnergy + 0.55);
        }

        // === Mouse interaction on the motorcycle ===
        private void OnWindowMouseLeftDown(object sender, MouseButtonEventArgs e)
        {
            if (_calibrating) return;
            if ((PetKind)_config.PetKindIndex == PetKind.CR7FreeKick)
            {
                TriggerSoccerKick();
                if (_controlPanel != null) _controlPanel.SyncFromConfig();
                e.Handled = true;
                return;
            }
            _mouseDownOnBike = true;
            _isDraggingBike = false;
            _mouseDownLocal = e.GetPosition(this);
            _dragLocalPos = _mouseDownLocal;
            _dragVelX = 0;
            CaptureMouse();
            e.Handled = true;
        }

        private void OnWindowMouseMove(object sender, MouseEventArgs e)
        {
            if (_calibrating || !_mouseDownOnBike) return;
            System.Windows.Point p = e.GetPosition(this);
            double dist = (p - _mouseDownLocal).Length;
            if (!_isDraggingBike && dist > 6.0)
            {
                _isDraggingBike = true;
            }
            if (_isDraggingBike)
            {
                _dragVelX = (p.X - _dragLocalPos.X) * 1.4;
                _dragLocalPos = p;
            }
        }

        private void OnWindowMouseLeftUp(object sender, MouseButtonEventArgs e)
        {
            if (_calibrating || !_mouseDownOnBike) return;
            ReleaseMouseCapture();
            _mouseDownOnBike = false;

            if (_isDraggingBike)
            {
                _isDraggingBike = false;
                _squishY = 1.0;
                Rect localTrack = new Rect(
                    _trackScreenDip.Left - Left,
                    _trackScreenDip.Top - Top,
                    _trackScreenDip.Width,
                    _trackScreenDip.Height);
                double r = _activeCornerRadiusDip;
                if ((TrackMode)_config.TrackModeIndex == TrackMode.FullLoop)
                {
                    _arcS = TrackGeometry.FindNearestArcLength(localTrack, r, _dragLocalPos);
                }
                else
                {
                    double clampedR = TrackGeometry.ClampRadius(localTrack, r);
                    double sw = Math.Max(20.0, localTrack.Width - 2.0 * clampedR);
                    _arcS = Math.Max(0.0, Math.Min(sw, _dragLocalPos.X - (localTrack.Left + clampedR)));
                }
            }
            else
            {
                DateTime now = DateTime.UtcNow;
                if ((now - _lastClickTime).TotalMilliseconds < 360)
                {
                    TriggerNitro(2.8);
                    _lastClickTime = DateTime.MinValue;
                }
                else
                {
                    _lastClickTime = now;
                    TriggerWheelie();
                }
            }
        }

        private void OnWindowMouseRightUp(object sender, MouseButtonEventArgs e)
        {
            if (_calibrating) return;
            ShowContextMenu();
            e.Handled = true;
        }

        private void ShowContextMenu()
        {
            ContextMenu menu = new ContextMenu();

            MenuItem miPanel = new MenuItem { Header = "⚙️ 打开控制面板 (Ctrl+Alt+M)" };
            miPanel.Click += delegate { ToggleControlPanel(); };
            menu.Items.Add(miPanel);

            MenuItem miPause = new MenuItem { Header = _config.IsPaused ? "▶ 继续骑行" : "⏸ 暂停骑行" };
            miPause.Click += delegate
            {
                TogglePause();
                if (_controlPanel != null) _controlPanel.SyncFromConfig();
            };
            menu.Items.Add(miPause);

            menu.Items.Add(new Separator());

            MenuItem miCalib = new MenuItem { Header = "🎯 手动校准输入框轨道..." };
            miCalib.Click += delegate { StartCalibration(); };
            menu.Items.Add(miCalib);

            MenuItem miRedetect = new MenuItem { Header = "🔄 重新自动识别输入框" };
            miRedetect.Click += delegate
            {
                _config.HasCalibratedAnchor = false;
                _config.AutoDetectInputBox = true;
                _tracker.SetEnableAutoDetect(true);
                _tracker.ResetCache();
                _hasLockedFirstTrack = false;
                _config.Save();
            };
            menu.Items.Add(miRedetect);

            menu.Items.Add(new Separator());

            MenuItem miWheelie = new MenuItem { Header = "⚡ 翘头特技" };
            miWheelie.Click += delegate { TriggerWheelie(); };
            menu.Items.Add(miWheelie);

            MenuItem miNitro = new MenuItem { Header = "🔥 氮气加速冲刺" };
            miNitro.Click += delegate { TriggerNitro(3.0); };
            menu.Items.Add(miNitro);

            menu.Items.Add(new Separator());

            MenuItem miSkins = new MenuItem { Header = "🎨 更换雅马哈涂装" };
            for (int i = 0; i < BikeSkin.Presets.Length; i++)
            {
                int idx = i;
                MenuItem sm = new MenuItem
                {
                    Header = BikeSkin.Presets[i].Name,
                    IsCheckable = true,
                    IsChecked = (_config.SkinIndex == idx)
                };
                sm.Click += delegate { SetSkin(idx); };
                miSkins.Items.Add(sm);
            }
            menu.Items.Add(miSkins);

            MenuItem miMode = new MenuItem { Header = "🛣️ 骑行轨迹模式" };
            MenuItem mTop = new MenuItem
            {
                Header = "顶部直道来回巡航（不倒挂 · 推荐）",
                IsCheckable = true,
                IsChecked = (_config.TrackModeIndex == (int)TrackMode.TopPatrol)
            };
            mTop.Click += delegate { SetTrackMode(TrackMode.TopPatrol); };
            MenuItem mOrbit = new MenuItem
            {
                Header = "2.5D 立体椭圆环绕（始终正向不倒挂）",
                IsCheckable = true,
                IsChecked = (_config.TrackModeIndex == (int)TrackMode.Orbit25D)
            };
            mOrbit.Click += delegate { SetTrackMode(TrackMode.Orbit25D); };
            MenuItem mSprint = new MenuItem
            {
                Header = "顶部待机 · 打字时喷火冲刺",
                IsCheckable = true,
                IsChecked = (_config.TrackModeIndex == (int)TrackMode.SprintOnType)
            };
            mSprint.Click += delegate { SetTrackMode(TrackMode.SprintOnType); };
            MenuItem mLoop = new MenuItem
            {
                Header = "360° 反重力全边框环绕",
                IsCheckable = true,
                IsChecked = (_config.TrackModeIndex == (int)TrackMode.FullLoop)
            };
            mLoop.Click += delegate { SetTrackMode(TrackMode.FullLoop); };
            MenuItem mStat = new MenuItem
            {
                Header = "💨 原地高速狂飙（固定位置 · 疾速风线）",
                IsCheckable = true,
                IsChecked = (_config.TrackModeIndex == (int)TrackMode.StationarySpeed)
            };
            mStat.Click += delegate { SetTrackMode(TrackMode.StationarySpeed); };
            miMode.Items.Add(mTop);
            miMode.Items.Add(mOrbit);
            miMode.Items.Add(mSprint);
            miMode.Items.Add(mLoop);
            miMode.Items.Add(mStat);
            menu.Items.Add(miMode);

            MenuItem miSize = new MenuItem { Header = "🔍 摩托车大小" };
            double[] scales = new double[] { 0.85, 1.05, 1.25, 1.5 };
            string[] scaleLabels = new string[] { "迷你 (0.85x)", "标准 (1.05x)", "偏大 (1.25x)", "超大 (1.5x)" };
            for (int i = 0; i < scales.Length; i++)
            {
                double sc = scales[i];
                MenuItem sm = new MenuItem
                {
                    Header = scaleLabels[i],
                    IsCheckable = true,
                    IsChecked = (Math.Abs(_config.Scale - sc) < 0.05)
                };
                sm.Click += delegate { _config.Scale = sc; _config.Save(); SyncOverlayBoundsToTrack(true); };
                miSize.Items.Add(sm);
            }
            menu.Items.Add(miSize);

            MenuItem miGuide = new MenuItem
            {
                Header = "✨ 显示轨道参考线",
                IsCheckable = true,
                IsChecked = _config.ShowTrackGuide
            };
            miGuide.Click += delegate { _config.ShowTrackGuide = !_config.ShowTrackGuide; _config.Save(); };
            menu.Items.Add(miGuide);

            MenuItem miHideBg = new MenuItem
            {
                Header = "🪟 仅在 Antigravity 激活时显示",
                IsCheckable = true,
                IsChecked = _config.HideWhenAntigravityInactive
            };
            miHideBg.Click += delegate { _config.HideWhenAntigravityInactive = !_config.HideWhenAntigravityInactive; _config.Save(); };
            menu.Items.Add(miHideBg);

            menu.Items.Add(new Separator());

            MenuItem miQuit = new MenuItem { Header = "❌ 退出摩托车宠物" };
            miQuit.Click += delegate { Close(); };
            menu.Items.Add(miQuit);

            menu.PlacementTarget = this;
            NativeMethods.SetForegroundWindow(new WindowInteropHelper(this).Handle);
            menu.IsOpen = true;
        }

        private void SetSkin(int idx)
        {
            _config.SkinIndex = idx;
            _config.Save();
            TriggerWheelie();
        }

        private void SetTrackMode(TrackMode mode)
        {
            _config.TrackModeIndex = (int)mode;
            _config.Save();
            _dir = 1;
            if (mode == TrackMode.TopPatrol || mode == TrackMode.SprintOnType)
            {
                _arcS = 20.0;
            }
            else if (mode == TrackMode.StationarySpeed)
            {
                double r = TrackGeometry.ClampRadius(_trackScreenDip, _activeCornerRadiusDip);
                double sw = Math.Max(40.0, _trackScreenDip.Width - 2.0 * r);
                if (_arcS < 20.0 || _arcS > sw - 20.0) _arcS = sw * 0.45;
            }
            else if (mode == TrackMode.Orbit25D)
            {
                _orbitPhase = 0.0;
            }
        }

        // === Interactive Calibration Mode ===
        public void StartCalibration()
        {
            if (_calibrating) return;
            _calibrating = true;
            ApplyClickThroughStyle();

            Rect cover = _hasAgyWindow && !_lastAgyWinDip.IsEmpty
                ? _lastAgyWinDip
                : new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                           SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);

            Left = cover.Left;
            Top = cover.Top;
            Width = cover.Width;
            Height = cover.Height;

            _calibRectDip = new Rect(
                Math.Max(12, Math.Min(Width - 160, _trackScreenDip.Left - Left)),
                Math.Max(12, Math.Min(Height - 70, _trackScreenDip.Top - Top)),
                Math.Max(160, Math.Min(Width - 24, _trackScreenDip.Width)),
                Math.Max(56, Math.Min(Height - 24, _trackScreenDip.Height)));

            _calibCornerRadius = _activeCornerRadiusDip;
            _calibLayer.Visibility = Visibility.Visible;
            UpdateCalibVisuals();
        }

        private void AdjustCalibRadius(double delta)
        {
            _calibCornerRadius = Math.Max(4.0, Math.Min(48.0, _calibCornerRadius + delta));
            UpdateCalibVisuals();
        }

        private void UpdateCalibVisuals()
        {
            Canvas.SetLeft(_calibBox, _calibRectDip.Left);
            Canvas.SetTop(_calibBox, _calibRectDip.Top);
            _calibBox.Width = _calibRectDip.Width;
            _calibBox.Height = _calibRectDip.Height;
            _calibBox.CornerRadius = new CornerRadius(_calibCornerRadius);

            double tbTop = _calibRectDip.Top - 52.0;
            if (tbTop < 12.0) tbTop = _calibRectDip.Bottom + 12.0;
            double tbLeft = Math.Max(12.0, Math.Min(Width - 420.0, _calibRectDip.Left));
            Canvas.SetLeft(_calibToolbar, tbLeft);
            Canvas.SetTop(_calibToolbar, tbTop);

            _calibInfoText.Text = string.Format("轨道: {0:0}×{1:0}  圆角:{2:0}",
                _calibRectDip.Width, _calibRectDip.Height, _calibCornerRadius);

            _trackScreenDip = new Rect(
                Left + _calibRectDip.Left,
                Top + _calibRectDip.Top,
                _calibRectDip.Width,
                _calibRectDip.Height);
            _activeCornerRadiusDip = _calibCornerRadius;
        }

        private string DetectCalibEdge(System.Windows.Point ptInBox)
        {
            double edge = 14.0;
            bool l = ptInBox.X < edge;
            bool r = ptInBox.X > _calibRectDip.Width - edge;
            bool t = ptInBox.Y < edge;
            bool b = ptInBox.Y > _calibRectDip.Height - edge;
            if (t && l) return "nw";
            if (t && r) return "ne";
            if (b && l) return "sw";
            if (b && r) return "se";
            if (t) return "n";
            if (b) return "s";
            if (l) return "w";
            if (r) return "e";
            return "move";
        }

        private void OnCalibBoxMouseDown(object sender, MouseButtonEventArgs e)
        {
            _calibDragMode = DetectCalibEdge(e.GetPosition(_calibBox));
            _calibDragStart = e.GetPosition(_calibLayer);
            _calibStartRect = _calibRectDip;
            _calibBox.CaptureMouse();
            e.Handled = true;
        }

        private void OnCalibBoxMouseMove(object sender, MouseEventArgs e)
        {
            if (string.IsNullOrEmpty(_calibDragMode))
            {
                string edge = DetectCalibEdge(e.GetPosition(_calibBox));
                if (edge == "nw" || edge == "se") _calibBox.Cursor = Cursors.SizeNWSE;
                else if (edge == "ne" || edge == "sw") _calibBox.Cursor = Cursors.SizeNESW;
                else if (edge == "n" || edge == "s") _calibBox.Cursor = Cursors.SizeNS;
                else if (edge == "w" || edge == "e") _calibBox.Cursor = Cursors.SizeWE;
                else _calibBox.Cursor = Cursors.SizeAll;
                return;
            }

            System.Windows.Point cur = e.GetPosition(_calibLayer);
            double dx = cur.X - _calibDragStart.X;
            double dy = cur.Y - _calibDragStart.Y;

            double l = _calibStartRect.Left;
            double t = _calibStartRect.Top;
            double r = _calibStartRect.Right;
            double b = _calibStartRect.Bottom;

            if (_calibDragMode == "move")
            {
                l += dx; r += dx; t += dy; b += dy;
            }
            else
            {
                if (_calibDragMode.Contains("w")) l = Math.Min(r - 120, l + dx);
                if (_calibDragMode.Contains("e")) r = Math.Max(l + 120, r + dx);
                if (_calibDragMode.Contains("n")) t = Math.Min(b - 44, t + dy);
                if (_calibDragMode.Contains("s")) b = Math.Max(t + 44, b + dy);
            }

            _calibRectDip = new Rect(l, t, r - l, b - t);
            UpdateCalibVisuals();
        }

        private void OnCalibBoxMouseUp(object sender, MouseButtonEventArgs e)
        {
            _calibDragMode = null;
            _calibBox.ReleaseMouseCapture();
        }

        private void FinishCalibration()
        {
            Rect screenTrack = new Rect(
                Left + _calibRectDip.Left,
                Top + _calibRectDip.Top,
                _calibRectDip.Width,
                _calibRectDip.Height);

            _trackScreenDip = screenTrack;
            _activeCornerRadiusDip = _calibCornerRadius;
            _config.FreeLeft = screenTrack.Left;
            _config.FreeTop = screenTrack.Top;
            _config.FreeWidth = screenTrack.Width;
            _config.FreeHeight = screenTrack.Height;
            _config.FreeCornerRadius = _calibCornerRadius;

            if (_hasAgyWindow && !_lastAgyWinDip.IsEmpty && _lastAgyWinDip.Width > 100)
            {
                _config.HasCalibratedAnchor = true;
                double cx = screenTrack.Left + screenTrack.Width * 0.5;
                _config.AnchorCenterXRatio = (cx - _lastAgyWinDip.Left) / _lastAgyWinDip.Width;
                _config.AnchorBottomMargin = _lastAgyWinDip.Bottom - screenTrack.Bottom;
                _config.AnchorWidth = screenTrack.Width;
                _config.AnchorHeight = screenTrack.Height;
                _config.AnchorCornerRadius = _calibCornerRadius;
            }

            _config.Save();
            _calibLayer.Visibility = Visibility.Collapsed;
            _calibrating = false;
            ApplyClickThroughStyle();
            SyncOverlayBoundsToTrack(true);
            TriggerWheelie();
        }

        private void CancelCalibration()
        {
            _calibLayer.Visibility = Visibility.Collapsed;
            _calibrating = false;
            ApplyClickThroughStyle();
            SyncOverlayBoundsToTrack(true);
        }

        // === System Tray Icon ===
        private void SetupTrayIcon()
        {
            _trayHIcon = CreateYamahaTrayIcon();
            _trayIcon = new WinForms.NotifyIcon();
            _trayIcon.Icon = _trayHIcon;
            _trayIcon.Text = "Antigravity 雅马哈摩托车宠物";
            _trayIcon.Visible = true;

            WinForms.ContextMenuStrip cms = new WinForms.ContextMenuStrip();
            cms.Items.Add("⚙️ 打开/隐藏控制面板 (Ctrl+Alt+M)", null, delegate { Dispatcher.BeginInvoke(new Action(ToggleControlPanel)); });
            cms.Items.Add("⏯ 暂停 / 继续骑行", null, delegate
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    TogglePause();
                    if (_controlPanel != null) _controlPanel.SyncFromConfig();
                }));
            });
            cms.Items.Add("🎯 手动校准输入框轨道...", null, delegate { Dispatcher.BeginInvoke(new Action(StartCalibration)); });
            cms.Items.Add("重新自动识别输入框", null, delegate
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _config.HasCalibratedAnchor = false;
                    _config.AutoDetectInputBox = true;
                    _tracker.SetEnableAutoDetect(true);
                    _tracker.ResetCache();
                    _hasLockedFirstTrack = false;
                    _config.Save();
                }));
            });
            cms.Items.Add("翘头特技", null, delegate { Dispatcher.BeginInvoke(new Action(TriggerWheelie)); });
            cms.Items.Add("氮气加速", null, delegate { Dispatcher.BeginInvoke(new Action(delegate { TriggerNitro(3.0); })); });
            cms.Items.Add(new WinForms.ToolStripSeparator());

            WinForms.ToolStripMenuItem skinMenu = new WinForms.ToolStripMenuItem("更换雅马哈涂装");
            for (int i = 0; i < BikeSkin.Presets.Length; i++)
            {
                int idx = i;
                skinMenu.DropDownItems.Add(BikeSkin.Presets[i].Name, null, delegate
                {
                    Dispatcher.BeginInvoke(new Action(delegate { SetSkin(idx); }));
                });
            }
            cms.Items.Add(skinMenu);

            WinForms.ToolStripMenuItem modeMenu = new WinForms.ToolStripMenuItem("骑行轨迹模式");
            modeMenu.DropDownItems.Add("顶部直道来回巡航（不倒挂 · 推荐）", null, delegate
            {
                Dispatcher.BeginInvoke(new Action(delegate { SetTrackMode(TrackMode.TopPatrol); }));
            });
            modeMenu.DropDownItems.Add("2.5D 立体椭圆环绕（始终正向）", null, delegate
            {
                Dispatcher.BeginInvoke(new Action(delegate { SetTrackMode(TrackMode.Orbit25D); }));
            });
            modeMenu.DropDownItems.Add("顶部待机 · 打字时喷火冲刺", null, delegate
            {
                Dispatcher.BeginInvoke(new Action(delegate { SetTrackMode(TrackMode.SprintOnType); }));
            });
            modeMenu.DropDownItems.Add("360° 反重力全边框环绕", null, delegate
            {
                Dispatcher.BeginInvoke(new Action(delegate { SetTrackMode(TrackMode.FullLoop); }));
            });
            modeMenu.DropDownItems.Add("💨 原地高速狂飙（固定位置）", null, delegate
            {
                Dispatcher.BeginInvoke(new Action(delegate { SetTrackMode(TrackMode.StationarySpeed); }));
            });
            cms.Items.Add(modeMenu);

            WinForms.ToolStripMenuItem speedMenu = new WinForms.ToolStripMenuItem("骑行速度");
            speedMenu.DropDownItems.Add("悠闲巡航 (0.7x)", null, delegate
            {
                Dispatcher.BeginInvoke(new Action(delegate { _config.SpeedMultiplier = 0.7; _config.Save(); }));
            });
            speedMenu.DropDownItems.Add("标准速度 (1.0x)", null, delegate
            {
                Dispatcher.BeginInvoke(new Action(delegate { _config.SpeedMultiplier = 1.0; _config.Save(); }));
            });
            speedMenu.DropDownItems.Add("赛道狂飙 (1.45x)", null, delegate
            {
                Dispatcher.BeginInvoke(new Action(delegate { _config.SpeedMultiplier = 1.45; _config.Save(); }));
            });
            cms.Items.Add(speedMenu);

            cms.Items.Add("切换显示轨道参考线", null, delegate
            {
                Dispatcher.BeginInvoke(new Action(delegate { _config.ShowTrackGuide = !_config.ShowTrackGuide; _config.Save(); }));
            });

            cms.Items.Add(new WinForms.ToolStripSeparator());
            cms.Items.Add("退出摩托车宠物", null, delegate { Dispatcher.BeginInvoke(new Action(Close)); });

            _trayIcon.ContextMenuStrip = cms;
            _trayIcon.MouseClick += delegate(object s, WinForms.MouseEventArgs e)
            {
                if (e.Button == WinForms.MouseButtons.Left)
                {
                    Dispatcher.BeginInvoke(new Action(ToggleControlPanel));
                }
            };
        }

        private static Icon CreateYamahaTrayIcon()
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(System.Drawing.Color.Transparent);
                // Tires
                g.FillEllipse(System.Drawing.Brushes.Black, 2, 18, 10, 10);
                g.FillEllipse(System.Drawing.Brushes.DodgerBlue, 5, 21, 4, 4);
                g.FillEllipse(System.Drawing.Brushes.Black, 20, 18, 10, 10);
                g.FillEllipse(System.Drawing.Brushes.DodgerBlue, 23, 21, 4, 4);
                // Yamaha Racing Blue body
                using (System.Drawing.SolidBrush yamahaBlue = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(29, 78, 216)))
                {
                    g.FillPolygon(yamahaBlue, new System.Drawing.Point[]
                    {
                        new System.Drawing.Point(4, 15),
                        new System.Drawing.Point(16, 12),
                        new System.Drawing.Point(29, 17),
                        new System.Drawing.Point(22, 22),
                        new System.Drawing.Point(8, 21)
                    });
                    // Rider helmet
                    g.FillEllipse(yamahaBlue, 14, 4, 9, 8);
                }
                g.FillEllipse(System.Drawing.Brushes.DeepSkyBlue, 19, 6, 4, 3);
                IntPtr hIcon = bmp.GetHicon();
                return System.Drawing.Icon.FromHandle(hIcon);
            }
        }
    }
}
