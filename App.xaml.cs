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

        private void App_DispatcherUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            if (e.Exception is System.Runtime.InteropServices.ExternalException ||
                e.Exception is System.Runtime.InteropServices.COMException)
            {
                // Clipboard or Win32 COM error - don't crash the app
                e.Handled = true;
            }
        }
    }
}
