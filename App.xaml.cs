using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Emgu.CV;

namespace Hauto
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        public App()
        {
            DispatcherUnhandledException += App_DispatcherUnhandledException;
            try
            {
                CvInvoke.NumThreads = 1;
            }
            catch
            {
            }
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            AppDomain.CurrentDomain.UnhandledException += (s, args) =>
            {
                if (args.ExceptionObject is Exception ex)
                {
                    Hauto.Core.AppLogger.LogError("AppDomain.UnhandledException", ex);
                }
            };

            TaskScheduler.UnobservedTaskException += (s, args) =>
            {
                Hauto.Core.AppLogger.LogError("TaskScheduler.UnobservedTaskException", args.Exception);
            };
        }

        private void App_DispatcherUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            Hauto.Core.AppLogger.LogError("DispatcherUnhandledException", e.Exception);

            if (e.Exception is System.Runtime.InteropServices.ExternalException ||
                e.Exception is System.Runtime.InteropServices.COMException)
            {
                // Clipboard or Win32 COM error - don't crash the app
                e.Handled = true;
                return;
            }

            e.Handled = true;
            try
            {
                MessageBox.Show($"Đã xảy ra lỗi giao diện:\n{e.Exception.Message}\n\nXem logs để biết thêm chi tiết.",
                                "Cảnh báo lỗi Hauto", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch { }
        }
    }
}
