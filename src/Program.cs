using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace WindowHider
{
    public static class Program
    {
        private const string MutexName = @"Local\WindowHider.SingleInstance";
        private const string ShowSettingsEventName = @"Local\WindowHider.ShowSettings";

        [STAThread]
        public static int Main(string[] args)
        {
            bool showSettings = false;
            foreach (string arg in args)
            {
                if (string.Equals(arg, "--settings", StringComparison.OrdinalIgnoreCase)) showSettings = true;
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    SignalExistingInstance();
                    return 0;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

                string settingsPath = SettingsStore.GetDefaultFilePath();
                bool firstRun = !File.Exists(settingsPath);

                try
                {
                    using (TrayApplicationContext context = new TrayApplicationContext(settingsPath, firstRun || showSettings))
                    {
                        Application.Run(context);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Window Hider could not start.\n\n" + ex.Message,
                        "Window Hider", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
                GC.KeepAlive(mutex);
            }
            return 0;
        }

        private static void SignalExistingInstance()
        {
            // The first instance may still be creating its listener, so retry briefly.
            for (int attempt = 0; attempt < 20; attempt++)
            {
                try
                {
                    using (EventWaitHandle handle = EventWaitHandle.OpenExisting(ShowSettingsEventName))
                    {
                        handle.Set();
                        return;
                    }
                }
                catch (WaitHandleCannotBeOpenedException)
                {
                    Thread.Sleep(100);
                }
                catch (Exception)
                {
                    return;
                }
            }
        }
    }
}
