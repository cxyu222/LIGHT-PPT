using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace LightPPT
{
    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            // Handle the headless test mode before creating any WPF Application.
            // This also makes --selftest reliable when launched from a console or
            // automation script without a message loop.
            string selfTestDir = null;
            string startFile = null;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string arg = args[i];
                    if (string.IsNullOrEmpty(arg)) continue;
                    if (arg == "--selftest")
                    {
                        selfTestDir = i + 1 < args.Length ? args[i + 1] : Environment.CurrentDirectory;
                        break;
                    }
                    if (startFile == null && !arg.StartsWith("-")) startFile = arg;
                }
            }
            if (selfTestDir != null)
            {
                int code;
                try
                {
                    code = SelfTest.Run(selfTestDir);
                }
                catch (Exception ex)
                {
                    LogError(ex);
                    code = 2;
                }
                Environment.Exit(code);
                return;
            }

            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            app.DispatcherUnhandledException += OnDispatcherUnhandledException;

            try
            {
                MainWindow window = new MainWindow(startFile);
                app.MainWindow = window;
                window.Show();
                app.Run();
            }
            catch (Exception ex)
            {
                LogError(ex);
                MessageBox.Show("轻PPT 启动失败：\n" + ex.Message, "轻PPT",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            LogError(e.Exception);
            try
            {
                MessageBox.Show("发生意外错误，但程序已尝试继续运行。\n\n" + e.Exception.Message,
                    "轻PPT", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch
            {
            }
            e.Handled = true;
        }

        private static void LogError(Exception ex)
        {
            try
            {
                string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LightPPT");
                Directory.CreateDirectory(folder);
                string file = Path.Combine(folder, "error.log");
                File.AppendAllText(file, "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + ex + "\r\n\r\n");
            }
            catch
            {
            }
        }
    }
}
