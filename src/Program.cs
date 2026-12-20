using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace DeskSpider
{
    internal static class Program
    {
        static int errorsLogged;

        [STAThread]
        static void Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--make-icon") { IconMaker.Save(args[1]); return; }
            bool quiet = Array.IndexOf(args, "--startup") >= 0;

            // Only one Desk Spider at a time (add more spiders from the panel instead).
            // Opening the exe again just brings up the control panel of the one that is running.
            using (var showPanel = new EventWaitHandle(false, EventResetMode.AutoReset, "DeskSpider.ShowPanel"))
            using (var mutex = new Mutex(true, "DeskSpider.SingleInstance", out bool first))
            {
                if (!first)
                {
                    if (quiet) return;
                    Native.AllowSetForegroundWindow(-1); // let the running copy come to the front
                    showPanel.Set();
                    return;
                }
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += (s, e) => LogError(e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) => LogError(e.ExceptionObject as Exception);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new PetManager(showPanel, !quiet));
            }
        }
        /// <summary>Writes problems to %AppData%\DeskSpider\error.log instead of popping up dialogs.</summary>
        static void LogError(Exception ex)
        {
            if (ex == null || Interlocked.Increment(ref errorsLogged) > 20) return;
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeskSpider");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "error.log"), $"[{DateTime.Now:u}] {ex}{Environment.NewLine}{Environment.NewLine}");
            }
            catch { }
        }
    }
}
