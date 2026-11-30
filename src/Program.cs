using System;
using System.Threading;
using System.Windows;

namespace AntigravityMotoPet
{
    public static class Program
    {
        private static Mutex _singleInstanceMutex;

        [STAThread]
        public static void Main(string[] args)
        {
            // Enable Per-Monitor DPI awareness so screen pixel coordinates match Windows 11 scaling accurately
            try
            {
                if (!NativeMethods.SetProcessDpiAwarenessContext(NativeMethods.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2))
                {
                    NativeMethods.SetProcessDPIAware();
                }
            }
            catch
            {
                try { NativeMethods.SetProcessDPIAware(); } catch { }
            }

            bool createdNew;
            _singleInstanceMutex = new Mutex(true, "Global\\AntigravityMotoPet_SingleInstance_v1", out createdNew);
            if (!createdNew)
            {
                MessageBox.Show("Antigravity 摩托车宠物已经在运行啦！\n请查看右下角系统托盘图标，或右键点击小摩托进行设置。",
                    "Antigravity 摩托车宠物", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                Application app = new Application();
                OverlayWindow win = new OverlayWindow();
                app.Run(win);
            }
            finally
            {
                if (_singleInstanceMutex != null)
                {
                    _singleInstanceMutex.ReleaseMutex();
                    _singleInstanceMutex.Dispose();
                }
            }
        }
    }
}
