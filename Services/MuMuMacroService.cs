using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Hauto.Core;
using Hauto.Model;

namespace Hauto.Services
{
    public sealed class MuMuMacroAction
    {
        public int TimingMs { get; set; }
        public string Type { get; set; } = string.Empty;
        public string Data { get; set; } = string.Empty;
        public double NormX { get; set; }
        public double NormY { get; set; }
        public bool HasPoint { get; set; }
    }

    public sealed class MuMuMacro
    {
        public string Name { get; set; } = string.Empty;
        public string FilePath { get; set; } = string.Empty;
        public List<MuMuMacroAction> Actions { get; set; } = new();
        public int TotalDurationMs => Actions.Sum(a => a.TimingMs);
    }

    public sealed class MuMuMacroService
    {
        private static readonly Regex RelativePointRegex = new(
            @"press_rel:\s*\(\s*([0-9]*\.?[0-9]+)\s*,\s*([0-9]*\.?[0-9]+)\s*\)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex TouchRelRegex = new(
            @"(?:down_rel|move_rel|press_rel):\s*\(\s*([0-9]*\.?[0-9]+)\s*,\s*([0-9]*\.?[0-9]+)\s*\)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private readonly ConcurrentDictionary<string, MuMuMacro> _macroCache = new(StringComparer.OrdinalIgnoreCase);

        public static MuMuMacroService Instance { get; } = new();

        public static string[] GetCandidateMacroDirectories()
        {
            var list = new List<string>();

            // 1. MuMu Global default gameScript directory
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (!string.IsNullOrEmpty(appData))
            {
                list.Add(Path.Combine(appData, @"Netease\MuMuPlayerGlobal\data\gameScript"));
                list.Add(Path.Combine(appData, @"Netease\MuMuPlayer\data\gameScript"));
                list.Add(Path.Combine(appData, @"Netease\MuMuPlayer-12.0\data\gameScript"));
            }

            // 2. Project local macro directory
            list.Add(Path.Combine(AppContext.BaseDirectory, "Macros"));
            list.Add(Path.Combine(AppContext.BaseDirectory, "Workflows", "Macros"));
            list.Add(Path.Combine(Directory.GetCurrentDirectory(), "Macros"));
            list.Add(Path.Combine(Directory.GetCurrentDirectory(), "Workflows", "Macros"));

            return list.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        public IReadOnlyList<string> GetAvailableMacroNames()
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var dir in GetCandidateMacroDirectories())
            {
                try
                {
                    foreach (var file in Directory.EnumerateFiles(dir, "*.mmor", SearchOption.TopDirectoryOnly))
                    {
                        names.Add(Path.GetFileNameWithoutExtension(file));
                    }
                }
                catch
                {
                }
            }
            return names.OrderBy(n => n).ToList();
        }

