using Auto_LDPlayer;

using AdvancedSharpAdbClient;

using Emgu.CV;

using Emgu.CV.CvEnum;

using Hautoo.Winapi;

using Hauto.Core;

using Hauto.Model;

using Hauto.Services;

using Hauto.Workflow;

using Newtonsoft.Json;

using System;

using System.Collections.Concurrent;

using System.Collections.Generic;

using System.Collections.ObjectModel;

using System.ComponentModel;

using System.Diagnostics;

using System.Drawing;

using System.IO;

using System.Linq;

using System.Threading;

using System.Threading.Tasks;

using System.Windows;

using System.Windows.Input;

using System.Windows.Media.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Data;



namespace Hauto.ViewModel

{

    public class MainViewModel : BaseViewModel, IDisposable

    {

        private const string DefaultLdConsolePath = @"D:\LDPlayer\LDPlayer9\ldconsole.exe";

        private const string DefaultAdbPath = @"D:\LDPlayer\LDPlayer9\adb.exe";

        private const string FallbackLdConsolePath = @"C:\LDPlayer\LDPlayer9\ldconsole.exe";

        private const string FallbackAdbPath = @"C:\LDPlayer\LDPlayer9\adb.exe";



        private Screenshot? _subWindow;



                private string _SystemCpuText = "0.0%";
        public string SystemCpuText
        {
            get => _SystemCpuText;
            set { _SystemCpuText = value; OnPropertyChanged(); }
        }

        private string _SystemRamText = "0 / 0 GB (0%)";
        public string SystemRamText
        {
            get => _SystemRamText;
            set { _SystemRamText = value; OnPropertyChanged(); }
        }

        private string _SystemRamDetail = string.Empty;
        public string SystemRamDetail
        {
            get => _SystemRamDetail;
            set { _SystemRamDetail = value; OnPropertyChanged(); }
        }

        private double _SystemCpuPercent = 0;
        public double SystemCpuPercent
        {
            get => _SystemCpuPercent;
            set { _SystemCpuPercent = value; OnPropertyChanged(); }
        }

        public string SystemRamPercentText => $"{_SystemRamPercent}%";

        private double _SystemRamPercent = 0;
        public double SystemRamPercent
        {
            get => _SystemRamPercent;
            set
            {
                _SystemRamPercent = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(SystemRamPercentText));
            }
        }


        private SettingData _settingData = new();

