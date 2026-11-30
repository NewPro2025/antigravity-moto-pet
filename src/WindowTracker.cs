using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;

namespace AntigravityMotoPet
{
    public struct WindowTrackSnapshot
    {
        public bool FoundAntigravity;
        public bool IsAntigravityActive;
        public bool IsAntigravityMinimized;
        public Rect AntigravityWindowPx;
        public bool FoundInputBox;
        public Rect InputBoxPx;
        public double DetectedCornerRadiusPx;
        public string DetectionSource;
    }

    public static class NativeMethods
    {
        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        public const int WM_NCHITTEST = 0x0084;
        public const int HTTRANSPARENT = -1;

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        public const int WM_HOTKEY = 0x0312;
        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint VK_M = 0x4D;

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        public static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        [DllImport("user32.dll")]
        public static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
        private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

        public static long GetWindowLongPtr(IntPtr hWnd, int nIndex)
        {
            if (IntPtr.Size == 8) return GetWindowLongPtr64(hWnd, nIndex).ToInt64();
            return GetWindowLong32(hWnd, nIndex);
        }

        public static long SetWindowLongPtr(IntPtr hWnd, int nIndex, long dwNewLong)
        {
            if (IntPtr.Size == 8) return SetWindowLongPtr64(hWnd, nIndex, new IntPtr(dwNewLong)).ToInt64();
            return SetWindowLong32(hWnd, nIndex, (int)dwNewLong);
        }

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        public static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        public static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new IntPtr(-4);
    }

    public class WindowTracker : IDisposable
    {
        private readonly object _sync = new object();
        private WindowTrackSnapshot _snapshot;
        private volatile bool _running;
        private volatile bool _enableAutoDetect;
        private Thread _worker;

        private DateTime _lastDetectTime = DateTime.MinValue;
        private DateTime _lastDebugWrite = DateTime.MinValue;
        private IntPtr _cachedHwnd = IntPtr.Zero;
        private Rect _cachedWinRect = Rect.Empty;

        // Cached relative anchor from the last successful UIA/Visual detection so moving/scrolling stays rock-solid
        private bool _hasDetectedRelAnchor;
        private double _relOffsetLeft;
        private double _relBottomMargin;
        private double _relWidth;
        private double _relHeight;
        private double _relRadiusPx;
        private string _lastSource = "None";
        private Rect _pendingCandidateRect = Rect.Empty;
        private int _pendingCandidateHits;
        private string _lastFocusedDebug = "None";
        private AutomationElement _cachedMsgInputEl;
        private DateTime _lastTreeSearch = DateTime.MinValue;

        // Privacy-safe typing activity detection (uses only GetLastInputInfo + cursor position, zero key logging)
        private uint _lastInputTick;
        private NativeMethods.POINT _lastCursorPos;

        public WindowTracker()
        {
            _enableAutoDetect = true;
            _running = true;
            _worker = new Thread(PollLoop);
            _worker.IsBackground = true;
            _worker.SetApartmentState(ApartmentState.MTA);
            _worker.Start();
        }

        public void SetEnableAutoDetect(bool enabled)
        {
            _enableAutoDetect = enabled;
        }

        public void ResetCache()
        {
            _hasDetectedRelAnchor = false;
            _cachedMsgInputEl = null;
            _lastDetectTime = DateTime.MinValue;
            _lastTreeSearch = DateTime.MinValue;
        }

        public WindowTrackSnapshot GetSnapshot()
        {
            lock (_sync)
            {
                return _snapshot;
            }
        }

        public bool PollTypingPulse(bool antigravityActive)
        {
            NativeMethods.LASTINPUTINFO lii = new NativeMethods.LASTINPUTINFO();
            lii.cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.LASTINPUTINFO));
            if (!NativeMethods.GetLastInputInfo(ref lii)) return false;

            NativeMethods.POINT pt;
            NativeMethods.GetCursorPos(out pt);

            bool inputChanged = (lii.dwTime != _lastInputTick);
            bool mouseMoved = (Math.Abs(pt.X - _lastCursorPos.X) > 2 || Math.Abs(pt.Y - _lastCursorPos.Y) > 2);

            _lastInputTick = lii.dwTime;
            _lastCursorPos = pt;