        public MuMuMacro? LoadMacro(string macroName)
        {
            if (string.IsNullOrWhiteSpace(macroName)) return null;

            string cleanName = macroName.Trim();
            if (cleanName.EndsWith(".mmor", StringComparison.OrdinalIgnoreCase))
            {
                cleanName = Path.GetFileNameWithoutExtension(cleanName);
            }

            if (_macroCache.TryGetValue(cleanName, out var cached))
            {
                return cached;
            }

            string? foundFile = null;

            // Direct path check
            if (File.Exists(macroName))
            {
                foundFile = macroName;
            }
            else
            {
                string targetFileName = cleanName + ".mmor";
                foreach (var dir in GetCandidateMacroDirectories())
                {
                    string candidate = Path.Combine(dir, targetFileName);
                    if (File.Exists(candidate))
                    {
                        foundFile = candidate;
                        break;
                    }
                }
            }

            if (foundFile == null)
            {
                AppLogger.LogWarn($"MuMu macro '{macroName}' not found in any candidate directory.");
                return null;
            }

            try
            {
                string jsonText = File.ReadAllText(foundFile);
                var jObj = JObject.Parse(jsonText);
                var actionsArray = jObj["actions"] as JArray;
                if (actionsArray == null) return null;

                var macro = new MuMuMacro
                {
                    Name = cleanName,
                    FilePath = foundFile
                };

                foreach (var item in actionsArray)
                {
                    int timing = item["timing"]?.Value<int>() ?? 0;
                    string type = item["type"]?.Value<string>() ?? string.Empty;
                    string data = item["data"]?.Value<string>() ?? string.Empty;

                    var action = new MuMuMacroAction
                    {
                        TimingMs = timing,
                        Type = type,
                        Data = data
                    };

                    var match = TouchRelRegex.Match(data);
                    if (match.Success &&
                        double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double nx) &&
                        double.TryParse(match.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double ny))
                    {
                        action.NormX = nx;
                        action.NormY = ny;
                        action.HasPoint = true;
                    }

                    macro.Actions.Add(action);
                }

                _macroCache[cleanName] = macro;
                AppLogger.LogInfo($"Loaded MuMu macro '{cleanName}' ({macro.Actions.Count} actions, ~{macro.TotalDurationMs}ms)");
                return macro;
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"Failed to parse MuMu macro '{foundFile}'", ex);
                return null;
            }
        }

        internal static (int Width, int Height) ParseScreenDimensions(string wmOutput, int defaultWidth = 1600, int defaultHeight = 900)
        {
            if (string.IsNullOrWhiteSpace(wmOutput))
            {
                return (defaultWidth, defaultHeight);
            }

            var overrideMatch = Regex.Match(wmOutput, @"Override size:\s*(\d+)x(\d+)", RegexOptions.IgnoreCase);
            var physicalMatch = Regex.Match(wmOutput, @"Physical size:\s*(\d+)x(\d+)", RegexOptions.IgnoreCase);
            var match = overrideMatch.Success ? overrideMatch : physicalMatch;
            if (match.Success &&
                int.TryParse(match.Groups[1].Value, out int width) &&
                int.TryParse(match.Groups[2].Value, out int height) &&
                width > 0 && height > 0)
            {
                return (width, height);
            }
            return (defaultWidth, defaultHeight);
        }

        internal static async Task<bool> ReplayMacroActionsAsync(
            MuMuMacro macro,
            int screenWidth,
            int screenHeight,
            double speed,
            bool humanJitter,
            int defaultJitter,
            Func<Point, Task> tapAction,
            Func<Point, Point, long, Task>? swipeAction,
            CancellationToken cancellationToken)
        {
            if (macro == null || macro.Actions.Count == 0)
            {
                return true;
            }

            if (speed <= 0.05) speed = 1.0;
            double timingMultiplier = 1.0 / speed;

            for (int i = 0; i < macro.Actions.Count; i++)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return false;
                }

                var action = macro.Actions[i];

                // Bỏ qua "move_rel" và "up_rel" đứng lẻ
                if (string.Equals(action.Type, "move_rel", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(action.Type, "up_rel", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (string.Equals(action.Type, "down_rel", StringComparison.OrdinalIgnoreCase))
                {
                    // Kiểm tra xem các bước kế tiếp có "move_rel" kết thúc bởi "up_rel" không
                    int j = i + 1;
                    bool hasMove = false;
                    int lastPointIndex = i;
                    long durationMs = 0;

                    while (j < macro.Actions.Count)
                    {
                        var nextAct = macro.Actions[j];
                        if (string.Equals(nextAct.Type, "move_rel", StringComparison.OrdinalIgnoreCase))
                        {
                            hasMove = true;
                            if (nextAct.HasPoint)
                            {
                                lastPointIndex = j;
                            }
                            durationMs += (long)Math.Round(nextAct.TimingMs * timingMultiplier);
                            j++;
                        }
                        else if (string.Equals(nextAct.Type, "up_rel", StringComparison.OrdinalIgnoreCase))
                        {
                            if (nextAct.HasPoint)
                            {
                                lastPointIndex = j;
                            }
                            durationMs += (long)Math.Round(nextAct.TimingMs * timingMultiplier);
                            break;
                        }
                        else
                        {
                            break;
                        }
                    }

                    bool isGesture = hasMove && j < macro.Actions.Count && string.Equals(macro.Actions[j].Type, "up_rel", StringComparison.OrdinalIgnoreCase);
                    if (isGesture)
                    {
                        int x1 = (int)Math.Round(action.NormX * screenWidth);
                        int y1 = (int)Math.Round(action.NormY * screenHeight);

                        var endAct = macro.Actions[lastPointIndex];
                        int x2 = (int)Math.Round(endAct.NormX * screenWidth);
                        int y2 = (int)Math.Round(endAct.NormY * screenHeight);

                        if (humanJitter && defaultJitter > 0)
                        {
                            x1 += Random.Shared.Next(-defaultJitter, defaultJitter + 1);
                            y1 += Random.Shared.Next(-defaultJitter, defaultJitter + 1);
                            x2 += Random.Shared.Next(-defaultJitter, defaultJitter + 1);
                            y2 += Random.Shared.Next(-defaultJitter, defaultJitter + 1);
                        }

                        x1 = Math.Clamp(x1, 0, screenWidth - 1);
                        y1 = Math.Clamp(y1, 0, screenHeight - 1);
                        x2 = Math.Clamp(x2, 0, screenWidth - 1);
                        y2 = Math.Clamp(y2, 0, screenHeight - 1);

                        double distance = Math.Sqrt(Math.Pow(x2 - x1, 2) + Math.Pow(y2 - y1, 2));
                        if (distance > 10)
                        {
                            if (action.TimingMs > 0)
                            {
                                int delayMs = (int)Math.Round(action.TimingMs * timingMultiplier);
                                if (delayMs > 0)
                                {
                                    await Task.Delay(delayMs, cancellationToken);
                                }
                            }

                            if (cancellationToken.IsCancellationRequested)
                            {
                                return false;
                            }

                            if (swipeAction != null)
                            {
                                await swipeAction(new Point(x1, y1), new Point(x2, y2), Math.Max(100, durationMs));
                            }

                            // Nhảy index i qua cụm gesture đó
                            i = j;
                            continue;
                        }
                    }

                    // Nếu chỉ là "down_rel" đơn lẻ (tap) hoặc khoảng cách <= 10px:
                    if (action.TimingMs > 0)
                    {
                        int delayMs = (int)Math.Round(action.TimingMs * timingMultiplier);
                        if (delayMs > 0)
                        {
                            await Task.Delay(delayMs, cancellationToken);
                        }
                    }

                    if (cancellationToken.IsCancellationRequested)
                    {
                        return false;
                    }

                    int tapX = (int)Math.Round(action.NormX * screenWidth);
                    int tapY = (int)Math.Round(action.NormY * screenHeight);

                    if (humanJitter && defaultJitter > 0)
                    {
                        tapX += Random.Shared.Next(-defaultJitter, defaultJitter + 1);
                        tapY += Random.Shared.Next(-defaultJitter, defaultJitter + 1);
                    }

                    tapX = Math.Clamp(tapX, 0, screenWidth - 1);
                    tapY = Math.Clamp(tapY, 0, screenHeight - 1);

                    await tapAction(new Point(tapX, tapY));
                    continue;
                }

                if (action.HasPoint)
                {
                    if (action.TimingMs > 0)
                    {
                        int delayMs = (int)Math.Round(action.TimingMs * timingMultiplier);
                        if (delayMs > 0)
                        {
                            await Task.Delay(delayMs, cancellationToken);
                        }
                    }

                    if (cancellationToken.IsCancellationRequested)
                    {
                        return false;
                    }

                    int x = (int)Math.Round(action.NormX * screenWidth);
                    int y = (int)Math.Round(action.NormY * screenHeight);

                    if (humanJitter && defaultJitter > 0)
                    {
                        x += Random.Shared.Next(-defaultJitter, defaultJitter + 1);
                        y += Random.Shared.Next(-defaultJitter, defaultJitter + 1);
                    }

                    x = Math.Clamp(x, 0, screenWidth - 1);
                    y = Math.Clamp(y, 0, screenHeight - 1);

                    await tapAction(new Point(x, y));
                }
            }

            return true;
        }

        public async Task<bool> ReplayMacroAsync(
            ProfileDetail profile,
            string macroName,
            double speed = 1.0,
            bool humanJitter = true,
            int defaultJitter = 3,
            CancellationToken cancellationToken = default)
        {
            if (profile == null || profile.Client == null || profile.Device == null)
            {
                return false;
            }

            var macro = LoadMacro(macroName);
            if (macro == null || macro.Actions.Count == 0)
            {
                profile.Status = $"Macro '{macroName}' not found";
                return false;
            }

            // Get device screen dimensions (respect override size and actual orientation)
            int screenWidth = 1600;
            int screenHeight = 900;
            try
            {
                var receiver = new AdvancedSharpAdbClient.ConsoleOutputReceiver();
                await profile.Client.ExecuteRemoteCommandAsync("wm size", profile.Device, receiver, cancellationToken);
                (screenWidth, screenHeight) = ParseScreenDimensions(receiver.ToString(), screenWidth, screenHeight);
            }
            catch
            {
            }

            profile.Status = $"Replaying MuMu macro: {macro.Name} ({speed:0.##}x)...";

            bool success = await ReplayMacroActionsAsync(
                macro,
                screenWidth,
                screenHeight,
                speed,
                humanJitter,
                defaultJitter,
                tapAction: pt =>
                {
                    profile.Client.Click(profile.Device, pt);
                    return Task.CompletedTask;
                },
                swipeAction: (p1, p2, dur) =>
                {
                    profile.Client.Swipe(profile.Device, p1.X, p1.Y, p2.X, p2.Y, dur);
                    return Task.CompletedTask;
                },
                cancellationToken: cancellationToken);

            if (success)
            {
                profile.Status = $"Finished macro {macro.Name}";
            }
            return success;
        }

        public static bool RunMuMuMacroNative(int vmIndex, string macroName)
        {
            string? cli = Hautoo.Winapi.AdbResolver.FindMuMuCliPath();
            if (string.IsNullOrEmpty(cli) || !File.Exists(cli)) return false;
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo(cli, $"control -v {vmIndex} script -play \"{macroName}\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                System.Diagnostics.Process.Start(psi);
                return true;
            }
            catch (Exception ex)
            {
                AppLogger.LogWarn($"RunMuMuMacroNative error: {ex.Message}");
                return false;
            }
        }
    }
}
