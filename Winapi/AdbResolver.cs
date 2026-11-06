using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using AdvancedSharpAdbClient;
using Newtonsoft.Json.Linq;

namespace Hautoo.Winapi
{
    public class MuMuInstance
    {
        public int Index { get; set; }
        public string Name { get; set; } = string.Empty;
        public bool IsAndroidStarted { get; set; }
        public bool IsProcessStarted { get; set; }
        public int AdbPort { get; set; }
    }

    public static class AdbResolver
    {
        private static readonly int[] WellKnownEmulatorPorts = new[]
        {
            62001, 62025, 62026, 62027, 62028,              // NoxPlayer
            21503, 21513, 21523                              // MEmu
        };

        private static readonly string[] SearchLocations = new[]
        {
            // MuMu Player
            @"C:\Program Files\Netease\MuMuPlayer\nx_main\adb.exe",
            @"C:\Program Files\Netease\MuMuPlayer-12.0\shell\adb.exe",
            @"D:\Program Files\Netease\MuMuPlayer\nx_main\adb.exe",
            @"D:\Program Files\Netease\MuMuPlayer-12.0\shell\adb.exe",
            @"C:\Program Files\MuMu\emulator\nemu\vmonitor\bin\adb_server.exe",
            @"D:\Program Files\MuMu\emulator\nemu\vmonitor\bin\adb_server.exe",

            // LDPlayer 9 / 4
            @"D:\LDPlayer\LDPlayer9\adb.exe",
            @"C:\LDPlayer\LDPlayer9\adb.exe",
            @"D:\leidian\ldplayer9\adb.exe",
            @"C:\leidian\ldplayer9\adb.exe",
            @"D:\LDPlayer\LDPlayer4.0\adb.exe",
            @"C:\LDPlayer\LDPlayer4.0\adb.exe",

            // NoxPlayer
            @"C:\Program Files\Nox\bin\nox_adb.exe",
            @"C:\Program Files\Nox\bin\adb.exe",
            @"D:\Program Files\Nox\bin\nox_adb.exe",
            @"D:\Program Files\Nox\bin\adb.exe",
            @"C:\Program Files (x86)\Nox\bin\nox_adb.exe",
            @"D:\Program Files (x86)\Nox\bin\nox_adb.exe",

            // BlueStacks
            @"C:\Program Files\BlueStacks_nxt\HD-Adb.exe",
            @"C:\Program Files\BlueStacks\HD-Adb.exe",
            @"D:\Program Files\BlueStacks_nxt\HD-Adb.exe",
            @"D:\Program Files\BlueStacks\HD-Adb.exe",

            // MEmu
            @"C:\Program Files\Microvirt\MEmu\adb.exe",
            @"D:\Program Files\Microvirt\MEmu\adb.exe"
        };