            return inputChanged && !mouseMoved && antigravityActive;
        }

        public double GetIdleSeconds()
        {
            NativeMethods.LASTINPUTINFO lii = new NativeMethods.LASTINPUTINFO();
            lii.cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.LASTINPUTINFO));
            if (!NativeMethods.GetLastInputInfo(ref lii)) return 0.0;
            uint now = (uint)Environment.TickCount;
            uint elapsedMs = unchecked(now - lii.dwTime);
            return elapsedMs / 1000.0;
        }

        private void PollLoop()
        {
            while (_running)
            {
                try
                {
                    WindowTrackSnapshot snap = CaptureSnapshot();
                    lock (_sync)
                    {
                        _snapshot = snap;
                    }
                }
                catch
                {
                }
                Thread.Sleep(160);
            }
        }

        private static double GetDpiScale(IntPtr hwnd)
        {
            try
            {
                uint dpi = NativeMethods.GetDpiForWindow(hwnd);
                if (dpi >= 72 && dpi <= 480) return dpi / 96.0;
            }
            catch
            {
            }
            return 1.0;
        }

        private WindowTrackSnapshot CaptureSnapshot()
        {
            WindowTrackSnapshot snap = new WindowTrackSnapshot();
            IntPtr fgHwnd = NativeMethods.GetForegroundWindow();
            IntPtr bestHwnd = IntPtr.Zero;
            double bestScore = -1.0;
            Rect bestRect = Rect.Empty;
            bool bestMin = false;

            NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                if (!NativeMethods.IsWindowVisible(hWnd)) return true;

                uint pid;
                NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
                string procName = "";
                try
                {
                    using (Process p = Process.GetProcessById((int)pid))
                    {
                        procName = p.ProcessName ?? "";
                    }
                }
                catch
                {
                    return true;
                }

                StringBuilder sb = new StringBuilder(256);
                NativeMethods.GetWindowText(hWnd, sb, sb.Capacity);
                string title = sb.ToString();

                bool isAgyProc = procName.IndexOf("antigravity", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isAgyTitle = title.IndexOf("Antigravity", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isAgyProc && !isAgyTitle) return true;
                if (procName.IndexOf("AntigravityMotoPet", StringComparison.OrdinalIgnoreCase) >= 0) return true;

                bool minimized = NativeMethods.IsIconic(hWnd);
                NativeMethods.RECT wr;
                if (!NativeMethods.GetWindowRect(hWnd, out wr)) return true;
                double w = wr.Right - wr.Left;
                double h = wr.Bottom - wr.Top;
                if (!minimized && (w < 260 || h < 200)) return true;

                double score = w * h;
                if (hWnd == fgHwnd) score += 1e12;
                if (isAgyProc) score += 5e11;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestHwnd = hWnd;
                    bestRect = new Rect(wr.Left, wr.Top, Math.Max(0, w), Math.Max(0, h));
                    bestMin = minimized;
                }
                return true;
            }, IntPtr.Zero);

            if (bestHwnd != IntPtr.Zero)
            {
                snap.FoundAntigravity = true;
                snap.IsAntigravityActive = (bestHwnd == fgHwnd);
                snap.IsAntigravityMinimized = bestMin;
                snap.AntigravityWindowPx = bestRect;

                double dpi = GetDpiScale(bestHwnd);

                if (_enableAutoDetect && !bestMin)
                {
                    bool windowResized = (bestHwnd != _cachedHwnd) ||
                        Math.Abs(bestRect.Width - _cachedWinRect.Width) > 4 ||
                        Math.Abs(bestRect.Height - _cachedWinRect.Height) > 4;

                    bool timeDue = (DateTime.UtcNow - _lastDetectTime).TotalMilliseconds > (_hasDetectedRelAnchor ? 320 : 220);

                    if (windowResized || timeDue)
                    {
                        _lastDetectTime = DateTime.UtcNow;
                        _cachedHwnd = bestHwnd;
                        _cachedWinRect = bestRect;

                        Rect foundRect = Rect.Empty;
                        double foundRadius = 22.0 * dpi;
                        string src = "None";

                        // PRIORITY 1: Native Windows UI Automation direct lock onto Antigravity's "Message input" ComboBox!
                        // Zero jitter, works even when Control Panel is focused, and tracks window/sidebar/multiline resizes instantaneously!
                        Rect uiaBox;
                        if (TryFindInputBoxViaUia(bestHwnd, bestRect, dpi, out uiaBox))
                        {
                            foundRect = uiaBox;
                            src = "UIA-MessageInput";
                        }
                        else if (snap.IsAntigravityActive)
                        {
                            // PRIORITY 2 Fallback: visual bottom-dock border scan only if UIA isn't exposed yet
                            Rect visualBox;
                            double visualR;
                            if (TryFindInputBoxVisually(bestRect, dpi, Rect.Empty, out visualBox, out visualR))
                            {
                                foundRect = visualBox;
                                foundRadius = visualR;
                                src = "Visual";
                            }
                        }

                        if (!foundRect.IsEmpty &&
                            foundRect.Width >= 180 * dpi &&
                            foundRect.Height >= 52 * dpi &&
                            (bestRect.Bottom - foundRect.Bottom) <= 130 * dpi &&
                            (bestRect.Bottom - foundRect.Bottom) >= 0)
                        {
                            if (src == "UIA-MessageInput")
                            {
                                // Native UIA DOM rect is 100% deterministic — apply immediately with zero lag!
                                _hasDetectedRelAnchor = true;
                                _relOffsetLeft = foundRect.Left - bestRect.Left;
                                _relBottomMargin = bestRect.Bottom - foundRect.Bottom;
                                _relWidth = foundRect.Width;
                                _relHeight = foundRect.Height;
                                _relRadiusPx = foundRadius;
                                _lastSource = src;
                            }
                            else
                            {
                                // Stability filter for visual fallback
                                bool matchesPending = !_pendingCandidateRect.IsEmpty &&
                                    Math.Abs(_pendingCandidateRect.Left - foundRect.Left) <= 24 * dpi &&
                                    Math.Abs(_pendingCandidateRect.Width - foundRect.Width) <= 32 * dpi &&
                                    Math.Abs(_pendingCandidateRect.Bottom - foundRect.Bottom) <= 24 * dpi;

                                if (matchesPending) _pendingCandidateHits++;
                                else _pendingCandidateHits = 1;
                                _pendingCandidateRect = foundRect;

                                if (!_hasDetectedRelAnchor || _pendingCandidateHits >= 2 || windowResized)
                                {
                                    _hasDetectedRelAnchor = true;
                                    _relOffsetLeft = foundRect.Left - bestRect.Left;
                                    _relBottomMargin = bestRect.Bottom - foundRect.Bottom;
                                    _relWidth = foundRect.Width;
                                    _relHeight = foundRect.Height;
                                    _relRadiusPx = foundRadius;
                                    _lastSource = src;
                                }
                            }
                        }
                    }

                    if (_hasDetectedRelAnchor)
                    {
                        double l = bestRect.Left + _relOffsetLeft;
                        double t = bestRect.Bottom - _relBottomMargin - _relHeight;
                        // Keep inside Antigravity window bounds
                        if (l < bestRect.Left + 4) l = bestRect.Left + 4;
                        if (l + _relWidth > bestRect.Right - 4) l = Math.Max(bestRect.Left + 4, bestRect.Right - 4 - _relWidth);
                        if (t < bestRect.Top + 40) t = bestRect.Top + 40;

                        snap.FoundInputBox = true;
                        snap.InputBoxPx = new Rect(l, t, Math.Min(_relWidth, bestRect.Width - 8), _relHeight);
                        snap.DetectedCornerRadiusPx = _relRadiusPx;
                        snap.DetectionSource = _lastSource;
                    }
                }

                WriteDebugSnapshot(snap, dpi);
            }

            return snap;
        }

        private void WriteDebugSnapshot(WindowTrackSnapshot snap, double dpi)
        {
            if ((DateTime.UtcNow - _lastDebugWrite).TotalSeconds < 2.5) return;
            _lastDebugWrite = DateTime.UtcNow;
            try
            {
                string path = Path.Combine(PetConfig.GetAppDataDir(), "track_debug.txt");
                string info = string.Format(
                    "Time={0:HH:mm:ss}\r\nDPI={1:F2}\r\nWinPx=({2:0},{3:0},{4:0}x{5:0})\r\nActive={6} FoundBox={7} Source={8}\r\nBoxPx=({9:0},{10:0},{11:0}x{12:0}) BottomMarginPx={13:0} RadiusPx={14:0}\r\nFocusedUIA={15}\r\n",
                    DateTime.Now, dpi,
                    snap.AntigravityWindowPx.Left, snap.AntigravityWindowPx.Top,
                    snap.AntigravityWindowPx.Width, snap.AntigravityWindowPx.Height,
                    snap.IsAntigravityActive, snap.FoundInputBox, snap.DetectionSource ?? "None",
                    snap.InputBoxPx.Left, snap.InputBoxPx.Top, snap.InputBoxPx.Width, snap.InputBoxPx.Height,
                    snap.FoundInputBox ? (snap.AntigravityWindowPx.Bottom - snap.InputBoxPx.Bottom) : -1,
                    snap.DetectedCornerRadiusPx,
                    _lastFocusedDebug);
                File.WriteAllText(path, info);
            }
            catch
            {
            }
        }

        private bool TryFindInputBoxViaUia(IntPtr hwnd, Rect winRect, double dpi, out Rect resultRect)
        {
            resultRect = Rect.Empty;
            try
            {
                uint agyPid;
                NativeMethods.GetWindowThreadProcessId(hwnd, out agyPid);

                // 0) Ultra-fast path (<0.3ms): reuse cached "Message input" UIA element even when Control Panel is focused!
                if (_cachedMsgInputEl != null)
                {
                    try
                    {
                        if (!_cachedMsgInputEl.Current.IsOffscreen)
                        {
                            Rect cr = _cachedMsgInputEl.Current.BoundingRectangle;
                            if (IsLikelyEditor(_cachedMsgInputEl, cr, winRect, dpi))
                            {
                                resultRect = WalkUpToInputContainer(_cachedMsgInputEl, cr, winRect, dpi);
                                return true;
                            }
                        }
                    }
                    catch
                    {
                        _cachedMsgInputEl = null;
                    }
                }

                // 1) Fast path: check currently focused element inside Antigravity
                try
                {
                    AutomationElement focused = AutomationElement.FocusedElement;
                    if (focused != null)
                    {
                        int fPid = focused.Current.ProcessId;
                        Rect fr = focused.Current.BoundingRectangle;
                        _lastFocusedDebug = string.Format("{0} '{1}' ({2:0},{3:0},{4:0}x{5:0})",
                            focused.Current.ControlType.ProgrammaticName,
                            (focused.Current.Name ?? "").Replace("\r", "").Replace("\n", ""),
                            fr.Left, fr.Top, fr.Width, fr.Height);
                        if ((fPid == (int)agyPid || winRect.Contains(fr)) &&
                            IsLikelyEditor(focused, fr, winRect, dpi))
                        {
                            _cachedMsgInputEl = focused;
                            resultRect = WalkUpToInputContainer(focused, fr, winRect, dpi);
                            return true;
                        }
                    }
                }
                catch
                {
                }

                // 2) Direct search for Antigravity's native UIA element: Name == "Message input" (throttled to every 1.2s)
                if ((DateTime.UtcNow - _lastTreeSearch).TotalMilliseconds < 1200) return false;
                _lastTreeSearch = DateTime.UtcNow;

                AutomationElement root = AutomationElement.FromHandle(hwnd);
                if (root == null) return false;

                System.Windows.Automation.Condition msgCond = new PropertyCondition(
                    AutomationElement.NameProperty,
                    "Message input");
                AutomationElement msgEl = root.FindFirst(TreeScope.Descendants, msgCond);
                if (msgEl != null)
                {
                    try
                    {
                        if (!msgEl.Current.IsOffscreen)
                        {
                            Rect r = msgEl.Current.BoundingRectangle;
                            if (IsLikelyEditor(msgEl, r, winRect, dpi))
                            {
                                _cachedMsgInputEl = msgEl;
                                resultRect = WalkUpToInputContainer(msgEl, r, winRect, dpi);
                                return true;
                            }
                        }
                    }
                    catch
                    {
                    }
                }

                // 3) Secondary fallback: ComboBox or Edit near bottom dock strip
                System.Windows.Automation.Condition comboOrEdit = new OrCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ComboBox),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
                AutomationElementCollection candidates = root.FindAll(TreeScope.Descendants, comboOrEdit);
                AutomationElement bestEl = null;
                Rect bestR = Rect.Empty;
                double bestScore = -1.0;

                foreach (AutomationElement el in candidates)
                {
                    try
                    {
                        if (el.Current.IsOffscreen) continue;
                        Rect r = el.Current.BoundingRectangle;
                        if (!IsLikelyEditor(el, r, winRect, dpi)) continue;
                        double score = r.Width * 2.0 + r.Bottom;
                        string n = el.Current.Name ?? "";
                        if (n.IndexOf("Message", StringComparison.OrdinalIgnoreCase) >= 0) score += 5000.0;
                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestEl = el;
                            bestR = r;
                        }
                    }
                    catch
                    {
                    }
                }

                if (bestEl != null)
                {
                    _cachedMsgInputEl = bestEl;
                    resultRect = WalkUpToInputContainer(bestEl, bestR, winRect, dpi);
                    return true;
                }
            }
            catch
            {
            }
            return false;
        }

        private static bool IsLikelyEditor(AutomationElement el, Rect r, Rect winRect, double dpi)
        {
            if (r.IsEmpty || double.IsInfinity(r.Width) || double.IsInfinity(r.Height)) return false;
            if (r.Width < 160 * dpi || r.Width > winRect.Width * 0.96) return false;
            if (r.Height < 12 * dpi || r.Height > 320 * dpi) return false;
            if (r.Left < winRect.Left || r.Right > winRect.Right) return false;
            if (r.Bottom < winRect.Bottom - 260 * dpi) return false;
            if (r.Bottom > winRect.Bottom) return false;

            string name = (el.Current.Name ?? "") + " " + (el.Current.HelpText ?? "");
            ControlType ct = el.Current.ControlType;
            if (name.IndexOf("Message input", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (ct == ControlType.ComboBox && r.Width >= 260 * dpi) return true;
            if (ct == ControlType.Edit || ct == ControlType.Document) return true;
            if (el.Current.IsKeyboardFocusable && (ct == ControlType.Group || ct == ControlType.Custom || ct == ControlType.Text))
            {
                if (name.IndexOf("Ask", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("mention", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("message", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("prompt", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        private static Rect WalkUpToInputContainer(AutomationElement editEl, Rect editRect, Rect winRect, double dpi)
        {
            Rect best = Rect.Empty;
            try
            {
                AutomationElement cur = editEl;
                for (int depth = 0; depth < 6; depth++)
                {
                    AutomationElement parent = TreeWalker.RawViewWalker.GetParent(cur);
                    if (parent == null) break;
                    Rect pr = parent.Current.BoundingRectangle;
                    if (pr.IsEmpty || double.IsInfinity(pr.Width) || double.IsInfinity(pr.Height)) break;

                    bool encloses =
                        pr.Left <= editRect.Left + 2 &&
                        pr.Right >= editRect.Right - 2 &&
                        pr.Top <= editRect.Top + 2 &&
                        pr.Bottom >= editRect.Bottom - 2;

                    // Antigravity's outer rounded pill container tightly wraps the "Message input" + bottom toolbar row!
                    bool reasonableMargins =
                        (editRect.Left - pr.Left) <= 75 * dpi &&
                        (pr.Right - editRect.Right) <= 95 * dpi &&
                        (editRect.Top - pr.Top) <= 32 * dpi &&
                        (pr.Bottom - editRect.Bottom) <= 85 * dpi &&
                        pr.Height >= editRect.Height + 28 * dpi && pr.Height <= 360 * dpi &&
                        pr.Width >= editRect.Width && pr.Width <= winRect.Width * 0.92;

                    if (encloses && reasonableMargins)
                    {
                        best = pr;
                    }
                    else if (pr.Height > 380 * dpi || pr.Width > winRect.Width * 0.94)
                    {
                        break;
                    }
                    cur = parent;
                }
            }
            catch
            {
            }

            if (!best.IsEmpty) return best;

            // Exact DPI-scaled padding calibrated directly from Antigravity's real "Message input" geometry!
            double left = Math.Max(winRect.Left + 8 * dpi, editRect.Left - 14 * dpi);
            double top = Math.Max(winRect.Top + 8 * dpi, editRect.Top - 10 * dpi);
            double right = Math.Min(winRect.Right - 8 * dpi, editRect.Right + 14 * dpi);
            double bottom = Math.Min(winRect.Bottom - 8 * dpi, editRect.Bottom + 54 * dpi);
            return new Rect(left, top, Math.Max(180 * dpi, right - left), Math.Max(68 * dpi, bottom - top));
        }

        // === Visual Rounded Input-Box Pill Detector (Strictly Bottom-Dock Strip Only!) ===
        // Scans ONLY the bottom 320 DIPs of the Antigravity window and requires the box's bottom edge
        // to sit within the bottom input-dock margin (8..110 DIPs above window bottom).
        // Completely immune to chat code blocks / cards above, and collects multiple spans per row
        // so sidebars or right auxiliary panes never break input-box detection.
        private struct RowSpan
        {
            public int L;
            public int R;
            public int Sign;
            public int Hits;
        }

        private static bool TryFindInputBoxVisually(Rect winRect, double dpi, Rect uiaHint, out Rect detectedRect, out double cornerRadiusPx)
        {
            detectedRect = Rect.Empty;
            cornerRadiusPx = 20.0 * dpi;

            int scanHeight = (int)Math.Round(Math.Min(winRect.Height * 0.45, 380 * dpi));
            int regionTop = (int)Math.Round(winRect.Bottom) - scanHeight;
            int regionLeft = (int)Math.Round(winRect.Left);
            int regionW = (int)Math.Round(winRect.Width);
            int regionH = scanHeight;

            if (regionW < 260 || regionH < 80 || regionW > 4600 || regionH > 1200) return false;

            try
            {
                using (Bitmap bmp = new Bitmap(regionW, regionH, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.CopyFromScreen(regionLeft, regionTop, 0, 0, new System.Drawing.Size(regionW, regionH), CopyPixelOperation.SourceCopy);
                    }

                    BitmapData bd = bmp.LockBits(new Rectangle(0, 0, regionW, regionH), ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                    byte[] raw = new byte[bd.Stride * regionH];
                    Marshal.Copy(bd.Scan0, raw, 0, raw.Length);
                    int stride = bd.Stride;
                    bmp.UnlockBits(bd);

                    byte[] luma = new byte[regionW * regionH];
                    byte[] neutral = new byte[regionW * regionH];
                    for (int y = 0; y < regionH; y++)
                    {
                        int rowOff = y * stride;
                        int idxOff = y * regionW;
                        for (int x = 0; x < regionW; x++)
                        {
                            int b = raw[rowOff + x * 3];
                            int gr = raw[rowOff + x * 3 + 1];
                            int r = raw[rowOff + x * 3 + 2];
                            int maxC = r > gr ? (r > b ? r : b) : (gr > b ? gr : b);
                            int minC = r < gr ? (r < b ? r : b) : (gr < b ? gr : b);
                            luma[idxOff + x] = (byte)((r * 3 + gr * 4 + b) >> 3);
                            neutral[idxOff + x] = (byte)((maxC - minC) <= 28 ? 1 : 0);
                        }
                    }

                    // Input box width is typically 360..1100 DIPs (even on 4K maximized screens!)
                    int minSpanW = (int)Math.Round(Math.Max(220 * dpi, Math.Min(360 * dpi, regionW * 0.16)));
                    int maxSpanW = (int)Math.Round(Math.Min(regionW * 0.90, 1280 * dpi));
                    int gapBridge = (int)Math.Round(120 * dpi); // bridges across the 108 DIP MotoGP bike!
                    int diffStep = Math.Max(4, (int)Math.Round(5 * dpi));
                    int minBoxH = (int)Math.Round(56 * dpi);
                    int maxBoxH = (int)Math.Round(Math.Min(regionH - 12, 320 * dpi));

                    // Collect up to 3 valid spans per row so sidebars/panels never hide the input box!
                    System.Collections.Generic.List<RowSpan>[] rowSpans = new System.Collections.Generic.List<RowSpan>[regionH];
                    int xMinScan = (int)Math.Round(12 * dpi);
                    int xMaxScan = regionW - (int)Math.Round(12 * dpi);

                    for (int y = diffStep + 2; y < regionH - diffStep - 4; y++)
                    {
                        for (int sign = -1; sign <= 1; sign += 2)
                        {
                            int curStart = -1, lastHit = -1, hitCount = 0;
                            for (int x = xMinScan; x < xMaxScan; x++)
                            {
                                int iUp = (y - diffStep) * regionW + x;
                                int iDn = (y + diffStep) * regionW + x;
                                bool isEdge = false;
                                if (neutral[iUp] == 1 && neutral[iDn] == 1)
                                {
                                    int d = (luma[iDn] - luma[iUp]) * sign;
                                    if (d >= 9)
                                    {
                                        isEdge = true;
                                    }
                                }

                                if (isEdge)
                                {
                                    if (curStart < 0)
                                    {
                                        curStart = x;
                                        hitCount = 1;
                                    }
                                    else if (x - lastHit <= gapBridge)
                                    {
                                        hitCount++;
                                    }
                                    else
                                    {
                                        int spanW = lastHit - curStart;
                                        if (spanW >= minSpanW && spanW <= maxSpanW && hitCount > spanW * 0.52)
                                        {
                                            if (rowSpans[y] == null) rowSpans[y] = new System.Collections.Generic.List<RowSpan>(3);
                                            rowSpans[y].Add(new RowSpan { L = curStart, R = lastHit, Sign = sign, Hits = hitCount });
                                        }
                                        curStart = x;
                                        hitCount = 1;
                                    }
                                    lastHit = x;
                                }
                            }
                            if (curStart >= 0)
                            {
                                int spanW = lastHit - curStart;
                                if (spanW >= minSpanW && spanW <= maxSpanW && hitCount > spanW * 0.52)
                                {
                                    if (rowSpans[y] == null) rowSpans[y] = new System.Collections.Generic.List<RowSpan>(3);
                                    rowSpans[y].Add(new RowSpan { L = curStart, R = lastHit, Sign = sign, Hits = hitCount });
                                }
                            }
                        }
                    }

                    // STRICT BOTTOM-DOCK CONSTRAINT:
                    // Real Antigravity input box bottom edge MUST be within [8..110 DIPs] above winRect.Bottom!
                    int botYMax = regionH - (int)Math.Round(10 * dpi);
                    int botYMin = Math.Max(minBoxH + 8, regionH - (int)Math.Round(110 * dpi));

                    int bestYTop = -1, bestYBot = -1, bestPairL = 0, bestPairR = 0;
                    double bestPairScore = -1.0;

                    for (int yBot = botYMax; yBot >= botYMin; yBot--)
                    {
                        if (rowSpans[yBot] == null) continue;
                        for (int bi = 0; bi < rowSpans[yBot].Count; bi++)
                        {
                            RowSpan bs = rowSpans[yBot][bi];
                            int topStart = Math.Max(6, yBot - maxBoxH);
                            int topEnd = Math.Max(6, yBot - minBoxH);

                            for (int yTop = topEnd; yTop >= topStart; yTop--)
                            {
                                if (rowSpans[yTop] == null) continue;
                                for (int ti = 0; ti < rowSpans[yTop].Count; ti++)
                                {
                                    RowSpan ts = rowSpans[yTop][ti];
                                    if (ts.Sign != -bs.Sign) continue;

                                    int tol = (int)Math.Round(30 * dpi);
                                    if (Math.Abs(ts.L - bs.L) > tol || Math.Abs(ts.R - bs.R) > tol) continue;

                                    int pairL = Math.Min(ts.L, bs.L);
                                    int pairR = Math.Max(ts.R, bs.R);
                                    int pairW = pairR - pairL;
                                    int pairH = yBot - yTop;

                                    // Verify interior fill contrasts cleanly against outside background above yTop
                                    int midY = (yTop + yBot) / 2;
                                    int sampleX = (pairL + pairR) / 2;
                                    int outY = Math.Max(2, yTop - (int)Math.Round(14 * dpi));
                                    int fillDiff = Math.Abs(luma[midY * regionW + sampleX] - luma[outY * regionW + sampleX]);
                                    if (fillDiff < 6) continue;

                                    // Favor bottom-most pill closest to horizontal chat center with realistic input-box height (70..160 DIPs)
                                    double distFromBottom = (regionH - yBot) / dpi;
                                    double score = (120.0 - distFromBottom) * 14.0 + (pairW / dpi) * 1.4 + fillDiff * 12.0;
                                    if (pairH >= 68 * dpi && pairH <= 165 * dpi) score += 320.0;

                                    if (!uiaHint.IsEmpty)
                                    {
                                        double boxCx = regionLeft + (pairL + pairR) * 0.5;
                                        double hintCx = uiaHint.Left + uiaHint.Width * 0.5;
                                        if (Math.Abs(boxCx - hintCx) < 120 * dpi)
                                        {
                                            score += 1200.0;
                                        }
                                    }

                                    if (score > bestPairScore)
                                    {
                                        bestPairScore = score;
                                        bestYTop = yTop;
                                        bestYBot = yBot;
                                        bestPairL = pairL;
                                        bestPairR = pairR;
                                    }
                                }
                            }
                        }
                    }

                    if (bestYTop < 0 || bestYBot < 0) return false;

                    // Refine exact outer Top & Bottom edges (catch Antigravity's outer double-border halo!)
                    int exactTop = bestYTop;
                    int exactBot = bestYBot;
                    int midX = (bestPairL + bestPairR) / 2;
                    int outBgY = Math.Max(1, bestYTop - (int)Math.Round(18 * dpi));
                    int bgLumaVal = luma[outBgY * regionW + midX];
                    int outerScan = (int)Math.Round(12 * dpi);
                    for (int dy = 1; dy <= outerScan; dy++)
                    {
                        int yy = bestYTop - dy;
                        if (yy < 2) break;
                        int cnt = 0, tot = 0;
                        for (int x = bestPairL + 16; x <= bestPairR - 16; x += 6)
                        {
                            tot++;
                            int idx = yy * regionW + x;
                            if (neutral[idx] == 1 && Math.Abs(luma[idx] - bgLumaVal) >= 8) cnt++;
                        }
                        if (tot > 0 && cnt > tot * 0.55) exactTop = yy;
                    }
                    for (int dy = 1; dy <= outerScan; dy++)
                    {
                        int yy = bestYBot + dy;
                        if (yy >= regionH - 2) break;
                        int cnt = 0, tot = 0;
                        for (int x = bestPairL + 16; x <= bestPairR - 16; x += 6)
                        {
                            tot++;
                            int idx = yy * regionW + x;
                            if (neutral[idx] == 1 && Math.Abs(luma[idx] - bgLumaVal) >= 8) cnt++;
                        }
                        if (tot > 0 && cnt > tot * 0.55) exactBot = yy;
                    }

                    // Refine exact Left & Right vertical outer edges across middle rows (median to ignore motorcycle)
                    int yMid1 = exactTop + (int)Math.Round(Math.Min(26 * dpi, (exactBot - exactTop) * 0.30));
                    int yMid2 = exactBot - (int)Math.Round(Math.Min(26 * dpi, (exactBot - exactTop) * 0.30));
                    int maxCornerSearch = (int)Math.Round(44 * dpi);

                    int[] leftSamples = new int[15];
                    int[] rightSamples = new int[15];
                    int lCnt = 0, rCnt = 0;

                    for (int i = 0; i < 15; i++)
                    {
                        int yy = yMid1 + (yMid2 - yMid1) * i / 14;
                        // Scan LEFT outward from inside the pill to find outermost contrast edge
                        int foundL = bestPairL;
                        int scanLStart = Math.Min(regionW - 4, bestPairL + (int)Math.Round(10 * dpi));
                        int scanLEnd = Math.Max(3, bestPairL - maxCornerSearch);
                        for (int x = scanLEnd; x <= scanLStart; x++)
                        {
                            int idx = yy * regionW + x;
                            if (neutral[idx] == 1 && Math.Abs(luma[idx] - bgLumaVal) >= 12)
                            {
                                foundL = x;
                                break;
                            }
                        }
                        leftSamples[lCnt++] = foundL;

                        // Scan RIGHT outward from inside the pill
                        int foundR = bestPairR;
                        int scanRStart = Math.Max(3, bestPairR - (int)Math.Round(10 * dpi));
                        int scanREnd = Math.Min(regionW - 4, bestPairR + maxCornerSearch);
                        for (int x = scanREnd; x >= scanRStart; x--)
                        {
                            int idx = yy * regionW + x;
                            if (neutral[idx] == 1 && Math.Abs(luma[idx] - bgLumaVal) >= 12)
                            {
                                foundR = x;
                                break;
                            }
                        }
                        rightSamples[rCnt++] = foundR;
                    }

                    Array.Sort(leftSamples, 0, lCnt);
                    Array.Sort(rightSamples, 0, rCnt);
                    int exactLeft = leftSamples[lCnt / 2];
                    int exactRight = rightSamples[rCnt / 2];

                    if (exactRight - exactLeft < minSpanW) return false;

                    // Estimate rounded pill corner radius from horizontal flat span vs outer vertical edge
                    double rEst = ((bestPairL - exactLeft) + (exactRight - bestPairR)) * 0.5;
                    if (rEst < 14 * dpi) rEst = 20 * dpi;
                    if (rEst > 30 * dpi) rEst = 26 * dpi;

                    cornerRadiusPx = rEst;
                    detectedRect = new Rect(
                        regionLeft + exactLeft,
                        regionTop + exactTop,
                        exactRight - exactLeft,
                        exactBot - exactTop);
                    return true;
                }
            }
            catch
            {
            }
            return false;
        }

        public void Dispose()
        {
            _running = false;
        }
    }
}
