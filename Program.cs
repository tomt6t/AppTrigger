using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace AppTrigger
{
    static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        private static Mutex _mutex;

        [STAThread]
        static void Main(string[] args)
        {
            bool createdNew;
            _mutex = new Mutex(true, "Local\\AppTrigger_SingleInstance_Mutex", out createdNew);
            if (!createdNew)
            {
                MessageBox.Show(
                    "AppTrigger už běží (podívejte se do oznamovací oblasti u hodin).",
                    "AppTrigger",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            try { SetProcessDPIAware(); } catch { }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool startMinimized = false;
            if (args != null)
            {
                foreach (var a in args)
                {
                    if (string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase))
                    {
                        startMinimized = true;
                        break;
                    }
                }
            }

            Application.Run(new MainForm(startMinimized));
            GC.KeepAlive(_mutex);
        }
    }
}
