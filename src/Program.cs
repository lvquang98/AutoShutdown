using System;
using System.Threading;
using System.Windows.Forms;

namespace AutoShutdown
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool startHidden = Array.Exists(args, delegate(string a) { return a.Equals("--tray", StringComparison.OrdinalIgnoreCase); });
            bool createdNew;
            using (Mutex mutex = new Mutex(true, @"Local\AutoShutdown_SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("AutoShutdown đang chạy rồi (xem icon ở khay hệ thống).", "AutoShutdown",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                try { Native.SetProcessDPIAware(); } catch { }
                Settings.MigrateLegacy();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
                {
                    Logger.Write("Lỗi: " + e.Exception);
                };
                Application.Run(new TrayApp(startHidden));
            }
        }
    }
}