        public bool IsIgnoredDevice(string? serial)
        {
            if (string.IsNullOrWhiteSpace(serial)) return false;
            if (Hautoo.Winapi.AdbResolver.IsIgnoredDevice(serial)) return true;

            if (!string.IsNullOrWhiteSpace(SettingData?.IgnoredDevices))
            {
                var tokens = SettingData.IgnoredDevices.Split(new[] { ',', ';', ' ', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (var t in tokens)
                {
                    if (serial.Contains(t.Trim(), StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }

            return false;
        }

        private bool _isAllSelected;
        public bool IsAllSelected
        {
            get => _isAllSelected;
            set
            {
                if (_isAllSelected != value)
                {
                    _isAllSelected = value;
                    OnPropertyChanged();
                    foreach (var p in Profiles)
                    {
                        p.IsSelected = value;
                    }
                }
            }
        }


        public SettingData SettingData

        {

            get => _settingData;

            set

            {

                _settingData = value ?? new SettingData();

                OnPropertyChanged();

            }

        }



        private ObservableCollection<ProfileDetail> _profiles = new();

        public ObservableCollection<ProfileDetail> Profiles

        {

            get => _profiles;

            set

            {

                if (!ReferenceEquals(_profiles, value))

                {

                    if (_profiles != null)

                    {

                        _profiles.CollectionChanged -= Profiles_CollectionChanged;

                        foreach (var p in _profiles)

                        {

                            p.PropertyChanged -= Profile_PropertyChanged;

                        }

                    }

                    _profiles = value ?? new ObservableCollection<ProfileDetail>();

                    _profiles.CollectionChanged += Profiles_CollectionChanged;

                    foreach (var p in _profiles)

                    {

                        p.PropertyChanged += Profile_PropertyChanged;

                    }

                    OnPropertyChanged();

                    NotifyKpiChanged();

                }

            }

        }



        private void Profiles_CollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)

        {

            if (e.OldItems != null)

            {

                foreach (ProfileDetail p in e.OldItems)

                {

                    p.PropertyChanged -= Profile_PropertyChanged;

                }

            }

            if (e.NewItems != null)

            {

                foreach (ProfileDetail p in e.NewItems)

                {

                    p.PropertyChanged += Profile_PropertyChanged;

                }

            }

            NotifyKpiChanged();

        }



        private void Profile_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ProfileDetail.Status) ||
                e.PropertyName == nameof(ProfileDetail.CurrentWorkflow))
            {
                NotifyKpiChanged();
            }
        }

        public int TotalCount => Profiles?.Count ?? 0;
        public int RunningCount => Profiles?.Count(p => p.IsRunning) ?? 0;
        public int IdleCount => Profiles?.Count(p => !p.IsRunning && !p.IsError) ?? 0;
        public int ErrorCount => Profiles?.Count(p => p.IsError) ?? 0;

        private int _lastTotalCount = -1;
        private int _lastRunningCount = -1;
        private int _lastIdleCount = -1;
        private int _lastErrorCount = -1;

        public void NotifyKpiChanged()
        {
            int total = TotalCount;
            if (_lastTotalCount != total)
            {
                _lastTotalCount = total;
                OnPropertyChanged(nameof(TotalCount));
            }

            int running = RunningCount;
            if (_lastRunningCount != running)
            {
                _lastRunningCount = running;
                OnPropertyChanged(nameof(RunningCount));
            }

            int idle = IdleCount;
            if (_lastIdleCount != idle)
            {
                _lastIdleCount = idle;
                OnPropertyChanged(nameof(IdleCount));
            }

            int error = ErrorCount;
            if (_lastErrorCount != error)
            {
                _lastErrorCount = error;
                OnPropertyChanged(nameof(ErrorCount));
            }
        }



        private IList<ProfileDetail>? _selectedProfiles;

        public IList<ProfileDetail>? SelectedProfiles

        {

            get => _selectedProfiles;

            set

            {

                _selectedProfiles = value;

                OnPropertyChanged();

            }

        }



        public MainViewModel()
        {
            _profiles.CollectionChanged += Profiles_CollectionChanged;
            FirstLoad();
            LoadCommand();
        }



        private string _currentAdbPath = string.Empty;

        public string CurrentAdbPath

        {

            get => _currentAdbPath;

            set

            {

                _currentAdbPath = value;

                OnPropertyChanged();

            }

        }



        private readonly ObservableCollection<string> _availableWorkflows = new();

        public ObservableCollection<string> AvailableWorkflows => _availableWorkflows;



        private string _selectedWorkflow = "Skip";

        public string SelectedWorkflow

        {

            get => _selectedWorkflow;

            set

            {

                if (string.IsNullOrWhiteSpace(value))

                {

                    return;

                }



                                if (_selectedWorkflow != value)
                {
                    _selectedWorkflow = value;
                    OnPropertyChanged();

                    if (SettingData != null && SettingData.LastWorkflow != value)
                    {
                        SettingData.LastWorkflow = value;
                        Hauto.Services.SettingsService.SaveData(SettingData);
                    }
                }

            }

        }



        public ICommand StartSelectedWorkflow_CMD { get; private set; } = null!;

        public ICommand StartArena_CMD { get; private set; } = null!;

        public ICommand StartSkip_CMD { get; private set; } = null!;

        public ICommand Open_CMD { get; private set; } = null!;

        public ICommand Refresh_CMD { get; private set; } = null!;

        public ICommand StopProfile_CMD { get; private set; } = null!;

        public ICommand Capture_CMD { get; private set; } = null!;

        public ICommand RestartADB_CMD { get; private set; } = null!;

        public ICommand PauseProfile_CMD { get; private set; } = null!;

        public ICommand ResumeProfile_CMD { get; private set; } = null!;

        public ICommand StartProfile_CMD { get; private set; } = null!;

        public ICommand CreateProfile_CMD { get; private set; } = null!;

        public ICommand StopAll_CMD { get; private set; } = null!;
        public ICommand StopSelected_CMD { get; private set; } = null!;

        public ICommand ScanDevices_CMD { get; private set; } = null!;

        public ICommand StartIdle_CMD { get; private set; } = null!;

        public ICommand StopErrors_CMD { get; private set; } = null!;

        public ICommand SetFilter_CMD { get; private set; } = null!;

        public ICommand OpenStudio_CMD { get; private set; } = null!;

        public ICommand ToggleTheme_CMD { get; private set; } = null!;

        public ICommand ApplyTheme_CMD { get; private set; } = null!;

        public ICommand SortByName_CMD { get; private set; } = null!;
        public ICommand SortByStatus_CMD { get; private set; } = null!;
        public ICommand SetGroupPreset_CMD { get; private set; } = null!;
        public ICommand SetGroupCustom_CMD { get; private set; } = null!;
        public ICommand RemoveFromGroup_CMD { get; private set; } = null!;
        public ICommand TestNotification_CMD { get; private set; } = null!;
        public ICommand SelectAllInGroup_CMD { get; private set; } = null!;
        public ICommand UnselectAllInGroup_CMD { get; private set; } = null!;

        private readonly string[] _groupByOptions = new[]
        {
            "Không nhóm",
            "Theo Nhóm (Group)",
            "Theo Loại giả lập",
            "Theo Trạng thái"
        };
        public IEnumerable<string> GroupByOptions => _groupByOptions;

        private string _selectedGroupBy = "Không nhóm";
        public string SelectedGroupBy
        {
            get => _selectedGroupBy;
            set
            {
                if (_selectedGroupBy != value)
                {
                    _selectedGroupBy = value;
                    OnPropertyChanged();
                    if (SettingData != null)
                    {
                        SettingData.GroupBy = value;
                        SaveData();
                    }
                    ApplyGrouping();
                }
            }
        }




        private string _searchText = string.Empty;

        public string SearchText

        {

            get => _searchText;

            set

            {

                if (_searchText != value)

                {

                    _searchText = value;

                    OnPropertyChanged();

                    RestoreGroupAssignments();
                ApplyProfileFilter();
                ApplyGrouping();
                CollectionViewSource.GetDefaultView(Profiles)?.Refresh();

                }

            }

        }



        private string _statusFilter = "All";

        public string StatusFilter

        {

            get => _statusFilter;

            set

            {

                if (_statusFilter != value)

                {

                    _statusFilter = value;

                    OnPropertyChanged();

                    RestoreGroupAssignments();
                ApplyProfileFilter();
                ApplyGrouping();
                CollectionViewSource.GetDefaultView(Profiles)?.Refresh();

                }

            }

        }



        public void ApplyProfileFilter()

        {

            var view = System.Windows.Data.CollectionViewSource.GetDefaultView(Profiles);

            if (view == null) return;



            string search = _searchText?.Trim() ?? string.Empty;

            string filter = _statusFilter;



            if (string.IsNullOrWhiteSpace(search) && (string.IsNullOrWhiteSpace(filter) || filter == "All"))

            {

                view.Filter = null;

                return;

            }



            view.Filter = obj =>

            {

                if (obj is not ProfileDetail p) return false;



                if (filter == "Running" && !p.IsRunning) return false;

                if (filter == "Idle" && (p.IsRunning || p.IsError)) return false;

                if (filter == "Error" && !p.IsError) return false;



                if (!string.IsNullOrWhiteSpace(search))

                {

                    bool matchesName = p.Name?.Contains(search, StringComparison.OrdinalIgnoreCase) == true;

                    bool matchesSerial = p.Serial?.Contains(search, StringComparison.OrdinalIgnoreCase) == true;

                    bool matchesType = p.DeviceType?.Contains(search, StringComparison.OrdinalIgnoreCase) == true;

                    bool matchesStatus = p.Status?.Contains(search, StringComparison.OrdinalIgnoreCase) == true;

                    bool matchesModel = p.Model?.Contains(search, StringComparison.OrdinalIgnoreCase) == true;

                    return matchesName || matchesSerial || matchesType || matchesStatus || matchesModel;

                }



                return true;

            };

        }



        public string CurrentTheme => ThemeManager.CurrentTheme;

        public bool IsDarkTheme => ThemeManager.IsDarkTheme;

        public string ThemeButtonText => IsDarkTheme ? "🌙 Tối" : "☀️ Sáng";

        public string ThemeButtonTooltip => IsDarkTheme

            ? "Đang dùng chế độ Tối (Modern Dark). Click để chuyển sang Sáng (Concept 2 - Soft Pastel)"

            : "Đang dùng chế độ Sáng (Concept 2 - Soft Pastel). Click để chuyển sang Tối (Modern Dark)";



        
        private CancellationTokenSource? _perfCts;
        private Task? _perfMonitorTask;

        private void StartPerformanceMonitoring()
        {
            if (_perfMonitorTask != null && !_perfMonitorTask.IsCompleted) return;

            _perfCts = new CancellationTokenSource();
            var token = _perfCts.Token;

            _perfMonitorTask = Task.Run(async () =>
            {
                // Initial CPU sample warm up
                Hauto.Services.SystemPerformanceMonitor.GetSystemCpuPercentage();
                DateTime lastCompactTime = DateTime.UtcNow;
                DateTime lastAutoScanTime = DateTime.UtcNow;

                while (!token.IsCancellationRequested)
                {
                    try
                    {
                        // Periodic unmanaged working set compaction every 10 minutes
                        if ((DateTime.UtcNow - lastCompactTime).TotalMinutes >= 10)
                        {
                            lastCompactTime = DateTime.UtcNow;
                            Hautoo.Winapi.Extensions.CompactProcessMemory();
                        }

                        // Periodic device sync every 12 seconds to keep online/offline state updated automatically
                        if ((DateTime.UtcNow - lastAutoScanTime).TotalSeconds >= 12)
                        {
                            lastAutoScanTime = DateTime.UtcNow;
                            _ = ScanAllDevicesAsync();
                        }

                        // 1. Total System CPU & RAM
                        double sysCpu = Hauto.Services.SystemPerformanceMonitor.GetSystemCpuPercentage();
                        var (usedGb, totalGb, ramPercent) = Hauto.Services.SystemPerformanceMonitor.GetSystemMemory();

                        // 2. Map TCP ports to PIDs for all active profiles
                        var portToPid = Hauto.Services.SystemPerformanceMonitor.GetPortToPidMap();

                        // Safely snapshot profiles on Dispatcher
                        List<ProfileDetail> currentProfiles;
                        var dispatcher = Application.Current?.Dispatcher;
                        if (dispatcher != null && !dispatcher.HasShutdownStarted)
                        {
                            currentProfiles = dispatcher.Invoke(() => Profiles.ToList());
                        }
                        else
                        {
                            currentProfiles = new List<ProfileDetail>();
                        }

                        var trackedPids = new List<int>();

                        foreach (var p in currentProfiles)
                        {
                            int port = Hauto.Services.SystemPerformanceMonitor.ExtractPort(p);
                            if (port > 0 && portToPid.TryGetValue(port, out int pid))
                            {
                                trackedPids.Add(pid);
                                var (cpuStr, ramStr, cpuPct, ramMb) = Hauto.Services.SystemPerformanceMonitor.GetProcessStats(pid);
                                dispatcher?.InvokeAsync(() =>
                                {
                                    p.CpuUsage = cpuStr;
                                    p.RamUsage = ramStr;
                                    p.CpuPercent = cpuPct;
                                    p.RamMb = ramMb;
                                }, System.Windows.Threading.DispatcherPriority.Background);
                            }
                            else
                            {
                                dispatcher?.InvokeAsync(() =>
                                {
                                    p.CpuUsage = "—";
                                    p.RamUsage = "—";
                                    p.CpuPercent = 0;
                                    p.RamMb = 0;

                                    // Only auto-normalize to "Chưa bật" if device has actually lost ADB connection
                                    if (p.IsEmulator && !p.IsLaunching &&
                                        !p.Status.StartsWith("Đang bật", StringComparison.OrdinalIgnoreCase) &&
                                        !p.Status.StartsWith("Opening", StringComparison.OrdinalIgnoreCase))
                                    {
                                        if (p.Device == null || p.Device.State != AdvancedSharpAdbClient.DeviceState.Online)
                                        {
                                            if (p.Status.Contains("disconnect", StringComparison.OrdinalIgnoreCase) ||
                                                p.Status.Contains("offline", StringComparison.OrdinalIgnoreCase))
                                            {
                                                p.Status = "Chưa bật";
                                                p.Device = null;
                                                p.Client = null;
                                                if (p.IsRunning)
                                                {
                                                    p.StopTask();
                                                    p.CurrentWorkflow = string.Empty;
                                                }
                                            }
                                        }
                                    }
                                }, System.Windows.Threading.DispatcherPriority.Background);
                            }
                        }

                        Hauto.Services.SystemPerformanceMonitor.CleanupDeadPids(trackedPids);

                        // 3. Update ViewModel properties
                        SystemCpuPercent = Math.Round(sysCpu, 1);
                        SystemRamPercent = ramPercent;
                        SystemCpuText = $"{SystemCpuPercent:0.0}%";
                        SystemRamText = $"{usedGb:0.0} / {totalGb:0.0} GB ({ramPercent}%)";
                        SystemRamDetail = $"Đang dùng: {usedGb:0.00} GB / {totalGb:0.00} GB RAM ({ramPercent}%)";
                    }
                    catch (Exception ex)
                    {
                        Hauto.Core.AppLogger.LogError("Performance monitoring error", ex);
                    }

                    try
                    {
                        await Task.Delay(1500, token);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }
            }, token);
        }

        private void FirstLoad()

        {

            WorkflowEditorHelper.EnsureWorkflowImageDirectories(new[] { "Skip", "Arena" });

            LoadSavedData();

            if (!string.IsNullOrWhiteSpace(SettingData.LastWorkflow))
            {
                _selectedWorkflow = SettingData.LastWorkflow;
            }

            ThemeManager.ApplyTheme(SettingData.Theme);

            ThemeManager.ThemeChanged += OnThemeChanged;

            if (!string.IsNullOrWhiteSpace(SettingData.GroupBy))
            {
                _selectedGroupBy = SettingData.GroupBy;
            }

            ApplyGrouping();

            ConfigureLdPlayerPaths();

            EnsureAdbServerRunning();

            RefreshAvailableWorkflows();

            _ = ScanAllDevicesAsync();
            StartPerformanceMonitoring();

        }



        private static async Task<string> QueryDeviceUniqueIdAsync(AdbClient client, DeviceData device)

        {

            if (device.State != DeviceState.Online)

            {

                return $"serial:{device.Serial}";

            }



            try

            {

                using var cts = new CancellationTokenSource(400);

                var receiver = new ConsoleOutputReceiver();

                await client.ExecuteRemoteCommandAsync("settings get secure android_id", device, receiver, cts.Token);

                var output = receiver.ToString().Trim();

                if (!string.IsNullOrWhiteSpace(output) &&

                    !output.Contains("error", StringComparison.OrdinalIgnoreCase) &&

                    !output.Contains("null", StringComparison.OrdinalIgnoreCase))

                {

                    return $"android_id:{output}";

                }

            }

            catch

            {

            }



            return $"serial:{device.Serial}";

        }



        private readonly object _scanLock = new();
        private Task? _activeScanTask;

        public Task ScanAllDevicesAsync()
        {
            lock (_scanLock)
            {
                if (_activeScanTask != null && !_activeScanTask.IsCompleted)
                {
                    return _activeScanTask;
                }
                _activeScanTask = ScanAllDevicesCoreAsync();
                return _activeScanTask;
            }
        }

        private async Task ScanAllDevicesCoreAsync()
        {
            EnsureAdbServerRunning();
            Hautoo.Winapi.AdbResolver.InvalidateMuMuCache();

            var client = new AdbClient();
            var profilesSnapshot = Application.Current?.Dispatcher?.Invoke(() => Profiles.ToList()) ?? new List<ProfileDetail>();



            // 1. Check existing connected devices

            List<DeviceData> initialAdbDevices = new();

            try

            {

                initialAdbDevices = client.GetDevices().ToList();
                var ignoredList = initialAdbDevices.Where(d => IsIgnoredDevice(d.Serial)).ToList();
                foreach (var ig in ignoredList)
                {
                    try { LDPlayer.ExecuteADB($"disconnect {ig.Serial}", 1000, 0); } catch { }
                    initialAdbDevices.Remove(ig);
                }

            }

            catch

            {

            }



            // Exclude ports already connected or associated with existing devices

            var excludePorts = new HashSet<int>();

            foreach (var d in initialAdbDevices)

            {

                if (string.IsNullOrEmpty(d.Serial)) continue;

                if (d.Serial.StartsWith("emulator-", StringComparison.OrdinalIgnoreCase))

                {

                    if (int.TryParse(d.Serial.Substring("emulator-".Length), out int cPort))

                    {

                        excludePorts.Add(cPort);

                        excludePorts.Add(cPort + 1); // adbd port

                    }

                }

                else

                {

                    int colon = d.Serial.LastIndexOf(':');

                    if (colon >= 0 && int.TryParse(d.Serial.Substring(colon + 1), out int p))

                    {

                        excludePorts.Add(p);

                    }

                }

            }



            // If MuMu is running, always exclude all MuMu host ports (7555, 16384..16640, and 5554..5590) to prevent duplicate ADB connections and flapping
            if (AdbResolver.IsMuMuRunning())
            {
                excludePorts.Add(7555);
                for (int port = 16384; port <= 16640; port += 32)
                {
                    excludePorts.Add(port);
                }
                for (int port = 5554; port <= 5590; port++)
                {
                    excludePorts.Add(port);
                }
            }



            // 2. Scan and auto-connect other listening emulator ports (Nox, MEmu, LDPlayer, etc.) in parallel

            try

            {

                var openPorts = await AdbResolver.ScanListeningEmulatorPortsAsync(excludePorts);

                if (openPorts.Count > 0)

                {

                    var connectTasks = openPorts.Select(async port =>

                    {

                        string ep = $"127.0.0.1:{port}";

                        try

                        {

                            await Task.Run(() => client.Connect(new System.Net.DnsEndPoint("127.0.0.1", port)));

                        }

                        catch

                        {

                            try

                            {

                                LDPlayer.ExecuteADB($"connect {ep}", 1000, 0);

                            }

                            catch

                            {

                            }

                        }

                    });

                    await Task.WhenAll(connectTasks);

                }

            }

            catch

            {

            }



            // 3. Query all devices currently detected by ADB

            List<DeviceData> adbDevices = new();

            try

            {

                adbDevices = client.GetDevices().Where(d => !IsIgnoredDevice(d.Serial)).ToList();

            }

            catch

            {

            }



            // 4. Identity Deduplication: query android_id in parallel and prune duplicate connections

            if (adbDevices.Count > 1)

            {

                try

                {

                    var idTasks = adbDevices.Select(async d =>

                    {

                        string uid = await QueryDeviceUniqueIdAsync(client, d);

                        return (Device: d, UniqueId: uid);

                    });

                    var pairs = await Task.WhenAll(idTasks);



                    // Prioritize emulator-xxxx or clean serials over port-forwarded IP serials

                    var sortedPairs = pairs.OrderByDescending(p =>

                        p.Device.Serial?.StartsWith("emulator-", StringComparison.OrdinalIgnoreCase) == true ? 2 :

                        (p.Device.Serial?.Contains(':') == false ? 1 : 0)

                    );



                    var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    var deduplicatedAdb = new List<DeviceData>();



                    foreach (var (dev, uid) in sortedPairs)
                    {
                        if (dev.Serial?.StartsWith("emulator-", StringComparison.OrdinalIgnoreCase) == true)
                        {
                            seenIds.Add(uid);
                            deduplicatedAdb.Add(dev);
                            continue;
                        }

                        if (!seenIds.Add(uid))
                        {
                            // Duplicate endpoint found! Disconnect redundant IP endpoint from ADB
                            bool isRunning = profilesSnapshot.Any(p => p.IsRunning &&
                                (string.Equals(p.Serial, dev.Serial, StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(p.Endpoint, dev.Serial, StringComparison.OrdinalIgnoreCase)));

                            if (!isRunning && dev.Serial != null && (dev.Serial.StartsWith("127.0.0.1:") || dev.Serial.StartsWith("localhost:")))
                            {
                                try
                                {
                                    LDPlayer.ExecuteADB($"disconnect {dev.Serial}", 1000, 0);
                                }
                                catch
                                {
                                }
                            }
                            continue;
                        }

                        deduplicatedAdb.Add(dev);
                    }



                    adbDevices = deduplicatedAdb;

                }

                catch

                {

                }

            }



            // 3. Load LDPlayer instances from ldconsole if LDPlayer is installed
            List<LDevice> ldDevices = new();
            if (File.Exists(LDPlayer.PathLd))
            {
                try
                {
                    ldDevices = LDPlayer.GetDevices2();
                }
                catch
                {
                }
            }

            // Load MuMu Player instances if MuMu is installed
            List<MuMuInstance> mumuDevices = AdbResolver.GetAllMuMuInstances();

            // 4. Merge into updated list
            var updatedProfiles = new List<ProfileDetail>();
            int indexCounter = 0;

            // First: Add or update LDPlayer profiles (if ldconsole available)
            foreach (var ld in ldDevices)
            {
                string expectedEndpoint = $"127.0.0.1:{5555 + (ld.Index * 2)}";
                string altSerial = $"emulator-{5554 + (ld.Index * 2)}";

                var matchedAdb = adbDevices.FirstOrDefault(d =>
                    string.Equals(d.Serial, expectedEndpoint, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(d.Serial, altSerial, StringComparison.OrdinalIgnoreCase));

                bool isRunning = matchedAdb != null || IsLdDeviceRunning(ld);

                if (matchedAdb == null && isRunning)
                {
                    try
                    {
                        client.Connect(new System.Net.DnsEndPoint("127.0.0.1", 5555 + (ld.Index * 2)));
                        matchedAdb = client.GetDevices().FirstOrDefault(d =>
                            string.Equals(d.Serial, expectedEndpoint, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(d.Serial, altSerial, StringComparison.OrdinalIgnoreCase));
                    }
                    catch
                    {
                    }
                }

                bool isOnline = matchedAdb != null && matchedAdb.State == DeviceState.Online;

                var profile = new ProfileDetail
                {
                    Index = ld.Index,
                    Name = ld.name ?? $"LDPlayer-{ld.Index}",
                    Serial = matchedAdb?.Serial ?? expectedEndpoint,
                    Endpoint = expectedEndpoint,
                    DeviceType = "LDPlayer",
                    IsEmulator = true,
                    Status = isOnline ? "connected" : (isRunning ? "idle" : "Chưa bật"),
                    Device = matchedAdb,
                    Client = matchedAdb != null ? new AdbClient() : null
                };

                if (matchedAdb != null)
                {
                    adbDevices.Remove(matchedAdb);
                }

                updatedProfiles.Add(profile);
                if (ld.Index >= indexCounter) indexCounter = ld.Index + 1;
            }

            // Second: Add or update MuMu Player profiles
            foreach (var mumu in mumuDevices)
            {
                string expectedSerial = $"emulator-{5554 + (mumu.Index * 2)}";
                int mumuPort = mumu.AdbPort > 0 ? mumu.AdbPort : AdbResolver.GetMuMuStaticAdbPort(mumu.Index);
                string hostPortEp = mumuPort > 0 ? $"127.0.0.1:{mumuPort}" : string.Empty;

                var matchingAdbDevices = adbDevices.Where(d =>
                    string.Equals(d.Serial, expectedSerial, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrEmpty(hostPortEp) && (string.Equals(d.Serial, hostPortEp, StringComparison.OrdinalIgnoreCase) || string.Equals(d.Serial, $"localhost:{mumuPort}", StringComparison.OrdinalIgnoreCase))) ||
                    (!string.IsNullOrWhiteSpace(d.Serial) && string.Equals(AdbResolver.TryResolveMuMuPlayerName(d.Serial, d.Model), mumu.Name, StringComparison.OrdinalIgnoreCase))
                ).ToList();

                var matchedAdb = matchingAdbDevices.FirstOrDefault(d => d.State == DeviceState.Online) ?? matchingAdbDevices.FirstOrDefault();

                // Auto-connect MuMu instances that are started:
                if (matchedAdb == null && mumu.IsAndroidStarted && mumuPort > 0)
                {
                    try
                    {
                        client.Connect(new System.Net.DnsEndPoint("127.0.0.1", mumuPort));
                        matchedAdb = client.GetDevices().FirstOrDefault(d =>
                            string.Equals(d.Serial, hostPortEp, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(d.Serial, $"localhost:{mumuPort}", StringComparison.OrdinalIgnoreCase));
                        if (matchedAdb != null && !matchingAdbDevices.Contains(matchedAdb))
                        {
                            matchingAdbDevices.Add(matchedAdb);
                        }
                    }
                    catch
                    {
                    }
                }

                bool isOnline = matchedAdb != null && matchedAdb.State == DeviceState.Online;

                var profile = new ProfileDetail
                {
                    Index = mumu.Index,
                    Name = mumu.Name,
                    Serial = matchedAdb?.Serial ?? expectedSerial,
                    Endpoint = hostPortEp,
                    DeviceType = "MuMu Player",
                    IsEmulator = true,
                    Status = isOnline ? "connected" : (mumu.IsAndroidStarted ? "idle" : "Chưa bật"),
                    Device = matchedAdb,
                    Client = matchedAdb != null ? new AdbClient() : null
                };

                // Remove ALL matched ADB devices from adbDevices so none spill into the third loop
                foreach (var matched in matchingAdbDevices)
                {
                    adbDevices.Remove(matched);
                    if (matched != matchedAdb && matched.Serial != null && (matched.Serial.StartsWith("127.0.0.1:") || matched.Serial.StartsWith("localhost:")))
                    {
                        try { LDPlayer.ExecuteADB($"disconnect {matched.Serial}", 1000, 0); } catch { }
                    }
                }

                updatedProfiles.Add(profile);
                if (mumu.Index >= indexCounter) indexCounter = mumu.Index + 1;
            }

            // Third: Add all other ADB devices (Nox, BlueStacks, Real USB phones, WiFi devices)
            foreach (var adbDevice in adbDevices)
            {
                var (devType, friendlyName, isEmu) = AdbResolver.ClassifyDevice(adbDevice);

                // Prevent MuMu duplicates from spilling over
                if (devType == "MuMu Player" && updatedProfiles.Any(p => p.DeviceType == "MuMu Player" &&
                    (string.Equals(p.Name, friendlyName, StringComparison.OrdinalIgnoreCase) ||
                     (!string.IsNullOrEmpty(p.Endpoint) && string.Equals(p.Endpoint, adbDevice.Serial, StringComparison.OrdinalIgnoreCase)) ||
                     (!string.IsNullOrEmpty(p.Serial) && string.Equals(p.Serial, adbDevice.Serial, StringComparison.OrdinalIgnoreCase)))))
                {
                    continue;
                }

                // For native emulator-xxxx instances (MuMu etc.), leave endpoint empty so no rogue 'adb connect' is ever issued
                string endpoint = adbDevice.Serial?.Contains(':') == true ? adbDevice.Serial : string.Empty;

                var profile = new ProfileDetail
                {
                    Index = indexCounter++,
                    Name = friendlyName,
                    Serial = adbDevice.Serial ?? string.Empty,
                    Endpoint = endpoint,
                    DeviceType = devType,
                    Model = adbDevice.Model ?? string.Empty,
                    IsEmulator = isEmu,
                    Status = adbDevice.State == DeviceState.Online ? "connected" : adbDevice.State.ToString().ToLowerInvariant(),
                    Device = adbDevice,
                    Client = new AdbClient()
                };

                updatedProfiles.Add(profile);
            }

            // Sort updatedProfiles by default: active/running on top, offline/chưa bật at bottom
            updatedProfiles.Sort((a, b) =>
            {
                int rankA = GetStatusSortRank(a);
                int rankB = GetStatusSortRank(b);
                int cmp = rankA.CompareTo(rankB);
                if (cmp == 0) cmp = NaturalCompare(a?.Name, b?.Name);
                return cmp;
            });

            // Update Profiles on UI Dispatcher via In-Place Reconciliation (Diffing)
            void UpdateProfilesAction()
            {
                var purged = Profiles.Where(p => IsIgnoredDevice(p.Serial) || IsIgnoredDevice(p.Endpoint)).ToList();
                foreach (var p in purged)
                {
                    Profiles.Remove(p);
                }

                var existingList = Profiles.ToList();
                var matchedExisting = new HashSet<ProfileDetail>();

                foreach (var updated in updatedProfiles)
                {
                    var existing = existingList.FirstOrDefault(p =>
                        !matchedExisting.Contains(p) && (
                        (p.DeviceType == "MuMu Player" && updated.DeviceType == "MuMu Player" && p.Index == updated.Index) ||
                        (p.DeviceType == "LDPlayer" && updated.DeviceType == "LDPlayer" && p.Index == updated.Index) ||
                        (p.DeviceType != "MuMu Player" && updated.DeviceType != "MuMu Player" && p.DeviceType != "LDPlayer" && updated.DeviceType != "LDPlayer" && (
                            (!string.IsNullOrEmpty(p.Serial) && !string.IsNullOrEmpty(updated.Serial) && string.Equals(p.Serial, updated.Serial, StringComparison.OrdinalIgnoreCase)) ||
                            (!string.IsNullOrEmpty(p.Endpoint) && !string.IsNullOrEmpty(updated.Endpoint) && string.Equals(p.Endpoint, updated.Endpoint, StringComparison.OrdinalIgnoreCase))
                        ))
                    ));

                    if (existing != null)
                    {
                        matchedExisting.Add(existing);

                        if (!string.IsNullOrWhiteSpace(updated.Name))
                        {
                            if (!string.Equals(existing.Name, updated.Name, StringComparison.OrdinalIgnoreCase))
                            {
                                existing.Name = updated.Name;
                                if (SettingData?.DeviceGroups != null && SettingData.DeviceGroups.TryGetValue(updated.Name, out var grpByName))
                                {
                                    existing.GroupName = grpByName;
                                }
                                else
                                {
                                    existing.GroupName = "Mặc định";
                                }
                            }
                        }

                        existing.Index = updated.Index;
                        existing.DeviceType = updated.DeviceType;
                        existing.IsEmulator = updated.IsEmulator;
                        if (!string.IsNullOrEmpty(updated.Model)) existing.Model = updated.Model;
                        if (existing.Serial?.StartsWith("emulator-", StringComparison.OrdinalIgnoreCase) == true)
                        {
                            existing.Endpoint = string.Empty;
                        }
                        else if (!string.IsNullOrEmpty(updated.Endpoint))
                        {
                            existing.Endpoint = updated.Endpoint;
                        }
                        if (!string.IsNullOrEmpty(updated.Serial)) existing.Serial = updated.Serial;

                        if (updated.Device != null && updated.Device.State == DeviceState.Online)
                        {
                            existing.ConsecutiveOfflineScans = 0;
                            existing.Device = updated.Device;
                            existing.Client ??= updated.Client ?? new AdbClient();
                            if (!existing.IsRunning)
                            {
                                existing.Status = "connected";
                            }
                        }
                        else
                        {
                            existing.Device = updated.Device;
                            if (updated.Device == null)
                            {
                                existing.Client = null;
                            }
                        }

                        if (!existing.IsRunning)
                        {
                            if (updated.Status == "Chưa bật" ||
                                (!existing.Status.StartsWith("Đang bật", StringComparison.OrdinalIgnoreCase) &&
                                 !existing.Status.StartsWith("Opening", StringComparison.OrdinalIgnoreCase)))
                            {
                                existing.Status = updated.Status;
                            }
                        }
                        else if (existing.IsEmulator && updated.Status == "Chưa bật" && updated.Device == null)
                        {
                            existing.ConsecutiveOfflineScans++;
                            if (existing.ConsecutiveOfflineScans >= 2)
                            {
                                // Emulator closed/crashed while task was running: stop task and update status to "Chưa bật"
                                existing.StopTask();
                                existing.CurrentWorkflow = string.Empty;
                                existing.Status = "Chưa bật";
                                existing.Device = null;
                                existing.Client = null;
                            }
                        }

                        // Remove any remaining duplicate profiles in Profiles that point to the same device
                        var duplicates = Profiles.Where(p => p != existing &&
                            ((updated.DeviceType == "MuMu Player" && p.DeviceType == "MuMu Player" && p.Index == updated.Index) ||
                             (updated.DeviceType == "LDPlayer" && p.DeviceType == "LDPlayer" && p.Index == updated.Index) ||
                             (!updated.IsEmulator && !p.IsEmulator &&
                              ((!string.IsNullOrEmpty(updated.Serial) && string.Equals(p.Serial, updated.Serial, StringComparison.OrdinalIgnoreCase)) ||
                               (!string.IsNullOrEmpty(updated.Endpoint) && string.Equals(p.Endpoint, updated.Endpoint, StringComparison.OrdinalIgnoreCase))))
                            )).ToList();
                        foreach (var dup in duplicates)
                        {
                            Profiles.Remove(dup);
                        }

                        existing.RefreshStatusBrushes();
                    }
                    else
                    {
                        if (SettingData?.DeviceGroups != null)
                        {
                            if (updated.IsEmulator)
                            {
                                if (!string.IsNullOrEmpty(updated.Name) && SettingData.DeviceGroups.TryGetValue(updated.Name, out var grpByName))
                                {
                                    updated.GroupName = grpByName;
                                }
                                else
                                {
                                    updated.GroupName = "Mặc định";
                                }
                            }
                            else
                            {
                                if (!string.IsNullOrEmpty(updated.Serial) && SettingData.DeviceGroups.TryGetValue(updated.Serial, out var grp))
                                {
                                    updated.GroupName = grp;
                                }
                                else if (!string.IsNullOrEmpty(updated.Name) && SettingData.DeviceGroups.TryGetValue(updated.Name, out var grpByName))
                                {
                                    updated.GroupName = grpByName;
                                }
                                else
                                {
                                    updated.GroupName = "Mặc định";
                                }
                            }
                        }

                        Profiles.Add(updated);
                        matchedExisting.Add(updated);

                        updated.RefreshStatusBrushes();
                    }

                }



                var obsolete = existingList.Where(p => !matchedExisting.Contains(p) && !p.IsRunning).ToList();

                foreach (var dead in obsolete)

                {

                    Profiles.Remove(dead);

                }



                var countChanged = obsolete.Count > 0 || Profiles.Count != existingList.Count;

                NotifyKpiChanged();

                RestoreGroupAssignments();
                ApplyProfileFilter();
                ApplySortInternal();
                ApplyGrouping();
                if (countChanged)
                {
                    CollectionViewSource.GetDefaultView(Profiles)?.Refresh();
                }
            }

            var appDispatcher = Application.Current?.Dispatcher;
            if (appDispatcher != null && !appDispatcher.CheckAccess())
            {
                appDispatcher.Invoke(UpdateProfilesAction);
            }
            else
            {
                UpdateProfilesAction();
            }



            // Auto-connect any profile that is not yet connected

            AutoConnectProfiles();

        }



        private void ConfigureLdPlayerPaths()

        {

            string resolvedAdb = AdbResolver.ResolveAdbPath(SettingData.AdbPath);

            CurrentAdbPath = resolvedAdb;

            LDPlayer.Pathadb = resolvedAdb;



            if (File.Exists(DefaultLdConsolePath))

            {

                LDPlayer.PathLd = DefaultLdConsolePath;

            }

            else if (File.Exists(FallbackLdConsolePath))

            {

                LDPlayer.PathLd = FallbackLdConsolePath;

            }

        }



        private void EnsureAdbServerRunning()

        {

            AdbResolver.EnsureAdbServerRunning(CurrentAdbPath);

        }



        private void AutoConnectProfiles()
        {
            var openProfiles = Application.Current?.Dispatcher?.Invoke(() =>
                Profiles.Where(p => IsProfileOpen(p) && (p.Device == null || p.Device.State != DeviceState.Online)).ToList())
                ?? new List<ProfileDetail>();

            foreach (var profile in openProfiles)
            {
                ConnectAdb(profile);
            }
        }



        private void ConnectAdb(ProfileDetail profile)

        {

            _ = ConnectAdbAsync(profile);

        }



        private async Task ConnectAdbAsync(ProfileDetail profile, int retryCount = 3)
        {
            if (IsIgnoredDevice(profile.Serial) || IsIgnoredDevice(profile.Endpoint))
            {
                return;
            }

            if (!IsProfileOpen(profile))

            {

                return;

            }



            if (profile.IsRunning && profile.Device != null && profile.Device.State == DeviceState.Online)

            {

                return;

            }



            if (profile.Device == null || profile.Device.State != DeviceState.Online)

            {

                profile.Status = "start connect...";

                profile.Client = null;

                profile.Device = null;

            }



            for (int attempt = 1; attempt <= retryCount; attempt++)

            {

                var result = await Task.Run(() => TryConnectAdb(profile));

                if (result.Success)

                {

                    profile.Client = result.Client;

                    profile.Device = result.Device;

                    profile.Status = "connected";

                    profile.RefreshStatusBrushes();

                    NotifyKpiChanged();

                    return;

                }



                profile.Status = attempt == retryCount

                    ? result.Status

                    : $"{result.Status}, retry {attempt}/{retryCount}";



                await Task.Delay(TimeSpan.FromSeconds(1));

            }

        }



        private static AdbConnectResult TryConnectAdb(ProfileDetail profile)
        {
            try
            {
                var client = new AdbClient();

                // 1. If device is already in GetDevices() (e.g. real USB device, or already online emulator)
                var existingDevice = client.GetDevices()
                    .FirstOrDefault(d =>
                        (!string.IsNullOrEmpty(profile.Serial) && string.Equals(d.Serial, profile.Serial, StringComparison.OrdinalIgnoreCase)) ||
                        (!string.IsNullOrEmpty(profile.Endpoint) && string.Equals(d.Serial, profile.Endpoint, StringComparison.OrdinalIgnoreCase)));

                if (existingDevice != null && existingDevice.State == DeviceState.Online)
                {
                    return AdbConnectResult.Connected(client, existingDevice);
                }

                if (profile.Serial?.StartsWith("emulator-", StringComparison.OrdinalIgnoreCase) == true)
                {
                    // Native emulator is offline or starting up; do not attempt IP connect
                    return AdbConnectResult.Failed("offline");
                }

                // 2. If it is a network endpoint (127.0.0.1:... or IP:port)
                string endpoint = !string.IsNullOrEmpty(profile.Endpoint)
                    ? profile.Endpoint
                    : (!string.IsNullOrEmpty(profile.Serial) && profile.Serial.Contains(':')
                        ? profile.Serial
                        : (profile.DeviceType == "LDPlayer" ? $"127.0.0.1:{5555 + (profile.Index * 2)}" : string.Empty));

                if (!string.IsNullOrEmpty(endpoint) && endpoint.Contains(':'))

                {

                    string adbResponse = LDPlayer.ExecuteADB($"connect {endpoint}", 5000, 0) ?? string.Empty;

                    string[] parts = endpoint.Split(':');

                    if (parts.Length == 2 && int.TryParse(parts[1], out int port))

                    {

                        try

                        {

                            client.Connect(new System.Net.DnsEndPoint(parts[0], port));

                        }

                        catch

                        {

                        }

                    }



                    var device = client.GetDevices()

                        .FirstOrDefault(item => string.Equals(item.Serial, endpoint, StringComparison.OrdinalIgnoreCase));

                    if (device != null)

                    {

                        return AdbConnectResult.Connected(client, device);

                    }



                    if (adbResponse.Contains("unable", StringComparison.OrdinalIgnoreCase) ||

                        adbResponse.Contains("failed", StringComparison.OrdinalIgnoreCase))

                    {

                        return AdbConnectResult.Failed("not connect");

                    }



                    return AdbConnectResult.Failed(string.IsNullOrWhiteSpace(adbResponse) ? "connect failed" : adbResponse.Trim());

                }



                return AdbConnectResult.Failed("device not found");

            }

            catch (Exception ex)

            {

                return AdbConnectResult.Failed(ex.Message);

            }

        }



        private static bool IsLdDeviceRunning(LDevice device)

        {

            return device.androidState > 0 || device.dnplayerPID > 0 || device.vboxPID > 0;

        }



        private void LoadCommand()

        {

            StartSelectedWorkflow_CMD = new RelayCommand<object>(_ => Profiles.Count > 0 && !string.IsNullOrWhiteSpace(SelectedWorkflow), _ => StartSelectedWorkflow(SelectedWorkflow));

            StartArena_CMD = new RelayCommand<ProfileDetail>(_ => Profiles.Count > 0, _ => StartArena());

            StartSkip_CMD = new RelayCommand<ProfileDetail>(_ => Profiles.Count > 0, _ => StartSkip());

            Open_CMD = new RelayCommand<ProfileDetail>(profile => profile != null, profile => OpenProfile(profile));

            Refresh_CMD = new RelayCommand<object>(_ => true, _ => RefreshProfile());

            StopAll_CMD = new RelayCommand<ProfileDetail>(_ => Profiles.Count > 0, _ => StopAll());
            StopSelected_CMD = StopAll_CMD;

            Capture_CMD = new RelayCommand<ProfileDetail>(CanCaptureProfile, profile => _ = CaptureImageAsync(profile));

            RestartADB_CMD = new RelayCommand<object>(_ => true, _ => _ = RestartAdbAsync());

            ScanDevices_CMD = new RelayCommand<object>(_ => true, _ => _ = ScanAllDevicesAsync());

            StartIdle_CMD = new RelayCommand<object>(_ => Profiles.Any(p => !p.IsRunning && !p.IsError && CanAutomateProfile(p)), _ => StartIdle());

            StopErrors_CMD = new RelayCommand<object>(_ => Profiles.Any(p => p.IsError), _ => StopErrors());

            SetFilter_CMD = new RelayCommand<string>(filter => !string.IsNullOrEmpty(filter), filter => StatusFilter = filter!);



            StopProfile_CMD = new RelayCommand<ProfileDetail>(profile => profile != null, profile => StopProfile(profile));

            StartProfile_CMD = new RelayCommand<ProfileDetail>(profile => profile != null && CanAutomateProfile(profile), profile => StartSingleProfile(profile));

            OpenStudio_CMD = new RelayCommand<object>(_ => true, _ => OpenStudio());

            PauseProfile_CMD = new RelayCommand<ProfileDetail>(profile => profile != null, profile => _ = PauseProfileAsync(profile));

            ResumeProfile_CMD = new RelayCommand<ProfileDetail>(profile => profile != null, profile => _ = ResumeProfileAsync(profile));

            CreateProfile_CMD = new RelayCommand<object>(_ => true, _ => CreateProfile());

            ToggleTheme_CMD = new RelayCommand<object>(_ => true, _ => ToggleTheme());

            ApplyTheme_CMD = new RelayCommand<string>(_ => true, theme => ApplyTheme(theme));

            SortByName_CMD = new RelayCommand<object>(_ => Profiles.Count > 0, _ => SortByName());
            SortByStatus_CMD = new RelayCommand<object>(_ => Profiles.Count > 0, _ => SortByStatus());
            SetGroupPreset_CMD = new RelayCommand<object>(p => p != null, p => SetGroupPreset(p));
            SetGroupCustom_CMD = new RelayCommand<object>(_ => Profiles.Count > 0, p => SetGroupCustom(p));
            RemoveFromGroup_CMD = new RelayCommand<object>(_ => true, param => ApplyGroupToTargets("Mặc định", param));
            TestNotification_CMD = new RelayCommand<object>(_ => true, _ => _ = TestNotificationAsync());
            SelectAllInGroup_CMD = new RelayCommand<ProfileDetail>(p => p != null, p => SelectGroupProfiles(p?.GroupName, true));
            UnselectAllInGroup_CMD = new RelayCommand<ProfileDetail>(p => p != null, p => SelectGroupProfiles(p?.GroupName, false));
        }

        private async Task TestNotificationAsync()
        {
            SaveData();
            bool ok = await NotificationService.Instance.NotifyAsync("Đây là tin nhắn thử nghiệm từ Hautoo Automation! 🎉", "Test Notification", SettingData);
            MessageBox.Show(ok ? "Gửi thông báo thành công!" : "Gửi thông báo thất bại. Vui lòng kiểm tra lại Bot Token / Chat ID hoặc Webhook URL.", "Thông báo", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int StrCmpLogicalW(string x, string y);

        public static int NaturalCompare(string? x, string? y)
        {
            if (x == null && y == null) return 0;
            if (x == null) return -1;
            if (y == null) return 1;
            return StrCmpLogicalW(x, y);
        }

        private string? _activeSortColumn = null;
        private bool _isSortAscending = true;
        private bool _isSortStatusAscending = true;

        public static int GetStatusSortRank(ProfileDetail? p)
        {
            if (p == null) return 99;
            if (p.IsRunning) return 0;
            if (p.IsOnline) return 1;
            if (p.IsLaunching) return 2;
            if (p.IsError) return 3;
            if (p.CanLaunch || !p.IsOnline || string.Equals(p.Status, "Chưa bật", StringComparison.OrdinalIgnoreCase) || string.Equals(p.Status, "closed", StringComparison.OrdinalIgnoreCase)) return 4;
            return 2;
        }

        public void SortByName(bool? ascending = null)
        {
            _activeSortColumn = "Name";
            if (ascending.HasValue)
            {
                _isSortAscending = ascending.Value;
            }
            else
            {
                _isSortAscending = !_isSortAscending;
            }

            ApplySortInternal();
        }

        public void SortByStatus(bool? ascending = null)
        {
            _activeSortColumn = "Status";
            if (ascending.HasValue)
            {
                _isSortStatusAscending = ascending.Value;
            }
            else
            {
                _isSortStatusAscending = !_isSortStatusAscending;
            }

            ApplySortInternal();
        }

        private void ApplySortInternal()
        {
            var sorted = Profiles.ToList();
            if (string.Equals(_activeSortColumn, "Name", StringComparison.OrdinalIgnoreCase))
            {
                sorted.Sort((a, b) =>
                {
                    int cmp = NaturalCompare(a?.Name, b?.Name);
                    return _isSortAscending ? cmp : -cmp;
                });
            }
            else
            {
                // Default: Sort by Status (active on top, Chưa bật at the bottom)
                sorted.Sort((a, b) =>
                {
                    int rankA = GetStatusSortRank(a);
                    int rankB = GetStatusSortRank(b);
                    int cmp = rankA.CompareTo(rankB);
                    if (cmp == 0)
                    {
                        cmp = NaturalCompare(a?.Name, b?.Name);
                    }
                    return _isSortStatusAscending ? cmp : -cmp;
                });
            }

            for (int i = 0; i < sorted.Count; i++)
            {
                int oldIndex = Profiles.IndexOf(sorted[i]);
                if (oldIndex != i)
                {
                    Profiles.Move(oldIndex, i);
                }
            }
        }


        public void ApplyGrouping()
        {
            void GroupAction()
            {
                var view = CollectionViewSource.GetDefaultView(Profiles);
                if (view == null) return;

                using (view.DeferRefresh())
                {
                    view.GroupDescriptions.Clear();
                    if (string.Equals(_selectedGroupBy, "Theo Nhóm (Group)", StringComparison.OrdinalIgnoreCase))
                    {
                        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ProfileDetail.GroupName)));
                    }
                    else if (string.Equals(_selectedGroupBy, "Theo Loại giả lập", StringComparison.OrdinalIgnoreCase))
                    {
                        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ProfileDetail.DeviceType)));
                    }
                    else if (string.Equals(_selectedGroupBy, "Theo Trạng thái", StringComparison.OrdinalIgnoreCase))
                    {
                        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ProfileDetail.GroupStatusCategory)));
                    }
                }
            }

