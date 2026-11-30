using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AntigravityMotoPet
{
    public class ControlPanelWindow : Window
    {
        private readonly OverlayWindow _ownerOverlay;
        private readonly PetConfig _config;
        private bool _updatingUi;
        private bool _allowRealClose;

        private Button _btnPetSoccer;
        private Button _btnPetMoto;

        // Shared
        private Button _btnPause;
        private Slider _slSpeed;
        private Slider _slScale;
        private Slider _slOffsetY;
        private Slider _slOffsetX;
        private TextBlock _lblSpeed;
        private TextBlock _lblScale;
        private TextBlock _lblOffsetY;
        private TextBlock _lblOffsetX;
        private CheckBox _chkGuide;
        private CheckBox _chkClickThrough;
        private CheckBox _chkHideInactive;

        // Moto section
        private StackPanel _motoSection;
        private Button[] _skinButtons;
        private Button[] _modeButtons;

        // Soccer (CR7 2018 Free Kick) section
        private StackPanel _soccerSection;
        private CheckBox _chkSoccerLoop;
        private CheckBox _chkSoccerWall;
        private CheckBox _chkSoccerTraj;

        private static readonly Brush BgWindow = FreezeBrush(Color.FromRgb(18, 21, 28));
        private static readonly Brush BgCard = FreezeBrush(Color.FromRgb(27, 31, 41));
        private static readonly Brush BgBtn = FreezeBrush(Color.FromRgb(39, 46, 61));
        private static readonly Brush BgPrimary = FreezeBrush(Color.FromRgb(37, 99, 235));
        private static readonly Brush BgSoccerAccent = FreezeBrush(Color.FromRgb(185, 28, 28));
        private static readonly Brush BgPauseActive = FreezeBrush(Color.FromRgb(217, 119, 6));
        private static readonly Brush BgDanger = FreezeBrush(Color.FromRgb(153, 27, 27));
        private static readonly Brush BorderColor = FreezeBrush(Color.FromRgb(51, 61, 82));
        private static readonly Brush TextMain = FreezeBrush(Color.FromRgb(241, 245, 249));
        private static readonly Brush TextMuted = FreezeBrush(Color.FromRgb(148, 163, 184));

        private static SolidColorBrush FreezeBrush(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public ControlPanelWindow(OverlayWindow overlay, PetConfig config)
        {
            _ownerOverlay = overlay;
            _config = config;

            Title = "Antigravity 窗口宠物控制台";
            Width = 368;
            SizeToContent = SizeToContent.Height;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = true;

            Rect wa = SystemParameters.WorkArea;
            Left = Math.Max(20, wa.Right - Width - 28);
            Top = Math.Max(20, wa.Top + 56);

            BuildUi();
            SyncFromConfig();
        }

        public void ForceClose()
        {
            _allowRealClose = true;
            Close();
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (!_allowRealClose)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            base.OnClosing(e);
        }

        private void BuildUi()
        {
            Border outer = new Border
            {
                Background = BgWindow,
                BorderBrush = BorderColor,
                BorderThickness = new Thickness(1.2),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(14)
            };

            StackPanel root = new StackPanel();

            // === Custom Draggable Title Bar ===
            DockPanel header = new DockPanel { Margin = new Thickness(0, 0, 0, 10), Cursor = Cursors.SizeAll };
            header.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed) DragMove();
            };

            Button btnHide = MakeSmallBtn("—", BgBtn);
            btnHide.ToolTip = "隐藏到托盘（随时按 Ctrl+Alt+M 或点托盘图标唤出）";
            btnHide.Width = 28;
            btnHide.Click += delegate { Hide(); };
            DockPanel.SetDock(btnHide, Dock.Right);
            header.Children.Add(btnHide);

            StackPanel titleStack = new StackPanel();
            titleStack.Children.Add(new TextBlock
            {
                Text = "✨ Antigravity 桌面宠物控制台",
                Foreground = TextMain,
                FontSize = 14,
                FontWeight = FontWeights.Bold
            });
            titleStack.Children.Add(new TextBlock
            {
                Text = "快捷键 Ctrl+Alt+M 随时显示/隐藏此面板",
                Foreground = TextMuted,
                FontSize = 11,
                Margin = new Thickness(0, 2, 0, 0)
            });
            header.Children.Add(titleStack);
            root.Children.Add(header);

            // === Top Pet Switcher: CR7 2018 Free Kick vs MotoGP Superbike ===
            root.Children.Add(MakeSectionLabel("宠物选择"));
            Grid petGrid = new Grid { Margin = new Thickness(0, 4, 0, 10) };
            petGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            petGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _btnPetSoccer = MakeActionBtn("⚽ C罗 2018 任意球", BgSoccerAccent);
            _btnPetSoccer.Margin = new Thickness(0, 0, 6, 0);
            _btnPetSoccer.FontWeight = FontWeights.SemiBold;
            _btnPetSoccer.Click += delegate
            {
                _ownerOverlay.ApplyPetKind(PetKind.CR7FreeKick);
                SyncFromConfig();
            };
            Grid.SetColumn(_btnPetSoccer, 0);
            petGrid.Children.Add(_btnPetSoccer);

            _btnPetMoto = MakeActionBtn("🏍️ 赛道重机摩托", BgBtn);
            _btnPetMoto.FontWeight = FontWeights.SemiBold;
            _btnPetMoto.Click += delegate
            {
                _ownerOverlay.ApplyPetKind(PetKind.Motorcycle);
                SyncFromConfig();
            };
            Grid.SetColumn(_btnPetMoto, 1);
            petGrid.Children.Add(_btnPetMoto);
            root.Children.Add(petGrid);

            // === Shared Pause Button + Quick Action ===
            _btnPause = MakeActionBtn("⏸ 暂停", BgPrimary);
            _btnPause.Margin = new Thickness(0, 0, 0, 8);
            _btnPause.Click += delegate
            {
                _ownerOverlay.TogglePause();
                SyncFromConfig();
            };
            root.Children.Add(_btnPause);

            // === SECTION A: CR7 2018 Portugal vs Spain Free Kick Controls ===
            _soccerSection = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };

            Button btnKickNow = MakeActionBtn("⚽ 立刻主罚任意球 + SIUUU 庆祝！", BgSoccerAccent);
            btnKickNow.FontWeight = FontWeights.Bold;
            btnKickNow.Margin = new Thickness(0, 0, 0, 8);
            btnKickNow.Click += delegate
            {
                _ownerOverlay.TriggerSoccerKick();
                SyncFromConfig();
            };
            _soccerSection.Children.Add(btnKickNow);

            Border soccerCard = new Border
            {
                Background = BgCard,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 8, 10, 8)
            };
            StackPanel scOpts = new StackPanel();

            _chkSoccerLoop = new CheckBox
            {
                Content = "自动循环重播（取消勾选则仅在打字/点击时开踢）",
                Foreground = TextMain, FontSize = 11.5, Margin = new Thickness(0, 0, 0, 5)
            };
            _chkSoccerLoop.Click += delegate { _config.SoccerAutoLoop = (_chkSoccerLoop.IsChecked == true); _config.Save(); };
            scOpts.Children.Add(_chkSoccerLoop);

            _chkSoccerWall = new CheckBox
            {
                Content = "显示西班牙 4 人起跳人墙",
                Foreground = TextMain, FontSize = 11.5, Margin = new Thickness(0, 0, 0, 5)
            };
            _chkSoccerWall.Click += delegate { _config.SoccerShowWall = (_chkSoccerWall.IsChecked == true); _config.Save(); };
            scOpts.Children.Add(_chkSoccerWall);

            _chkSoccerTraj = new CheckBox
            {
                Content = "显示 2018 经典香蕉球下坠弧线轨迹",
                Foreground = TextMain, FontSize = 11.5
            };
            _chkSoccerTraj.Click += delegate { _config.SoccerShowTrajectory = (_chkSoccerTraj.IsChecked == true); _config.Save(); };
            scOpts.Children.Add(_chkSoccerTraj);

            soccerCard.Child = scOpts;
            _soccerSection.Children.Add(soccerCard);
            root.Children.Add(_soccerSection);

            // === SECTION B: Motorcycle Controls ===
            _motoSection = new StackPanel();

            Grid motoQuick = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            motoQuick.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            motoQuick.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            motoQuick.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Button btnWheelie = MakeActionBtn("⚡ 翘头", BgBtn);
            btnWheelie.Margin = new Thickness(0, 0, 5, 0);
            btnWheelie.Click += delegate { _ownerOverlay.TriggerWheelie(); };
            Grid.SetColumn(btnWheelie, 0);
            motoQuick.Children.Add(btnWheelie);

            Button btnNitro = MakeActionBtn("🔥 喷火", BgBtn);
            btnNitro.Margin = new Thickness(0, 0, 5, 0);
            btnNitro.Click += delegate { _ownerOverlay.TriggerNitro(3.0); };
            Grid.SetColumn(btnNitro, 1);
            motoQuick.Children.Add(btnNitro);

            Button btnRev = MakeActionBtn("⇄ 掉头", BgBtn);
            btnRev.Click += delegate { _ownerOverlay.ReverseDirection(); };
            Grid.SetColumn(btnRev, 2);
            motoQuick.Children.Add(btnRev);
            _motoSection.Children.Add(motoQuick);

            _motoSection.Children.Add(MakeSectionLabel("车型切换"));
            Grid skinGrid = new Grid { Margin = new Thickness(0, 4, 0, 8) };
            _skinButtons = new Button[BikeSkin.Presets.Length];
            for (int i = 0; i < BikeSkin.Presets.Length; i++)
            {
                skinGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                int idx = i;
                Button sb = MakeActionBtn(BikeSkin.Presets[i].Name.Split('(')[0].Trim(), BgBtn);
                if (i < BikeSkin.Presets.Length - 1) sb.Margin = new Thickness(0, 0, 6, 0);
                sb.Click += delegate { _ownerOverlay.ApplySkin(idx); SyncFromConfig(); };
                Grid.SetColumn(sb, i);
                skinGrid.Children.Add(sb);
                _skinButtons[i] = sb;
            }
            _motoSection.Children.Add(skinGrid);

            _motoSection.Children.Add(MakeSectionLabel("运行轨迹模式"));
            string[] modeNames = new string[]
            {
                "↔ 顶部来回巡航",
                "🌀 2.5D 立体环绕",
                "⌨️ 待机 · 打字冲刺",
                "🔄 360° 全边框环绕",
                "💨 原地高速狂飙（固定位置 · 疾速风线）"
            };
            Grid modeGrid = new Grid { Margin = new Thickness(0, 4, 0, 10) };
            modeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            modeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            modeGrid.RowDefinitions.Add(new RowDefinition());
            modeGrid.RowDefinitions.Add(new RowDefinition());
            modeGrid.RowDefinitions.Add(new RowDefinition());

            _modeButtons = new Button[5];
            for (int i = 0; i < 5; i++)
            {
                int idx = i;
                Button mb = MakeActionBtn(modeNames[i], BgBtn);
                mb.FontSize = 11.5;
                if (i == 4)
                {
                    mb.Margin = new Thickness(0, 5, 0, 0);
                    Grid.SetRow(mb, 2);
                    Grid.SetColumn(mb, 0);
                    Grid.SetColumnSpan(mb, 2);
                }
                else
                {
                    mb.Margin = new Thickness(i % 2 == 1 ? 4 : 0, i >= 2 ? 5 : 0, i % 2 == 0 ? 4 : 0, 0);
                    Grid.SetRow(mb, i / 2);
                    Grid.SetColumn(mb, i % 2);
                }
                mb.Click += delegate { _ownerOverlay.ApplyTrackMode((TrackMode)idx); SyncFromConfig(); };
                modeGrid.Children.Add(mb);
                _modeButtons[i] = mb;
            }
            _motoSection.Children.Add(modeGrid);
            root.Children.Add(_motoSection);

            // === Shared Live Sliders Card ===
            Border sliderCard = new Border
            {
                Background = BgCard,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 10)
            };
            StackPanel sliders = new StackPanel();

            sliders.Children.Add(MakeSliderRow("动作 / 骑行速度", 0.35, 2.2, out _slSpeed, out _lblSpeed));
            sliders.Children.Add(MakeSliderRow("整体大小缩放", 0.65, 1.85, out _slScale, out _lblScale));
            sliders.Children.Add(MakeSliderRow("上下微调 (Y)", -90, 90, out _slOffsetY, out _lblOffsetY));
            sliders.Children.Add(MakeSliderRow("左右微调 (X)", -140, 140, out _slOffsetX, out _lblOffsetX));

            _slSpeed.ValueChanged += delegate
            {
                if (_updatingUi) return;
                _config.SpeedMultiplier = Math.Round(_slSpeed.Value, 2);
                _lblSpeed.Text = string.Format("{0:0.0}×", _config.SpeedMultiplier);
                _config.Save();
            };
            _slScale.ValueChanged += delegate
            {
                if (_updatingUi) return;
                _config.Scale = Math.Round(_slScale.Value, 2);
                _lblScale.Text = string.Format("{0:0.00}×", _config.Scale);
                _ownerOverlay.OnVisualSettingsChanged();
            };
            _slOffsetY.ValueChanged += delegate
            {
                if (_updatingUi) return;
                _config.OffsetY = Math.Round(_slOffsetY.Value, 0);
                _lblOffsetY.Text = string.Format("{0:+0;-0;0} px", _config.OffsetY);
                _ownerOverlay.OnVisualSettingsChanged();
            };
            _slOffsetX.ValueChanged += delegate
            {
                if (_updatingUi) return;
                _config.OffsetX = Math.Round(_slOffsetX.Value, 0);
                _lblOffsetX.Text = string.Format("{0:+0;-0;0} px", _config.OffsetX);
                _ownerOverlay.OnVisualSettingsChanged();
            };

            sliderCard.Child = sliders;
            root.Children.Add(sliderCard);

            // === Track Calibration & Toggles ===
            Grid trackBtns = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            trackBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            trackBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Button btnCalib = MakeActionBtn("🎯 手动框选输入框", BgBtn);
            btnCalib.Margin = new Thickness(0, 0, 5, 0);
            btnCalib.Click += delegate { _ownerOverlay.StartCalibration(); };
            Grid.SetColumn(btnCalib, 0);
            trackBtns.Children.Add(btnCalib);

            Button btnAuto = MakeActionBtn("🔄 重置自动识别", BgBtn);
            btnAuto.Click += delegate { _ownerOverlay.ResetAutoTrack(); SyncFromConfig(); };
            Grid.SetColumn(btnAuto, 1);
            trackBtns.Children.Add(btnAuto);
            root.Children.Add(trackBtns);

            _chkGuide = new CheckBox
            {
                Content = "显示基准线参考（调位置时建议打开）",
                Foreground = TextMain, FontSize = 12, Margin = new Thickness(2, 2, 0, 5)
            };
            _chkGuide.Click += delegate { _config.ShowTrackGuide = (_chkGuide.IsChecked == true); _config.Save(); };
            root.Children.Add(_chkGuide);

            _chkClickThrough = new CheckBox
            {
                Content = "🖱️ 鼠标完全穿透（绝不遮挡点击下方按键）",
                Foreground = TextMain, FontSize = 12, Margin = new Thickness(2, 0, 0, 5)
            };
            _chkClickThrough.Click += delegate
            {
                _config.DisableClickThrough = (_chkClickThrough.IsChecked != true);
                _config.Save();
                _ownerOverlay.ApplyClickThroughStyle();
            };
            root.Children.Add(_chkClickThrough);

            _chkHideInactive = new CheckBox
            {
                Content = "仅在 Antigravity 置顶时显示宠物",
                Foreground = TextMain, FontSize = 12, Margin = new Thickness(2, 0, 0, 10)
            };
            _chkHideInactive.Click += delegate { _config.HideWhenAntigravityInactive = (_chkHideInactive.IsChecked == true); _config.Save(); };
            root.Children.Add(_chkHideInactive);

            // === Footer ===
            Grid foot = new Grid();
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Button btnMinTray = MakeActionBtn("收起到托盘 (Ctrl+Alt+M)", BgBtn);
            btnMinTray.Margin = new Thickness(0, 0, 6, 0);
            btnMinTray.Click += delegate { Hide(); };
            Grid.SetColumn(btnMinTray, 0);
            foot.Children.Add(btnMinTray);

            Button btnQuit = MakeActionBtn("❌ 退出程序", BgDanger);
            btnQuit.Click += delegate { _ownerOverlay.QuitApplication(); };
            Grid.SetColumn(btnQuit, 1);
            foot.Children.Add(btnQuit);
            root.Children.Add(foot);

            outer.Child = root;
            Content = outer;
        }

        private static TextBlock MakeSectionLabel(string text)
        {
            return new TextBlock
            {
                Text = text,
                Foreground = TextMuted,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold
            };
        }

        private static Button MakeActionBtn(string text, Brush bg)
        {
            return new Button
            {
                Content = text,
                Background = bg,
                Foreground = TextMain,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(8, 7, 8, 7),
                FontSize = 12,
                Cursor = Cursors.Hand
            };
        }

        private static Button MakeSmallBtn(string text, Brush bg)
        {
            return new Button
            {
                Content = text,
                Background = bg,
                Foreground = TextMain,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(6, 3, 6, 3),
                FontSize = 12,
                Cursor = Cursors.Hand
            };
        }

        private static StackPanel MakeSliderRow(string label, double min, double max, out Slider slider, out TextBlock readout)
        {
            StackPanel sp = new StackPanel { Margin = new Thickness(0, 2, 0, 4) };
            DockPanel top = new DockPanel();
            readout = new TextBlock { Foreground = TextMain, FontSize = 11.5, FontWeight = FontWeights.SemiBold };
            DockPanel.SetDock(readout, Dock.Right);
            top.Children.Add(readout);
            top.Children.Add(new TextBlock { Text = label, Foreground = TextMuted, FontSize = 11.5 });
            sp.Children.Add(top);

            slider = new Slider
            {
                Minimum = min,
                Maximum = max,
                IsMoveToPointEnabled = true,
                Margin = new Thickness(0, 2, 0, 0)
            };
            sp.Children.Add(slider);
            return sp;
        }

        public void SyncFromConfig()
        {
            _updatingUi = true;
            try
            {
                bool isSoccer = ((PetKind)_config.PetKindIndex == PetKind.CR7FreeKick);
                _btnPetSoccer.Background = isSoccer ? BgSoccerAccent : BgBtn;
                _btnPetMoto.Background = isSoccer ? BgBtn : BgPrimary;
                _soccerSection.Visibility = isSoccer ? Visibility.Visible : Visibility.Collapsed;
                _motoSection.Visibility = isSoccer ? Visibility.Collapsed : Visibility.Visible;

                if (_config.IsPaused)
                {
                    _btnPause.Content = "▶ 继续播放";
                    _btnPause.Background = BgPauseActive;
                }
                else
                {
                    _btnPause.Content = "⏸ 暂停动画";
                    _btnPause.Background = BgPrimary;
                }

                _chkSoccerLoop.IsChecked = _config.SoccerAutoLoop;
                _chkSoccerWall.IsChecked = _config.SoccerShowWall;
                _chkSoccerTraj.IsChecked = _config.SoccerShowTrajectory;

                for (int i = 0; i < _skinButtons.Length; i++)
                {
                    _skinButtons[i].Background = (i == _config.SkinIndex) ? BgPrimary : BgBtn;
                }
                for (int i = 0; i < _modeButtons.Length; i++)
                {
                    _modeButtons[i].Background = (i == _config.TrackModeIndex) ? BgPrimary : BgBtn;
                }

                _slSpeed.Value = Math.Max(_slSpeed.Minimum, Math.Min(_slSpeed.Maximum, _config.SpeedMultiplier));
                _lblSpeed.Text = string.Format("{0:0.0}×", _config.SpeedMultiplier);

                _slScale.Value = Math.Max(_slScale.Minimum, Math.Min(_slScale.Maximum, _config.Scale));
                _lblScale.Text = string.Format("{0:0.00}×", _config.Scale);

                _slOffsetY.Value = Math.Max(_slOffsetY.Minimum, Math.Min(_slOffsetY.Maximum, _config.OffsetY));
                _lblOffsetY.Text = string.Format("{0:+0;-0;0} px", _config.OffsetY);

                _slOffsetX.Value = Math.Max(_slOffsetX.Minimum, Math.Min(_slOffsetX.Maximum, _config.OffsetX));
                _lblOffsetX.Text = string.Format("{0:+0;-0;0} px", _config.OffsetX);

                _chkGuide.IsChecked = _config.ShowTrackGuide;
                _chkClickThrough.IsChecked = !_config.DisableClickThrough;
                _chkHideInactive.IsChecked = _config.HideWhenAntigravityInactive;
            }
            finally
            {
                _updatingUi = false;
            }
        }
    }
}