        public static string ResolveAdbPath(string? customPath = null)
        {
            // 1. User configured path
            if (!string.IsNullOrWhiteSpace(customPath) && File.Exists(customPath))
            {
                return customPath;
            }

            // 2. Bundled ADB inside application directory
            string appAdb = Path.Combine(AppContext.BaseDirectory, "adb", "adb.exe");
            if (File.Exists(appAdb))
            {
                return appAdb;
            }

            string appRootAdb = Path.Combine(AppContext.BaseDirectory, "adb.exe");
            if (File.Exists(appRootAdb))
            {
                return appRootAdb;
            }

            string projectAdb = Path.Combine(Directory.GetCurrentDirectory(), "adb", "adb.exe");
            if (File.Exists(projectAdb))
            {
                return projectAdb;
            }

            // 3. Currently running adb process
            try
            {
                var running = Process.GetProcessesByName("adb");
                foreach (var p in running)
                {
                    try
                    {
                        var path = p.MainModule?.FileName;
                        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                        {
                            return path;
                        }
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }

            // 3. Android SDK platform-tools in LocalAppData
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string sdkAdb = Path.Combine(localAppData, @"Android\Sdk\platform-tools\adb.exe");
            if (File.Exists(sdkAdb))
            {
                return sdkAdb;
            }

            // 4. Known emulator paths
            foreach (var candidate in SearchLocations)
            {
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            // 5. System PATH
            string? pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrWhiteSpace(pathEnv))
            {
                foreach (var dir in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    var full = Path.Combine(dir.Trim(), "adb.exe");
                    if (File.Exists(full))
                    {
                        return full;
                    }
                }
            }

            // Fallback default
            return @"D:\LDPlayer\LDPlayer9\adb.exe";
        }

        public static bool EnsureAdbServerRunning(string adbPath)
        {
            if (!File.Exists(adbPath))
            {
                return false;
            }

            try
            {
                var server = AdbServer.Instance;
                var result = server.StartServer(adbPath, restartServerIfNewer: false);
                return result == StartServerResult.Started || result == StartServerResult.AlreadyRunning;
            }
            catch
            {
                try
                {
                    var startInfo = new ProcessStartInfo(adbPath, "start-server")
                    {
                        CreateNoWindow = true,
                        UseShellExecute = false
                    };
                    using var proc = Process.Start(startInfo);
                    proc?.WaitForExit(5000);
                    return true;
                }
                catch
                {
                    return false;
                }
            }
        }

        public static bool IsMuMuRunning()
        {
            try
            {
                return Process.GetProcessesByName("MuMuNxMain").Length > 0 ||
                       Process.GetProcessesByName("MuMuNxDevice").Length > 0 ||
                       Process.GetProcessesByName("NemuPlayer").Length > 0 ||
                       Process.GetProcessesByName("MuMuPlayer").Length > 0;
            }
            catch
            {
                return false;
            }
        }

        public static bool IsNoxRunning()
        {
            try
            {
                return Process.GetProcessesByName("Nox").Length > 0 ||
                       Process.GetProcessesByName("NoxVMHandle").Length > 0;
            }
            catch
            {
                return false;
            }
        }

        public static bool IsLdRunning()
        {
            try
            {
                return Process.GetProcessesByName("dnplayer").Length > 0 ||
                       Process.GetProcessesByName("ldboxheadless").Length > 0;
            }
            catch
            {
                return false;
            }
        }

        public static async Task<List<int>> ScanListeningEmulatorPortsAsync(IEnumerable<int>? excludePorts = null, CancellationToken cancellationToken = default)
        {
            var excludeSet = excludePorts != null ? new HashSet<int>(excludePorts) : new HashSet<int>();
            if (IsMuMuRunning())
            {
                excludeSet.Add(7555);
                for (int p = 16384; p <= 17408; p += 32) excludeSet.Add(p);
                for (int p = 5554; p <= 5650; p++) excludeSet.Add(p);
            }
            var targetPorts = WellKnownEmulatorPorts
                .Where(p => !excludeSet.Contains(p));

            var tasks = targetPorts.Select(async port =>
            {
                try
                {
                    using var client = new TcpClient();
                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    cts.CancelAfter(60);
                    await client.ConnectAsync("127.0.0.1", port, cts.Token);
                    return port;
                }
                catch
                {
                    return 0;
                }
            });

            var results = await Task.WhenAll(tasks);
            return results.Where(p => p > 0).Distinct().ToList();
        }

        private static Dictionary<string, string>? _cachedMuMuNames;
        private static DateTime _lastMuMuCacheTime = DateTime.MinValue;
        private static readonly object _mumuLock = new object();

        public static void InvalidateMuMuCache()
        {
            lock (_mumuLock)
            {
                _lastMuMuCacheTime = DateTime.MinValue;
            }
        }

        public static string? TryResolveMuMuPlayerName(string serial, string? model = null)
        {
            if (string.IsNullOrWhiteSpace(serial)) return null;

            lock (_mumuLock)
            {
                if (_cachedMuMuNames == null || DateTime.UtcNow - _lastMuMuCacheTime > TimeSpan.FromMinutes(2))
                {
                    var loaded = LoadMuMuPlayerNames();
                    if (loaded != null && loaded.Count > 0)
                    {
                        _cachedMuMuNames = loaded;
                        _lastMuMuCacheTime = DateTime.UtcNow;
                    }
                    else if (_cachedMuMuNames == null)
                    {
                        _cachedMuMuNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    }
                }
            }

            var map = _cachedMuMuNames;
            if (map == null || map.Count == 0) return null;

            // 1. Direct serial or endpoint match
            if (map.TryGetValue(serial, out var directName))
            {
                return directName;
            }

            // 2. Port math for 5555 + (2 * index)
            int port = 0;
            if (serial.StartsWith("emulator-", StringComparison.OrdinalIgnoreCase))
            {
                if (int.TryParse(serial.Substring("emulator-".Length), out int cport))
                {
                    port = cport + 1; // adbd port
                }
            }
            else
            {
                int colon = serial.LastIndexOf(':');
                if (colon >= 0)
                {
                    int.TryParse(serial.Substring(colon + 1), out port);
                }
            }

            if (port >= 5555 && port <= 5650)
            {
                int vmIdx = (port - 5555) / 2;
                if (map.TryGetValue($"idx:{vmIdx}", out var nameByIdx))
                {
                    return nameByIdx;
                }
            }

            if (port >= 16384 && port <= 17408 && (port - 16384) % 32 == 0)
            {
                int vmIdx = (port - 16384) / 32;
                if (map.TryGetValue($"idx:{vmIdx}", out var nameByIdx))
                {
                    return nameByIdx;
                }
            }

            // 3. Match by phone model / MIIT if known
            if (!string.IsNullOrWhiteSpace(model) && map.TryGetValue($"miit:{model.Trim()}", out var nameByModel))
            {
                return nameByModel;
            }

            return null;
        }

        public static string? TryResolveMuMuEndpoint(string? serial, string? name = null)
        {
            if (string.IsNullOrWhiteSpace(serial) && string.IsNullOrWhiteSpace(name)) return null;

            lock (_mumuLock)
            {
                if (_cachedMuMuNames == null || DateTime.UtcNow - _lastMuMuCacheTime > TimeSpan.FromMinutes(2))
                {
                    var loaded = LoadMuMuPlayerNames();
                    if (loaded != null && loaded.Count > 0)
                    {
                        _cachedMuMuNames = loaded;
                        _lastMuMuCacheTime = DateTime.UtcNow;
                    }
                    else if (_cachedMuMuNames == null)
                    {
                        _cachedMuMuNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    }
                }
            }

            var map = _cachedMuMuNames;
            if (map == null || map.Count == 0) return null;

            if (!string.IsNullOrWhiteSpace(serial) && serial.StartsWith("emulator-", StringComparison.OrdinalIgnoreCase))
            {
                if (int.TryParse(serial.Substring("emulator-".Length), out int cport))
                {
                    int vmIdx = (cport + 1 - 5555) / 2;
                    if (map.TryGetValue($"port_by_idx:{vmIdx}", out var port))
                    {
                        return $"127.0.0.1:{port}";
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(name) && map.TryGetValue($"port_by_name:{name}", out var portByName))
            {
                return $"127.0.0.1:{portByName}";
            }

            return null;
        }

        public static int TryResolveMuMuPort(string? serial, string? name = null)
        {
            string? ep = TryResolveMuMuEndpoint(serial, name);
            if (!string.IsNullOrEmpty(ep))
            {
                int colon = ep.LastIndexOf(':');
                if (colon >= 0 && int.TryParse(ep.Substring(colon + 1), out int p))
                {
                    return p;
                }
            }
            return 0;
        }

        private static string? ExecuteProcessWithTimeout(string fileName, string arguments, int timeoutMs = 2000)
        {
            if (string.IsNullOrEmpty(fileName) || !File.Exists(fileName)) return null;

            try
            {
                var psi = new ProcessStartInfo(fileName, arguments)
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using var proc = Process.Start(psi);
                if (proc == null) return null;

                var outputTask = proc.StandardOutput.ReadToEndAsync();
                var errorTask = proc.StandardError.ReadToEndAsync();

                if (!proc.WaitForExit(timeoutMs))
                {
                    try { proc.Kill(entireProcessTree: true); } catch { }
                    return null;
                }

                Task.WaitAll(new[] { outputTask, errorTask }, 500);
                return outputTask.IsCompletedSuccessfully ? outputTask.Result : null;
            }
            catch (Exception ex)
            {
                Hauto.Core.AppLogger.LogWarn($"ExecuteProcessWithTimeout failed: {ex.Message}");
                return null;
            }
        }

        private static Dictionary<string, string> LoadMuMuPlayerNames()
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                // Method 1: mumu-cli.exe info -v all
                string? cliPath = FindMuMuCliPath();
                if (!string.IsNullOrEmpty(cliPath) && File.Exists(cliPath))
                {
                    string? output = ExecuteProcessWithTimeout(cliPath, "info -v all", 2000);
                    if (!string.IsNullOrWhiteSpace(output) && output.TrimStart().StartsWith("{"))
                    {
                        var jObj = JObject.Parse(output);
                            foreach (var prop in jObj.Properties())
                            {
                                string vmIdx = prop.Name;
                                if (prop.Value is JObject item)
                                {
                                    string? name = item["name"]?.ToString();
                                    string? adbPort = item["adb_port"]?.ToString();
                                    if (int.TryParse(vmIdx, out int idxVal))
                                    {
                                        if (string.IsNullOrWhiteSpace(adbPort) || adbPort == "0")
                                        {
                                            int staticPort = GetMuMuStaticAdbPort(idxVal);
                                            if (staticPort > 0) adbPort = staticPort.ToString();
                                        }
                                    }

                                if (!string.IsNullOrWhiteSpace(name))
                                {
                                    result[$"idx:{vmIdx}"] = name;
                                    if (int.TryParse(vmIdx, out int vIdx))
                                    {
                                        result[$"emulator-{5554 + (vIdx * 2)}"] = name;
                                    }

                                    if (!string.IsNullOrWhiteSpace(adbPort))
                                    {
                                        result[$"127.0.0.1:{adbPort}"] = name;
                                        result[$"localhost:{adbPort}"] = name;
                                        result[$"port_by_idx:{vmIdx}"] = adbPort;
                                        result[$"port_by_name:{name}"] = adbPort;
                                    }
                                }
                            }
                        }

                        if (result.Count > 0)
                        {
                            return result;
                        }
                    }
                }
            }
            catch
            {
            }

            try
            {
                // Method 2: Direct file scan in vms folder
                string? vmsDir = FindMuMuVmsDirectory();
                if (!string.IsNullOrEmpty(vmsDir) && Directory.Exists(vmsDir))
                {
                    foreach (var dir in Directory.GetDirectories(vmsDir))
                    {
                        string dirName = Path.GetFileName(dir);
                        int dash = dirName.LastIndexOf('-');
                        string vmIdx = dash >= 0 ? dirName.Substring(dash + 1) : string.Empty;

                        string extraCfg = Path.Combine(dir, "configs", "extra_config.json");
                        string? name = null;
                        if (File.Exists(extraCfg))
                        {
                            try
                            {
                                var j = JObject.Parse(File.ReadAllText(extraCfg));
                                name = j["playerName"]?.ToString();
                            }
                            catch { }
                        }

                        if (!string.IsNullOrWhiteSpace(name))
                        {
                            if (!string.IsNullOrEmpty(vmIdx))
                            {
                                result[$"idx:{vmIdx}"] = name;
                            }

                            string vmCfg = Path.Combine(dir, "configs", "vm_config.json");
                            if (File.Exists(vmCfg))
                            {
                                try
                                {
                                    var j = JObject.Parse(File.ReadAllText(vmCfg));
                                    var port = j["vm"]?["nat"]?["port_forward"]?["adb"]?["host_port"]?.ToString();
                                    if (!string.IsNullOrWhiteSpace(port))
                                    {
                                        result[$"127.0.0.1:{port}"] = name;
                                        if (!string.IsNullOrEmpty(vmIdx))
                                        {
                                            result[$"port_by_idx:{vmIdx}"] = port;
                                        }
                                        result[$"port_by_name:{name}"] = port;
                                    }
                                    var miit = j["vm"]?["phone"]?["miit"]?.ToString();
                                    if (!string.IsNullOrWhiteSpace(miit))
                                    {
                                        result[$"miit:{miit}"] = name;
                                    }
                                }
                                catch { }
                            }
                        }
                    }
                }
            }
            catch
            {
            }

            return result;
        }

        public static string? FindMuMuCliPath()
        {
            var candidates = new[]
            {
                @"C:\Program Files\Netease\MuMuPlayer\nx_main\mumu-cli.exe",
                @"C:\Program Files\Netease\MuMuPlayer-12.0\nx_main\mumu-cli.exe",
                @"D:\Program Files\Netease\MuMuPlayer\nx_main\mumu-cli.exe",
                @"D:\Program Files\Netease\MuMuPlayer-12.0\nx_main\mumu-cli.exe"
            };

            foreach (var c in candidates)
            {
                if (File.Exists(c)) return c;
            }

            try
            {
                foreach (var p in Process.GetProcessesByName("MuMuNxMain"))
                {
                    var file = p.MainModule?.FileName;
                    if (!string.IsNullOrEmpty(file))
                    {
                        var dir = Path.GetDirectoryName(file);
                        var cli = Path.Combine(dir ?? string.Empty, "mumu-cli.exe");
                        if (File.Exists(cli)) return cli;
                    }
                }
            }
            catch { }

            return null;
        }

        public static int GetMuMuStaticAdbPort(int vmIndex)
        {
            // MuMu Player standard static ADB port formula: 16384 + (vmIndex * 32)
            // Note: Reading vm_config.json on cloned/inactive VMs is unsafe because MuMu clones retain the source VM's host_port
            return 16384 + (vmIndex * 32);
        }

        public static List<MuMuInstance> GetAllMuMuInstances()
        {
            var list = new List<MuMuInstance>();
            try
            {
                string? cliPath = FindMuMuCliPath();
                if (!string.IsNullOrEmpty(cliPath) && File.Exists(cliPath))
                {
                    string? output = ExecuteProcessWithTimeout(cliPath, "info -v all", 2000);
                    if (!string.IsNullOrWhiteSpace(output) && output.TrimStart().StartsWith("{"))
                    {
                        var jObj = JObject.Parse(output);
                        foreach (var prop in jObj.Properties())
                        {
                            if (int.TryParse(prop.Name, out int vmIdx) && prop.Value is JObject item)
                            {
                                string name = item["name"]?.ToString() ?? $"MuMu-{vmIdx}";
                                bool isStarted = item["is_android_started"]?.ToObject<bool>() ?? false;
                                bool isProc = item["is_process_started"]?.ToObject<bool>() ?? false;
                                int port = 0;
                                if (item["adb_port"] != null)
                                {
                                    int.TryParse(item["adb_port"]?.ToString(), out port);
                                }
                                if (port == 0)
                                {
                                    port = GetMuMuStaticAdbPort(vmIdx);
                                }

                                list.Add(new MuMuInstance
                                {
                                    Index = vmIdx,
                                    Name = name,
                                    IsAndroidStarted = isStarted,
                                    IsProcessStarted = isProc,
                                    AdbPort = port
                                });
                            }
                        }

                        if (list.Count > 0)
                        {
                            lock (_mumuLock)
                            {
                                var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                                foreach (var inst in list)
                                {
                                    string vmIdxStr = inst.Index.ToString();
                                    string name = inst.Name;
                                    string adbPortStr = inst.AdbPort.ToString();
                                    map[$"idx:{vmIdxStr}"] = name;
                                    map[$"emulator-{5554 + (inst.Index * 2)}"] = name;
                                    if (inst.AdbPort > 0)
                                    {
                                        map[$"127.0.0.1:{adbPortStr}"] = name;
                                        map[$"localhost:{adbPortStr}"] = name;
                                        map[$"port_by_idx:{vmIdxStr}"] = adbPortStr;
                                        map[$"port_by_name:{name}"] = adbPortStr;
                                    }
                                }
                                _cachedMuMuNames = map;
                                _lastMuMuCacheTime = DateTime.UtcNow;
                            }
                            return list.OrderBy(x => x.Index).ToList();
                        }
                    }
                }
            }
            catch
            {
            }

            // Fallback: Scan vms directory if CLI failed or returned empty
            try
            {
                string? vmsDir = FindMuMuVmsDirectory();
                if (!string.IsNullOrEmpty(vmsDir) && Directory.Exists(vmsDir))
                {
                    foreach (var dir in Directory.GetDirectories(vmsDir))
                    {
                        string dirName = Path.GetFileName(dir);
                        int dash = dirName.LastIndexOf('-');
                        if (dash >= 0 && int.TryParse(dirName.Substring(dash + 1), out int vmIdx))
                        {
                            string extraCfg = Path.Combine(dir, "configs", "extra_config.json");
                            string name = $"MuMu-{vmIdx}";
                            if (File.Exists(extraCfg))
                            {
                                try
                                {
                                    var j = JObject.Parse(File.ReadAllText(extraCfg));
                                    var n = j["playerName"]?.ToString();
                                    if (!string.IsNullOrWhiteSpace(n)) name = n;
                                }
                                catch { }
                            }

                            int port = 0;
                            string vmCfg = Path.Combine(dir, "configs", "vm_config.json");
                            if (File.Exists(vmCfg))
                            {
                                try
                                {
                                    var j = JObject.Parse(File.ReadAllText(vmCfg));
                                    var pStr = j["vm"]?["nat"]?["port_forward"]?["adb"]?["host_port"]?.ToString();
                                    if (!string.IsNullOrWhiteSpace(pStr)) int.TryParse(pStr, out port);
                                }
                                catch { }
                            }

                            list.Add(new MuMuInstance
                            {
                                Index = vmIdx,
                                Name = name,
                                IsAndroidStarted = false,
                                IsProcessStarted = false,
                                AdbPort = port
                            });
                        }
                    }
                }
            }
            catch
            {
            }

            return list.OrderBy(x => x.Index).ToList();
        }

        public static bool LaunchMuMuPlayer(int vmIndex)
        {
            string? cli = FindMuMuCliPath();
            if (string.IsNullOrEmpty(cli) || !File.Exists(cli)) return false;
            try
            {
                var psi = new ProcessStartInfo(cli, $"control -v {vmIndex} launch")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                Process.Start(psi);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool ShowMuMuPlayerWindow(int vmIndex)
        {
            string? cli = FindMuMuCliPath();
            if (string.IsNullOrEmpty(cli) || !File.Exists(cli)) return false;
            try
            {
                var psi = new ProcessStartInfo(cli, $"control -v {vmIndex} show_window")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                Process.Start(psi);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string? FindMuMuVmsDirectory()
        {
            var candidates = new[]
            {
                @"C:\Program Files\Netease\MuMuPlayer\vms",
                @"C:\Program Files\Netease\MuMuPlayer-12.0\vms",
                @"D:\Program Files\Netease\MuMuPlayer\vms",
                @"D:\Program Files\Netease\MuMuPlayer-12.0\vms"
            };

            foreach (var c in candidates)
            {
                if (Directory.Exists(c)) return c;
            }

            return null;
        }

        public static bool IsIgnoredDevice(string? serial)
        {
            return false;
        }

        public static (string DeviceType, string DisplayName, bool IsEmulator) ClassifyDevice(DeviceData device)
        {
            string serial = device.Serial ?? string.Empty;
            string model = !string.IsNullOrWhiteSpace(device.Model)
                ? device.Model.Replace('_', ' ')
                : string.Empty;

            // 1. If MuMu is running, resolve player name first (e.g. E7, E7-1, E7-2)
            if (IsMuMuRunning())
            {
                string? mumuName = TryResolveMuMuPlayerName(serial, model);
                if (!string.IsNullOrEmpty(mumuName))
                {
                    return ("MuMu Player", mumuName, true);
                }
            }

            if (serial.StartsWith("127.0.0.1:", StringComparison.OrdinalIgnoreCase) ||
                serial.StartsWith("localhost:", StringComparison.OrdinalIgnoreCase))
            {
                int port = 0;
                int colon = serial.LastIndexOf(':');
                if (colon > 0)
                {
                    int.TryParse(serial.Substring(colon + 1), out port);
                }

                string type;
                if (port == 7555 || (port >= 16384 && port <= 17408))
                {
                    type = "MuMu Player";
                }
                else if (port == 62001 || (port >= 62025 && port <= 62040))
                {
                    type = "NoxPlayer";
                }
                else if (port >= 21503 && port <= 21540)
                {
                    type = "MEmu";
                }
                else if (port >= 5555 && port <= 5590)
                {
                    if (IsMuMuRunning())
                    {
                        type = "MuMu Player";
                    }
                    else
                    {
                        type = (!string.IsNullOrWhiteSpace(device.Product) && device.Product.Contains("ld", StringComparison.OrdinalIgnoreCase))
                            ? "LDPlayer"
                            : "LDPlayer / BlueStacks";
                    }
                }
                else
                {
                    type = "Emulator";
                }

                string name = !string.IsNullOrEmpty(model) ? $"{model} ({serial})" : $"{type} ({serial})";
                return (type, name, true);
            }

            if (serial.StartsWith("emulator-", StringComparison.OrdinalIgnoreCase))
            {
                string emuType = IsMuMuRunning() ? "MuMu Player" : (IsNoxRunning() ? "NoxPlayer" : (IsLdRunning() ? "LDPlayer" : "Android Emulator"));
                string name = !string.IsNullOrEmpty(model) ? $"{model} ({serial})" : $"{emuType} ({serial})";
                return (emuType, name, true);
            }

            if (serial.Contains('.') && serial.Contains(':'))
            {
                string name = !string.IsNullOrEmpty(model) ? $"{model} ({serial})" : $"WiFi Device ({serial})";
                return ("WiFi Device", name, false);
            }

            // Standard USB connection
            string usbName = !string.IsNullOrEmpty(model) ? $"{model} (USB)" : $"Real Device ({serial})";
            return ("Real Device (USB)", usbName, false);
        }
    }
}
