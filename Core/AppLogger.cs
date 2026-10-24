using System;
using System.Diagnostics;
using System.IO;

namespace Hauto.Core
{
    public static class AppLogger
    {
        private static readonly object _lock = new();
        private static readonly string _logDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs");

        static AppLogger()
        {
            try
            {
                if (!Directory.Exists(_logDir))
                {
                    Directory.CreateDirectory(_logDir);
                }
            }
            catch
            {
            }
        }

        public static void LogInfo(string message) => Write("INFO", message);
        public static void LogWarn(string message) => Write("WARN", message);
        public static void LogError(string message, Exception? ex = null)
        {
            string full = ex != null ? $"{message} | Exception: {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}" : message;
            Write("ERROR", full);
        }

        private static void Write(string level, string message)
        {
            string time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
            string entry = $"[{time}] [{level}] {message}";

            Debug.WriteLine(entry);

            lock (_lock)
            {
                try
                {
                    if (!Directory.Exists(_logDir))
                    {
                        Directory.CreateDirectory(_logDir);
                    }

                    string logFile = Path.Combine(_logDir, $"app-{DateTime.Now:yyyy-MM-dd}.log");
                    File.AppendAllText(logFile, entry + Environment.NewLine);
                }
                catch
                {
                }
            }
        }
    }
}
