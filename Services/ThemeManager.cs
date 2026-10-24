using System;
using System.Windows;
using Hauto.Core;

namespace Hauto.Services
{
    public static class ThemeManager
    {
        public const string ThemeLight = "Light";
        public const string ThemeDark = "Dark";

        public static string CurrentTheme { get; private set; } = ThemeLight;

        public static bool IsDarkTheme => string.Equals(CurrentTheme, ThemeDark, StringComparison.OrdinalIgnoreCase);

        public static event Action<string>? ThemeChanged;

        public static void ApplyTheme(string? themeName)
        {
            try
            {
                var app = Application.Current;
                if (app == null) return;

                bool isDark = string.Equals(themeName, ThemeDark, StringComparison.OrdinalIgnoreCase);
                string relativePath = isDark ? "Theme/ModernDarkTheme.xaml" : "Theme/ModernLightTheme.xaml";

                ResourceDictionary newThemeDict;
                try
                {
                    newThemeDict = new ResourceDictionary
                    {
                        Source = new Uri($"pack://application:,,,/Hautoo;component/{relativePath}", UriKind.Absolute)
                    };
                }
                catch
                {
                    newThemeDict = new ResourceDictionary
                    {
                        Source = new Uri(relativePath, UriKind.Relative)
                    };
                }

                var merged = app.Resources.MergedDictionaries;
                ResourceDictionary? oldThemeDict = null;

                for (int i = 0; i < merged.Count; i++)
                {
                    var dict = merged[i];
                    if (dict.Source != null)
                    {
                        string src = dict.Source.OriginalString;
                        if (src.Contains("ModernDarkTheme.xaml", StringComparison.OrdinalIgnoreCase) ||
                            src.Contains("ModernLightTheme.xaml", StringComparison.OrdinalIgnoreCase))
                        {
                            oldThemeDict = dict;
                            break;
                        }
                    }
                }

                if (oldThemeDict != null)
                {
                    int index = merged.IndexOf(oldThemeDict);
                    merged[index] = newThemeDict;
                }
                else
                {
                    merged.Add(newThemeDict);
                }

                CurrentTheme = isDark ? ThemeDark : ThemeLight;
                ThemeChanged?.Invoke(CurrentTheme);
            }
            catch (Exception ex)
            {
                AppLogger.LogError("ThemeManager.ApplyTheme", ex);
            }
        }

        public static string ToggleTheme()
        {
            string newTheme = IsDarkTheme ? ThemeLight : ThemeDark;
            ApplyTheme(newTheme);
            return newTheme;
        }
    }
}
