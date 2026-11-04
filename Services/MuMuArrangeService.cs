using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using Hauto.Core;
using Hautoo.Winapi;

namespace Hauto.Services
{
    public sealed class WindowPlacement
    {
        public int Index { get; set; }
        public int Row { get; set; }
        public int Column { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
    }

    public static class MuMuArrangeService
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;

            public int Width => Right - Left;
            public int Height => Bottom - Top;
        }

        public const uint SPI_GETWORKAREA = 0x0030;
        public const int SW_RESTORE = 9;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_SHOWWINDOW = 0x0040;
        public const uint SWP_FLAGS = 0x0054; // SWP_NOZORDER | SWP_NOACTIVATE | SWP_SHOWWINDOW

        private const uint DESKTOP_READOBJECTS = 0x0001;
        private const uint DESKTOP_ENUMERATE = 0x0040;

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SystemParametersInfo(uint uiAction, uint uiParam, ref RECT pvParam, uint fWinIni);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr OpenInputDesktop(uint dwFlags, [MarshalAs(UnmanagedType.Bool)] bool fInherit, uint dwDesiredAccess);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetThreadDesktop(IntPtr hDesktop);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CloseDesktop(IntPtr hDesktop);

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EnumDesktopWindows(IntPtr hDesktop, EnumWindowsProc lpfn, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EnumWindows(EnumWindowsProc lpfn, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        private static readonly HashSet<string> MuMuProcessNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "MuMuNxDevice",
            "MuMuNxMain",
            "MuMuPlayer",
            "NemuPlayer"
        };

        /// <summary>
        /// Tính toán bố cục cửa sổ theo kích thước màn hình và số lượng cửa sổ.
        /// - 1 máy: 1 cột.
        /// - 2 máy: 2 cột (1 hàng).
        /// - >= 3 máy: 3 cột (3 máy 1 hàng).
        /// - Remote từ điện thoại (Width &lt; 1200 hoặc màn dọc): 1 cột.
        /// </summary>
        public static List<WindowPlacement> CalculateLayout(
            int windowCount,
            int screenWidth,
            int screenHeight,
            int screenLeft,
            int screenTop,
            out bool isPhoneRemote,
            out int columns)
        {
            isPhoneRemote = (screenWidth < 1200) || (screenWidth < screenHeight);

            if (isPhoneRemote)
            {
                columns = 1;
            }
            else if (windowCount == 2)
            {
                columns = 2;
            }
            else if (windowCount >= 3)
            {
                columns = 3;
            }
            else
            {
                columns = 1;
            }

            if (windowCount <= 0 || screenWidth <= 0 || screenHeight <= 0)
            {
                return new List<WindowPlacement>();
            }

            int cols = Math.Max(1, columns);
            int rows = (int)Math.Ceiling((double)windowCount / cols);
            int winWidth = screenWidth / cols;
            int idealHeight = (int)(winWidth * 9.0 / 16.0) + 40;
            int maxHeightPerRow = rows > 0 ? (screenHeight / rows) : screenHeight;
            int winHeight = Math.Min(idealHeight, maxHeightPerRow);

            var list = new List<WindowPlacement>(windowCount);
            for (int i = 0; i < windowCount; i++)
            {
                int c = i % cols;
                int r = i / cols;
                int x = screenLeft + c * winWidth;
                int y = screenTop + r * winHeight;

                list.Add(new WindowPlacement
                {
                    Index = i,
                    Row = r,
                    Column = c,
                    X = x,
                    Y = y,
                    Width = winWidth,
                    Height = winHeight
                });
            }

            return list;
        }

        /// <summary>
        /// Chuyển đổi JToken / chuỗi hexa hoặc số sang handle IntPtr.
        /// Hỗ trợ: "0x1234abcd", hex 8 ký tự của MuMu ("000604AE", "02930426"), số nguyên decimal ("65535").
        /// </summary>
        public static IntPtr ParseHwnd(JToken? token)
        {
            if (token == null) return IntPtr.Zero;
            string? str = token.ToString().Trim();
            if (string.IsNullOrEmpty(str)) return IntPtr.Zero;

            try
            {
                if (str.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                {
                    if (long.TryParse(str.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long hexVal) && hexVal > 0)
                    {
                        return new IntPtr(hexVal);
                    }
                }

                bool hasHexLetters = str.Any(c => (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'));
                bool canBeHex = long.TryParse(str, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long parsedHex) && parsedHex > 0;
                bool canBeInt = long.TryParse(str, NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsedInt) && parsedInt > 0;

                if (canBeHex && IsWindow(new IntPtr(parsedHex)))
                {
                    return new IntPtr(parsedHex);
                }

                if (canBeInt && IsWindow(new IntPtr(parsedInt)))
                {
                    return new IntPtr(parsedInt);
                }

                if (hasHexLetters && canBeHex)
                {
                    return new IntPtr(parsedHex);
                }

                if (canBeHex && str.Length == 8 && str.StartsWith("0"))
                {
                    return new IntPtr(parsedHex);
                }

                if (canBeInt)
                {
                    return new IntPtr(parsedInt);
                }

                if (canBeHex)
                {
                    return new IntPtr(parsedHex);
                }
            }
            catch
            {
            }

            return IntPtr.Zero;
        }

        /// <summary>
        /// Lấy danh sách HWND của các cửa sổ giả lập MuMu Player đang hoạt động.
        /// 1. Ưu tiên đọc qua CLI: mumu-cli info -v all (trường main_wnd).
        /// 2. Fallback qua EnumDesktopWindows / EnumWindows tìm process MuMuNxDevice, MuMuNxMain, MuMuPlayer, NemuPlayer.
        /// </summary>
        public static List<(int Index, string Name, IntPtr Hwnd)> GetActiveMuMuWindows()
        {
            var result = new List<(int Index, string Name, IntPtr Hwnd)>();
            var seenHwnds = new HashSet<IntPtr>();

            // Cách 1: mumu-cli.exe info -v all
            try
            {
                string? output = RunMuMuCli("info -v all", 2500);
                if (!string.IsNullOrWhiteSpace(output) && output.TrimStart().StartsWith("{"))
                {
                    var jObj = JObject.Parse(output);
                    foreach (var prop in jObj.Properties())
                    {
                        if (int.TryParse(prop.Name, out int vmIdx) && prop.Value is JObject item)
                        {
                            bool isStarted = item["is_android_started"]?.ToObject<bool>() ?? false;
                            bool isProc = item["is_process_started"]?.ToObject<bool>() ?? false;

                            if (!isStarted && !isProc)
                            {
                                continue;
                            }

                            string name = item["name"]?.ToString() ?? $"MuMu-{vmIdx}";
                            IntPtr hwnd = ParseHwnd(item["main_wnd"]);

                            if (hwnd != IntPtr.Zero)
                            {
                                result.Add((vmIdx, name, hwnd));
                                seenHwnds.Add(hwnd);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogWarn($"GetActiveMuMuWindows CLI parsing error: {ex.Message}");
            }

            // Cách 2: Fallback nếu CLI không tìm được hoặc không có main_wnd hợp lệ
            if (result.Count == 0)
            {
                var fallbackList = FindWindowsByEnumDesktop(seenHwnds);
                if (fallbackList.Count > 0)
                {
                    result.AddRange(fallbackList);
                }
            }

            return result.OrderBy(x => x.Index).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static List<(int Index, string Name, IntPtr Hwnd)> FindWindowsByEnumDesktop(HashSet<IntPtr> seenHwnds)
        {
            var list = new List<(int Index, string Name, IntPtr Hwnd)>();
            IntPtr hDesktop = IntPtr.Zero;

            try
            {
                try
                {
                    hDesktop = OpenInputDesktop(0, false, DESKTOP_READOBJECTS | DESKTOP_ENUMERATE);
                }
                catch
                {
                    hDesktop = IntPtr.Zero;
                }

                bool EnumProc(IntPtr hWnd, IntPtr lParam)
                {
                    if (!IsWindow(hWnd) || !IsWindowVisible(hWnd) || seenHwnds.Contains(hWnd))
                    {
                        return true;
                    }

                    GetWindowThreadProcessId(hWnd, out uint pid);
                    if (pid == 0)
                    {
                        return true;
                    }

                    string? procName = null;
                    try
                    {
                        using var proc = Process.GetProcessById((int)pid);
                        procName = proc.ProcessName;
                    }
                    catch
                    {
                        return true;
                    }

                    if (string.IsNullOrEmpty(procName) || !MuMuProcessNames.Contains(procName))
                    {
                        return true;
                    }

                    var sbClass = new StringBuilder(256);
                    GetClassName(hWnd, sbClass, sbClass.Capacity);
                    string className = sbClass.ToString();

                    // Khớp class Qt5*QWindowIcon hoặc Qt6*QWindowIcon
                    bool isQtWindow = className.IndexOf("QWindowIcon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                      className.StartsWith("Qt5", StringComparison.OrdinalIgnoreCase) ||
                                      className.StartsWith("Qt6", StringComparison.OrdinalIgnoreCase);

                    if (!isQtWindow)
                    {
                        return true;
                    }

                    // Bỏ qua cửa sổ con hoặc thanh ẩn nhỏ
                    if (GetWindowRect(hWnd, out RECT rect))
                    {
                        if (rect.Width < 200 || rect.Height < 150)
                        {
                            return true;
                        }
                    }

                    var sbTitle = new StringBuilder(512);
                    GetWindowText(hWnd, sbTitle, sbTitle.Capacity);
                    string windowTitle = sbTitle.ToString().Trim();

                    int idx = list.Count;
                    Match match = Regex.Match(windowTitle, @"-(\d+)");
                    if (match.Success && int.TryParse(match.Groups[1].Value, out int parsedIdx))
                    {
                        idx = parsedIdx;
                    }

                    string name = string.IsNullOrWhiteSpace(windowTitle) ? $"MuMu-{idx}" : windowTitle;
                    list.Add((idx, name, hWnd));
                    seenHwnds.Add(hWnd);

                    return true;
                }

                if (hDesktop != IntPtr.Zero)
                {
                    EnumDesktopWindows(hDesktop, EnumProc, IntPtr.Zero);
                }
                else
                {
                    EnumWindows(EnumProc, IntPtr.Zero);
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogWarn($"FindWindowsByEnumDesktop error: {ex.Message}");
            }
            finally
            {
                if (hDesktop != IntPtr.Zero)
                {
                    try
                    {
                        CloseDesktop(hDesktop);
                    }
                    catch
                    {
                    }
                }
            }

            return list;
        }

        private static string? RunMuMuCli(string args, int timeoutMs = 2500)
        {
            string? cli = AdbResolver.FindMuMuCliPath();
            if (string.IsNullOrEmpty(cli) || !File.Exists(cli))
            {
                return null;
            }

            try
            {
                var psi = new ProcessStartInfo(cli, args)
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using var proc = Process.Start(psi);
                if (proc == null) return null;

                var sb = new StringBuilder();
                proc.OutputDataReceived += (_, e) =>
                {
                    if (e.Data != null) sb.AppendLine(e.Data);
                };

                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();

                if (!proc.WaitForExit(timeoutMs))
                {
                    try { proc.Kill(); } catch { }
                    return null;
                }

                return sb.ToString();
            }
            catch (Exception ex)
            {
                AppLogger.LogWarn($"RunMuMuCli failed: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Thực hiện tự động sắp xếp các cửa sổ MuMu Player đang hoạt động trên màn hình chính/làm việc.
        /// </summary>
        public static string ArrangeActiveMuMuWindows()
        {
            try
            {
                RECT workArea = new RECT();
                bool gotWorkArea = SystemParametersInfo(SPI_GETWORKAREA, 0, ref workArea, 0);

                int screenWidth;
                int screenHeight;
                int screenLeft;
                int screenTop;

                if (gotWorkArea && workArea.Width > 0 && workArea.Height > 0)
                {
                    screenWidth = workArea.Width;
                    screenHeight = workArea.Height;
                    screenLeft = workArea.Left;
                    screenTop = workArea.Top;
                }
                else
                {
                    screenWidth = (int)System.Windows.SystemParameters.WorkArea.Width;
                    screenHeight = (int)System.Windows.SystemParameters.WorkArea.Height;
                    screenLeft = (int)System.Windows.SystemParameters.WorkArea.Left;
                    screenTop = (int)System.Windows.SystemParameters.WorkArea.Top;
                }

                var activeWindows = GetActiveMuMuWindows();
                if (activeWindows == null || activeWindows.Count == 0)
                {
                    string notFound = "Không tìm thấy giả lập MuMu nào đang chạy";
                    AppLogger.LogWarn(notFound);
                    return notFound;
                }

                var placements = CalculateLayout(
                    activeWindows.Count,
                    screenWidth,
                    screenHeight,
                    screenLeft,
                    screenTop,
                    out bool isPhoneRemote,
                    out int columns);

                for (int i = 0; i < activeWindows.Count && i < placements.Count; i++)
                {
                    var win = activeWindows[i];
                    var p = placements[i];

                    ShowWindow(win.Hwnd, SW_RESTORE);
                    SetWindowPos(win.Hwnd, IntPtr.Zero, p.X, p.Y, p.Width, p.Height, SWP_FLAGS);
                }

                string result = $"Đã xếp {activeWindows.Count} cửa sổ MuMu ({columns} cột, remote điện thoại: {(isPhoneRemote ? "Có" : "Không")}).";
                AppLogger.LogInfo(result);
                return result;
            }
            catch (Exception ex)
            {
                string err = $"Lỗi khi sắp xếp cửa sổ MuMu: {ex.Message}";
                AppLogger.LogError(err, ex);
                return err;
            }
        }
    }
}