            var appDispatcher = Application.Current?.Dispatcher;
            if (appDispatcher != null && !appDispatcher.CheckAccess())
            {
                appDispatcher.Invoke(GroupAction);
            }
            else
            {
                GroupAction();
            }
        }


        private void SetGroupPreset(object? groupParam)
        {
            string? groupName = groupParam?.ToString();
            if (string.IsNullOrWhiteSpace(groupName)) return;
            ApplyGroupToTargets(groupName);
        }

        private void SetGroupCustom(object? targetParam)
        {
            var targets = Profiles.Where(p => p.IsSelected).ToList();
            if (targets.Count == 0 && SelectedProfiles != null && SelectedProfiles.Count > 0)
            {
                targets = SelectedProfiles.ToList();
            }
            if (targets.Count == 0 && targetParam is ProfileDetail p)
            {
                targets.Add(p);
            }
            if (targets.Count == 0)
            {
                var cur = SelectedProfiles?.FirstOrDefault() ?? Profiles.FirstOrDefault(x => x.IsSelected);
                if (cur != null) targets.Add(cur);
            }

            if (targets.Count == 0)
            {
                MessageBox.Show("Vui lòng tick chọn ít nhất 1 thiết bị để đặt nhóm.", "Đặt nhóm", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string initialName = targets.FirstOrDefault()?.GroupName ?? "Nhóm 1";
            if (string.Equals(initialName, "Mặc định", StringComparison.OrdinalIgnoreCase))
            {
                initialName = "Nhóm 1";
            }

            var dlg = new GroupInputDialog(initialName)
            {
                Owner = Application.Current?.MainWindow
            };

            if (dlg.ShowDialog() == true)
            {
                ApplyGroupToTargets(dlg.ResultGroupName, targetParam);
            }
        }


        private void ApplyGroupToTargets(string newGroup, object? targetParam = null)
        {
            newGroup = string.IsNullOrWhiteSpace(newGroup) ? "Mặc định" : newGroup.Trim();

            var targets = Profiles.Where(p => p.IsSelected).ToList();
            if (targets.Count == 0 && SelectedProfiles != null && SelectedProfiles.Count > 0)
            {
                targets = SelectedProfiles.ToList();
            }
            if (targets.Count == 0 && targetParam is ProfileDetail p)
            {
                targets.Add(p);
            }
            if (targets.Count == 0)
            {
                var cur = SelectedProfiles?.FirstOrDefault() ?? Profiles.FirstOrDefault(x => x.IsSelected);
                if (cur != null) targets.Add(cur);
            }

            if (targets.Count == 0)
            {
                MessageBox.Show("Vui lòng tick chọn ít nhất 1 thiết bị để đặt nhóm.", "Đặt nhóm", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (SettingData.DeviceGroups == null)
            {
                SettingData.DeviceGroups = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }

            bool isDefault = string.Equals(newGroup, "Mặc định", StringComparison.OrdinalIgnoreCase);

            foreach (var target in targets)
            {
                target.GroupName = newGroup;
                if (isDefault)
                {
                    if (!string.IsNullOrWhiteSpace(target.Serial))
                    {
                        SettingData.DeviceGroups.Remove(target.Serial);
                    }
                    if (!string.IsNullOrWhiteSpace(target.Name))
                    {
                        SettingData.DeviceGroups.Remove(target.Name);
                    }
                }
                else
                {
                    if (!target.IsEmulator && !string.IsNullOrWhiteSpace(target.Serial))
                    {
                        SettingData.DeviceGroups[target.Serial] = newGroup;
                    }
                    if (!string.IsNullOrWhiteSpace(target.Name))
                    {
                        SettingData.DeviceGroups[target.Name] = newGroup;
                    }
                }
            }

            SaveData();

            // Automatically switch to "Theo Nhóm (Group)" mode so the user sees the group headers immediately!
            if (!string.Equals(_selectedGroupBy, "Theo Nhóm (Group)", StringComparison.OrdinalIgnoreCase))
            {
                SelectedGroupBy = "Theo Nhóm (Group)";
            }
            else
            {
                ApplyGrouping();
            }
        }


        public void RestoreGroupAssignments()
        {
            if (SettingData?.DeviceGroups == null) return;
            foreach (var profile in Profiles)
            {
                if (profile.IsEmulator)
                {
                    if (!string.IsNullOrEmpty(profile.Name) && SettingData.DeviceGroups.TryGetValue(profile.Name, out var grpByName))
                    {
                        profile.GroupName = grpByName;
                    }
                    else
                    {
                        profile.GroupName = "Mặc định";
                    }
                }
                else
                {
                    if (!string.IsNullOrEmpty(profile.Serial) && SettingData.DeviceGroups.TryGetValue(profile.Serial, out var grp))
                    {
                        profile.GroupName = grp;
                    }
                    else if (!string.IsNullOrEmpty(profile.Name) && SettingData.DeviceGroups.TryGetValue(profile.Name, out var grpByName))
                    {
                        profile.GroupName = grpByName;
                    }
                    else
                    {
                        profile.GroupName = "Mặc định";
                    }
                }
            }
        }

        public void SelectGroupProfiles(string? groupName, bool isSelected)
        {
            if (string.IsNullOrWhiteSpace(groupName)) return;
            foreach (var p in Profiles.Where(x => string.Equals(x.GroupName, groupName, StringComparison.OrdinalIgnoreCase)))
            {
                p.IsSelected = isSelected;
            }
        }





        public void ToggleTheme()

        {

            string newTheme = ThemeManager.ToggleTheme();

            SettingData.Theme = newTheme;

            SaveData();

        }



        public void ApplyTheme(string? theme)

        {

            if (string.IsNullOrWhiteSpace(theme)) return;

            ThemeManager.ApplyTheme(theme);

            SettingData.Theme = theme;

            SaveData();

        }



        private void OnThemeChanged(string newTheme)
        {
            OnPropertyChanged(nameof(CurrentTheme));
            OnPropertyChanged(nameof(IsDarkTheme));
            OnPropertyChanged(nameof(ThemeButtonText));
            OnPropertyChanged(nameof(ThemeButtonTooltip));

            ProfileDetail.ClearThemeBrushCache();

            foreach (var profile in Profiles)
            {
                profile.RefreshStatusBrushes();
            }
        }



        private void OpenStudio()

        {

            var target = SelectedProfiles?.FirstOrDefault() ?? Profiles.FirstOrDefault();

            if (target != null && CanCaptureProfile(target))

            {

                _ = CaptureImageAsync(target);

            }

            else

            {

                var window = _subWindow ??= new Screenshot();

                window.Owner = Application.Current.MainWindow;

                window.RefreshWorkflowEditor(SelectedWorkflow);

                window.Show();

                window.Activate();

            }

        }



        private string GetWorkflowScript(string name)

        {

            var script = TryReadWorkflowFile(name);

            if (string.IsNullOrWhiteSpace(script))

            {

                if (string.Equals(name, "Arena", StringComparison.OrdinalIgnoreCase))

                {

                    script = SettingData.ArenaWorkflow;

                }

                else if (string.Equals(name, "Skip", StringComparison.OrdinalIgnoreCase))

                {

                    script = SettingData.SkipWorkflow;

                }

                else

                {

                    script = string.Empty;

                }

            }

            return script ?? string.Empty;

        }



        private void StartSingleProfile(ProfileDetail profile)

        {

            if (profile == null || !CanAutomateProfile(profile))

            {

                return;

            }



            string name = string.IsNullOrWhiteSpace(SelectedWorkflow) ? "Skip" : SelectedWorkflow;

            string script = GetWorkflowScript(name);

            StartWorkflow(profile, name, script);

            NotifyKpiChanged();

        }



        private void StartSelectedWorkflow(string? workflowName)

        {

            string name = string.IsNullOrWhiteSpace(workflowName) ? SelectedWorkflow : workflowName;

            if (string.IsNullOrWhiteSpace(name))

            {

                name = "Skip";

            }



            var script = GetWorkflowScript(name);



            // Chạy cho các máy đang được chọn, nếu không chọn máy nào thì chạy tất cả các máy

            var checkedProfiles = Profiles.Where(p => p.IsSelected && CanAutomateProfile(p)).ToList();
            var targets = checkedProfiles.Count > 0
                ? checkedProfiles
                : (SelectedProfiles != null && SelectedProfiles.Count > 0
                    ? SelectedProfiles.Where(CanAutomateProfile).ToList()
                    : Profiles.Where(CanAutomateProfile).ToList());



            foreach (var profile in targets)

            {

                StartWorkflow(profile, name, script);

            }

            NotifyKpiChanged();

        }



        private void StartArena()

        {

            StartSelectedWorkflow("Arena");

        }



        private void StartSkip()

        {

            StartSelectedWorkflow("Skip");

        }



        private void StartIdle()

        {

            string name = string.IsNullOrWhiteSpace(SelectedWorkflow) ? "Skip" : SelectedWorkflow;

            var script = GetWorkflowScript(name);

            var idleProfiles = Profiles.Where(p => !p.IsRunning && !p.IsError && CanAutomateProfile(p)).ToList();

            foreach (var profile in idleProfiles)

            {

                StartWorkflow(profile, name, script);

            }

            NotifyKpiChanged();

        }



        private void StopErrors()

        {

            var errorProfiles = Profiles.Where(p => p.IsError).ToList();

            foreach (var profile in errorProfiles)

            {

                StopProfile(profile);

            }

            NotifyKpiChanged();

        }



        private void OpenProfile(ProfileDetail profile)
        {
            if (profile.DeviceType == "LDPlayer" && File.Exists(LDPlayer.PathLd))
            {
                if (profile.IsOnline)
                {
                    LDPlayer.Open("index", profile.Index.ToString());
                }
                else
                {
                    profile.Status = "Đang bật...";
                    LDPlayer.Open("index", profile.Index.ToString());
                    _ = Task.Run(async () =>
                    {
                        for (int i = 0; i < 25; i++)
                        {
                            await Task.Delay(2000);
                            await ScanAllDevicesAsync();
                            if (profile.IsOnline) break;
                        }
                        if (!profile.IsOnline && profile.Status.StartsWith("Đang bật", StringComparison.OrdinalIgnoreCase))
                        {
                            System.Windows.Application.Current?.Dispatcher?.Invoke(() =>
                            {
                                profile.Status = "Chưa bật";
                            });
                        }
                    });
                }
            }
            else if (profile.DeviceType == "MuMu Player")
            {
                if (profile.IsOnline)
                {
                    AdbResolver.ShowMuMuPlayerWindow(profile.Index);
                }
                else
                {
                    profile.Status = "Đang bật...";
                    AdbResolver.LaunchMuMuPlayer(profile.Index);
                    _ = Task.Run(async () =>
                    {
                        for (int i = 0; i < 25; i++)
                        {
                            await Task.Delay(2000);
                            await ScanAllDevicesAsync();
                            if (profile.IsOnline) break;
                        }
                        if (!profile.IsOnline && profile.Status.StartsWith("Đang bật", StringComparison.OrdinalIgnoreCase))
                        {
                            System.Windows.Application.Current?.Dispatcher?.Invoke(() =>
                            {
                                profile.Status = "Chưa bật";
                            });
                        }
                    });
                }
            }
            else
            {
                profile.Status = "Connecting...";
                _ = ConnectAdbAsync(profile);
            }
        }




        private void RefreshProfile()

        {

            SelectedProfiles = null;

            _ = ScanAllDevicesAsync();

        }



        private async Task CaptureImageAsync(ProfileDetail profile)

        {

            if (!CanCaptureProfile(profile))

            {

                profile.Status = "ADB not connected";

                return;

            }



            using var image = await CaptureScreenAsync(profile, CancellationToken.None);

            if (image == null)

            {

                return;

            }



            var bitmapSource = ConvertBitmap(image);

            var window = _subWindow ??= new Screenshot();

            window.Currentprofile = profile;

            window.Owner = Application.Current.MainWindow;

            window.RefreshWorkflowEditor(SelectedWorkflow);

            window.Show();

            window.Activate();

            window.SetScreenshotImage(bitmapSource);

        }



        private void StopProfile(ProfileDetail profile)
        {
            profile.Status = "Being stop";
            profile.CancelRecovery();
            profile.StopTask();
            profile.CurrentWorkflow = string.Empty;
            if (!IsProfileClosed(profile))
            {
                profile.Status = "Stopped";
            }
            NotifyKpiChanged();
        }



        private async Task PauseProfileAsync(ProfileDetail profile)

        {

            if (await profile.PauseTask())

            {

                profile.Status = "Paused";

                NotifyKpiChanged();

            }

        }



        private async Task ResumeProfileAsync(ProfileDetail profile)

        {

            if (await profile.ResumeTask())

            {

                profile.Status = "Resumed";

                NotifyKpiChanged();

            }

        }



        private void StopAll()
        {
            var checkedProfiles = Profiles.Where(p => p.IsSelected).ToList();
            var targets = checkedProfiles.Count > 0
                ? checkedProfiles
                : (SelectedProfiles != null && SelectedProfiles.Count > 0 ? SelectedProfiles.ToList() : Profiles.ToList());

            foreach (var profile in targets)
            {
                profile.CancelRecovery();
                profile.StopTask();
                profile.CurrentWorkflow = string.Empty;
                if (!IsProfileClosed(profile))
                {
                    profile.Status = "Stopped";
                }
            }
            NotifyKpiChanged();
        }



        private async Task RestartAdbAsync()

        {

            LDPlayer.ExecuteADB("kill-server");

            await Task.Delay(TimeSpan.FromSeconds(2));

            AdbResolver.EnsureAdbServerRunning(CurrentAdbPath);

            await Task.Delay(TimeSpan.FromSeconds(3));



            await ScanAllDevicesAsync();

        }



        private void StartWorkflow(ProfileDetail profile, string workflowName, string scriptText)
        {
            _ = StartWorkflowAsync(profile, workflowName, scriptText);
        }

        private async Task StartWorkflowAsync(ProfileDetail profile, string workflowName, string scriptText)
        {
            if (!CanAutomateProfile(profile))
            {
                profile.Status = "ADB not connected";
                return;
            }

            WorkflowScript script;
            try
            {
                script = new PythonLikeWorkflowParser().Parse(scriptText);
            }
            catch (WorkflowParseException ex)
            {
                profile.Status = $"{workflowName} parse error: {ex.Message}";
                return;
            }

            if (!Hauto.Workflow.WorkflowAstValidator.Validate(scriptText, workflowName, out var valErrors))
            {
                string firstErr = valErrors.FirstOrDefault() ?? "Lỗi không xác định";
                profile.Status = $"Lỗi: {firstErr}";
                AppLogger.LogWarn($"Workflow '{workflowName}' validation failed for {profile.Name}: {string.Join("; ", valErrors)}");
                return;
            }

            if (script.Steps.Count == 0)
            {
                profile.Status = $"{workflowName} workflow empty";
                return;
            }

            CancellationTokenSource tokenSource = new();
            PauseTokenSource pauseToken = new();

            profile.CurrentWorkflow = workflowName;

            bool started = await profile.StartTaskAsync(async () =>
            {
                long runId = profile.CurrentRunId;
                profile.CurrentWorkflow = workflowName;
                profile.Status = $"Starting {workflowName}...";
                var context = new WorkflowRunContext(profile, pauseToken, tokenSource.Token, workflowName);
                try
                {
                    await WorkflowExecutionEngine.ExecuteWorkflowStepsAsync(script.Steps, context, WaitForScanCycleAsync);
                }
                catch (OperationCanceledException)
                {
                }
                catch (WorkflowParseException ex)
                {
                    profile.Status = $"{workflowName} error: {ex.Message}";
                    AppLogger.LogWarn($"{profile.Name} parse error: {ex.Message}");
                }
                catch (Exception ex)
                {
                    profile.Status = $"{workflowName} error: {ex.Message}";
                    AppLogger.LogError($"{profile.Name} execution error", ex);
                }
                finally
                {
                    tokenSource.Dispose();
                    pauseToken.CancelPendingPause();

                    if (runId == profile.CurrentRunId)
                    {
                        bool wasInterrupted = !tokenSource.IsCancellationRequested &&
                            (profile.Status == "Chưa bật" || profile.Status.Contains("disconnected", StringComparison.OrdinalIgnoreCase));

                        if (string.Equals(profile.CurrentWorkflow, workflowName, StringComparison.OrdinalIgnoreCase))
                        {
                            profile.CurrentWorkflow = string.Empty;
                        }

                        NotifyKpiChanged();

                        if (wasInterrupted && profile.IsEmulator && (SettingData?.AutoRecoverOnCrash ?? true))
                        {
                            _ = TriggerAutoRecoveryAsync(profile, workflowName, scriptText);
                        }
                    }
                }
            }, tokenSource, pauseToken);

            if (!started)
            {
                profile.Status = $"Could not start {workflowName}: previous task busy";
                tokenSource.Dispose();
                pauseToken.CancelPendingPause();
            }
        }

        private async Task TriggerAutoRecoveryAsync(ProfileDetail profile, string workflowName, string scriptText)
        {
            var token = profile.ResetRecoveryToken();
            try
            {
                AppLogger.LogWarn($"[Auto-Recovery] Emulator {profile.Name} crashed or disconnected during {workflowName}. Starting auto-heal...");
                _ = NotificationService.Instance.NotifyAsync($"⚠️ Máy <b>{profile.Name}</b> bị văng/mất kết nối khi chạy kịch bản <i>{workflowName}</i>. Đang tự động hồi phục...", profile.Name, SettingData);

                Application.Current?.Dispatcher?.Invoke(() =>
                {
                    profile.Status = "Auto-recovering: Khởi động lại...";
                });

                await Task.Delay(3000, token);

                // Relaunch emulator
                if (profile.DeviceType == "MuMu Player")
                {
                    AdbResolver.LaunchMuMuPlayer(profile.Index);
                }
                else if (profile.DeviceType == "LDPlayer" && File.Exists(LDPlayer.PathLd))
                {
                    LDPlayer.Open("index", profile.Index.ToString());
                }

                // Poll for online (up to 30 attempts x 2s = 60s)
                bool recovered = false;
                for (int i = 0; i < 30; i++)
                {
                    token.ThrowIfCancellationRequested();
                    await Task.Delay(2000, token);
                    await ScreenCaptureService.TryAutoReconnectAsync(profile, token);
                    if (!profile.IsOnline && (i % 3 == 0))
                    {
                        await ScanAllDevicesAsync();
                    }
                    if (profile.IsOnline)
                    {
                        recovered = true;
                        break;
                    }
                }

                token.ThrowIfCancellationRequested();

                if (recovered)
                {
                    AppLogger.LogInfo($"[Auto-Recovery] Emulator {profile.Name} is back online! Waiting 5s for apps to initialize before resuming {workflowName}...");
                    Application.Current?.Dispatcher?.Invoke(() =>
                    {
                        profile.Status = "Online. Resuming in 5s...";
                    });
                    await Task.Delay(5000, token);
                    token.ThrowIfCancellationRequested();

                    _ = NotificationService.Instance.NotifyAsync($"✅ Máy <b>{profile.Name}</b> đã phục hồi thành công và tiếp tục chạy kịch bản <i>{workflowName}</i>!", profile.Name, SettingData);

                    StartWorkflow(profile, workflowName, scriptText);
                }
                else
                {
                    AppLogger.LogWarn($"[Auto-Recovery] Emulator {profile.Name} failed to come back online after 60s.");
                    Application.Current?.Dispatcher?.Invoke(() =>
                    {
                        profile.Status = "Chưa bật";
                    });
                    _ = NotificationService.Instance.NotifyAsync($"❌ Máy <b>{profile.Name}</b> tự động phục hồi thất bại (hết thời gian chờ 60s).", profile.Name, SettingData);
                }
            }
            catch (OperationCanceledException)
            {
                AppLogger.LogInfo($"[Auto-Recovery] Auto-recovery for {profile.Name} cancelled by user.");
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"TriggerAutoRecoveryAsync failed for {profile.Name}", ex);
            }
        }



        private static bool IsProfileOpen(ProfileDetail profile)
        {
            if (profile == null) return false;
            if (profile.Status.Contains("closed", StringComparison.OrdinalIgnoreCase) ||
                profile.Status.Contains("Chưa bật", StringComparison.OrdinalIgnoreCase) ||
                profile.Status.Contains("disconnected", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            return profile.IsOnline || profile.IsLaunching;
        }



        private static bool IsProfileClosed(ProfileDetail profile)

        {

            return !IsProfileOpen(profile);

        }



        private static bool CanCaptureProfile(ProfileDetail profile)

        {

            return ScreenCaptureService.CanCaptureProfile(profile);

        }



        private static bool CanAutomateProfile(ProfileDetail profile)

        {

            return profile != null && CanCaptureProfile(profile);

        }



        private static async Task<bool> DelayAsync(TimeSpan delay, CancellationToken cancellationToken)

        {

            try

            {

                await Task.Delay(delay, cancellationToken);

                return true;

            }

            catch (OperationCanceledException)

            {

                return false;

            }

        }



        private async Task<bool> WaitForScanCycleAsync(PauseTokenSource pauseToken, CancellationToken cancellationToken)

        {

            try

            {

                await pauseToken.Token.PauseIfRequestedAsync(cancellationToken);

                int delayMs = (int)Math.Max(150, Math.Min(3000, (SettingData?.Interval ?? 0.25) * 1000));
                await Task.Delay(delayMs, cancellationToken);

                return true;

            }

            catch (OperationCanceledException)

            {

                return false;

            }

        }



        public Task<Bitmap?> CaptureProfileImageAsync(ProfileDetail profile, CancellationToken cancellationToken)

            => ScreenCaptureService.CaptureScreenAsync(profile, cancellationToken);



        private static Task<Bitmap?> CaptureScreenAsync(ProfileDetail profile, CancellationToken cancellationToken)

            => ScreenCaptureService.CaptureScreenAsync(profile, cancellationToken);



        private ProfileDetail CreateProfile(string? profileName = null)

        {

            var profile = new ProfileDetail { Name = profileName ?? string.Empty, Status = "Created" };

            Application.Current.Dispatcher.Invoke(() => Profiles.Add(profile));

            return profile;

        }



        private void LoadSavedData()

        {

            SettingData = SettingsService.LoadSavedData();

        }



        private static string ResolveWorkflowsDirectory() => SettingsService.ResolveWorkflowsDirectory();



        private static string? TryReadWorkflowFile(string workflowName) => SettingsService.TryReadWorkflowFile(workflowName);



        private static bool WriteWorkflowFile(string workflowName, string content) => SettingsService.WriteWorkflowFile(workflowName, content);



        public string GetWorkflowText(string workflowName)

        {

            var fileContent = TryReadWorkflowFile(workflowName);

            if (!string.IsNullOrWhiteSpace(fileContent))

            {

                if (string.Equals(workflowName, "Arena", StringComparison.OrdinalIgnoreCase))

                {

                    SettingData.ArenaWorkflow = fileContent;

                }

                else if (string.Equals(workflowName, "Skip", StringComparison.OrdinalIgnoreCase))

                {

                    SettingData.SkipWorkflow = fileContent;

                }

                return fileContent;

            }



            return string.Equals(workflowName, "Arena", StringComparison.OrdinalIgnoreCase)

                ? SettingData.ArenaWorkflow

                : SettingData.SkipWorkflow;

        }



        public void RefreshAvailableWorkflows()

        {

            try

            {

                var dir = ResolveWorkflowsDirectory();

                Directory.CreateDirectory(dir);



                var foundNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Skip", "Arena" };



                var files = Directory.GetFiles(dir, "*.*")

                    .Where(f => f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".workflow", StringComparison.OrdinalIgnoreCase));



                foreach (var file in files)

                {

                    var name = Path.GetFileNameWithoutExtension(file);

                    if (!string.IsNullOrWhiteSpace(name))

                    {

                        foundNames.Add(name);

                    }

                }



                WorkflowEditorHelper.EnsureWorkflowImageDirectories(foundNames);



                Application.Current?.Dispatcher?.Invoke(() =>

                {

                    var sorted = foundNames

                        .OrderBy(n => n.Equals("Skip", StringComparison.OrdinalIgnoreCase) ? "0" : (n.Equals("Arena", StringComparison.OrdinalIgnoreCase) ? "1" : n))

                        .ToList();



                    var previous = SelectedWorkflow;



                    // Đồng bộ tại chỗ (in-place) để ComboBox không bị mất ItemsSource và không bị rỗng lựa chọn

                    for (int i = _availableWorkflows.Count - 1; i >= 0; i--)

                    {

                        if (!sorted.Contains(_availableWorkflows[i], StringComparer.OrdinalIgnoreCase))

                        {

                            _availableWorkflows.RemoveAt(i);

                        }

                    }



                    foreach (var name in sorted)

                    {

                        if (!_availableWorkflows.Contains(name, StringComparer.OrdinalIgnoreCase))

                        {

                            _availableWorkflows.Add(name);

                        }

                    }



                    if (!string.IsNullOrWhiteSpace(previous) && _availableWorkflows.Contains(previous))

                    {

                        _selectedWorkflow = previous;

                    }

                    else if (!string.IsNullOrWhiteSpace(SettingData?.LastWorkflow) && _availableWorkflows.Contains(SettingData.LastWorkflow))
                    {
                        _selectedWorkflow = SettingData.LastWorkflow;
                    }
                    else if (_availableWorkflows.Count > 0)
                    {
                        _selectedWorkflow = _availableWorkflows[0];
                    }



                    OnPropertyChanged(nameof(SelectedWorkflow));

                });

            }

            catch (Exception ex)

            {

                AppLogger.LogError("Error in RefreshAvailableWorkflows", ex);

            }

        }



        public bool SaveWorkflow(string workflowName, string content)
        {
            if (string.IsNullOrWhiteSpace(workflowName)) return false;

            if (!SettingsService.IsValidWorkflowName(workflowName))
            {
                throw new InvalidOperationException($"Tên workflow '{workflowName}' không hợp lệ.");
            }

            if (!WorkflowEditorHelper.ValidateSyntax(content, out string syntaxError))
            {
                throw new InvalidOperationException(syntaxError);
            }

            bool written = WriteWorkflowFile(workflowName, content);
            if (!written)
            {
                return false;
            }

            WorkflowEditorHelper.EnsureWorkflowImageDirectories(new[] { workflowName });

            if (string.Equals(workflowName, "Arena", StringComparison.OrdinalIgnoreCase))
            {
                SettingData.ArenaWorkflow = content;
            }
            else if (string.Equals(workflowName, "Skip", StringComparison.OrdinalIgnoreCase))
            {
                SettingData.SkipWorkflow = content;
            }

            SaveData();
            RefreshAvailableWorkflows();

            // Hot-reload: nếu có máy đang chạy workflow này thì tự động nạp kịch bản mới và tiếp tục chạy ngay lập tức
            RestartRunningWorkflowInstances(workflowName, content);
            return true;
        }

        public bool DeleteWorkflow(string workflowName)
        {
            if (string.IsNullOrWhiteSpace(workflowName)) return false;

            var runningProfiles = Profiles
                .Where(p => string.Equals(p.CurrentWorkflow, workflowName, StringComparison.OrdinalIgnoreCase))
                .ToList();

            foreach (var profile in runningProfiles)
            {
                StopProfile(profile);
            }

            bool deleted = SettingsService.DeleteWorkflowFile(workflowName);
            RefreshAvailableWorkflows();
            NotifyKpiChanged();
            return deleted;
        }



        private void RestartRunningWorkflowInstances(string workflowName, string newScriptText)

        {

            var runningProfiles = Profiles

                .Where(p => p.IsRunning && string.Equals(p.CurrentWorkflow, workflowName, StringComparison.OrdinalIgnoreCase))

                .ToList();



            if (runningProfiles.Count > 0)

            {

                foreach (var profile in runningProfiles)

                {

                    StartWorkflow(profile, workflowName, newScriptText);

                }

                NotifyKpiChanged();

            }

        }



        private void EnsureDefaultWorkflowScripts() => SettingsService.EnsureDefaultWorkflowScripts(SettingData);



        public void SaveData()

        {

            try

            {

                if (_subWindow != null && _subWindow.IsLoaded)

                {

                    _subWindow.SaveStudioBounds();

                }



                SettingsService.SaveData(SettingData);

            }

            catch (Exception ex)

            {

                AppLogger.LogError("Error in SaveData", ex);

            }

        }



        public void InvalidateTemplateCache(string? fileName = null)

            => ImageMatchingService.Instance.InvalidateTemplateCache(fileName);



        public System.Drawing.Point GetLocation(Bitmap screen, string name, int x1 = 0, int y1 = 0, int x2 = 0, int y2 = 0, bool randomclick = true, double percent = 0.9)

            => ImageMatchingService.Instance.GetLocation(screen, name, x1, y1, x2, y2, randomclick, percent);



        public static BitmapSource ConvertBitmap(Bitmap bitmap)

        {

            return Screenshot.ConvertBitmap(bitmap);

        }



        public void Dispose()
        {
            try
            {
                _perfCts?.Cancel();
                _perfCts?.Dispose();
                _perfCts = null;
            }
            catch { }

            ThemeManager.ThemeChanged -= OnThemeChanged;
            ImageMatchingService.Instance.Dispose();
        }

    }

}

