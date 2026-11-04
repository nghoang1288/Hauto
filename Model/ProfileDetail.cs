using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using AdvancedSharpAdbClient;
using Hauto.Core;
using Hauto.ViewModel;

namespace Hauto.Model
{
    public class ProfileDetail : BaseViewModel, IDisposable
    {
        private static readonly SolidColorBrush RunBgBrush = CreateFrozenBrush(0x13, 0x2E, 0x24);
        private static readonly SolidColorBrush RunBorderBrush = CreateFrozenBrush(0x05, 0x96, 0x69);
        private static readonly SolidColorBrush RunFgBrush = CreateFrozenBrush(0x34, 0xD3, 0x99);
        private static readonly SolidColorBrush RunDotBrush = CreateFrozenBrush(0x10, 0xB9, 0x81);

        private static readonly SolidColorBrush PauseBgBrush = CreateFrozenBrush(0x36, 0x24, 0x08);
        private static readonly SolidColorBrush PauseBorderBrush = CreateFrozenBrush(0xD9, 0x77, 0x06);
        private static readonly SolidColorBrush PauseFgBrush = CreateFrozenBrush(0xFB, 0xBF, 0x24);
        private static readonly SolidColorBrush PauseDotBrush = CreateFrozenBrush(0xF5, 0x9E, 0x0B);

        private static readonly SolidColorBrush ErrorBgBrush = CreateFrozenBrush(0x3F, 0x14, 0x14);
        private static readonly SolidColorBrush ErrorBorderBrush = CreateFrozenBrush(0xDC, 0x26, 0x26);
        private static readonly SolidColorBrush ErrorFgBrush = CreateFrozenBrush(0xF8, 0x71, 0x71);
        private static readonly SolidColorBrush ErrorDotBrush = CreateFrozenBrush(0xEF, 0x44, 0x44);

        private static readonly SolidColorBrush IdleBgBrush = CreateFrozenBrush(0x20, 0x20, 0x24);
        private static readonly SolidColorBrush IdleBorderBrush = CreateFrozenBrush(0x3F, 0x3F, 0x46);
        private static readonly SolidColorBrush IdleFgBrush = CreateFrozenBrush(0xA1, 0xA1, 0xAA);
        private static readonly SolidColorBrush IdleDotBrush = CreateFrozenBrush(0x71, 0x71, 0x7A);

        private static SolidColorBrush CreateFrozenBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private bool _IsSelected;
        public bool IsSelected
        {
            get => _IsSelected;
            set
            {
                if (_IsSelected == value) return;
                _IsSelected = value;
                OnPropertyChanged();
            }
        }

        public string RunningWorkflowDisplay => string.IsNullOrWhiteSpace(_CurrentWorkflow) ? "—" : _CurrentWorkflow;

        [Newtonsoft.Json.JsonIgnore]
        public int ConsecutiveOfflineScans { get; set; }

        private int _Index;
        public int Index
        {
            get => _Index;
            set
            {
                if (_Index == value) return;
                _Index = value;
                OnPropertyChanged();
            }
        }

        private string _Name = string.Empty;
        public string Name
        {
            get => _Name;
            set
            {
                if (_Name == value) return;
                _Name = value;
                OnPropertyChanged();
            }
        }

        private string _GroupName = "Mặc định";
        public string GroupName
        {
            get => _GroupName;
            set
            {
                var trimmed = string.IsNullOrWhiteSpace(value) ? "Mặc định" : value.Trim();
                if (_GroupName == trimmed) return;
                _GroupName = trimmed;
                OnPropertyChanged();
            }
        }

        private string _Serial = string.Empty;
        public string Serial
        {
            get => _Serial;
            set
            {
                if (_Serial == value) return;
                _Serial = value;
                OnPropertyChanged();
            }
        }

        private string _DeviceType = "Emulator";
        public string DeviceType
        {
            get => _DeviceType;
            set
            {
                if (_DeviceType == value) return;
                _DeviceType = value;
                OnPropertyChanged();
            }
        }

        private string _Endpoint = string.Empty;
        public string Endpoint
        {
            get => _Endpoint;
            set
            {
                if (_Endpoint == value) return;
                _Endpoint = value;
                OnPropertyChanged();
            }
        }

        private string _Model = string.Empty;
        public string Model
        {
            get => _Model;
            set
            {
                if (_Model == value) return;
                _Model = value;
                OnPropertyChanged();
            }
        }

        private bool _IsEmulator = true;
        public bool IsEmulator
        {
            get => _IsEmulator;
            set
            {
                if (_IsEmulator == value) return;
                _IsEmulator = value;
                OnPropertyChanged();
            }
        }

        private string _CpuUsage = "—";
        public string CpuUsage
        {
            get => _CpuUsage;
            set
            {
                var val = value ?? "—";
                if (_CpuUsage == val) return;
                _CpuUsage = val;
                OnPropertyChanged();
            }
        }

        private string _RamUsage = "—";
        public string RamUsage
        {
            get => _RamUsage;
            set
            {
                var val = value ?? "—";
                if (_RamUsage == val) return;
                _RamUsage = val;
                OnPropertyChanged();
            }
        }

        private double _CpuPercent = 0.0;
        public double CpuPercent
        {
            get => _CpuPercent;
            set
            {
                if (Math.Abs(_CpuPercent - value) < 0.001) return;
                _CpuPercent = value;
                OnPropertyChanged();
            }
        }

        private double _RamMb = 0.0;
        public double RamMb
        {
            get => _RamMb;
            set
            {
                if (Math.Abs(_RamMb - value) < 0.01) return;
                _RamMb = value;
                OnPropertyChanged();
            }
        }

        private string _CurrentWorkflow = string.Empty;
        public string CurrentWorkflow
        {
            get => _CurrentWorkflow;
            set
            {
                if (string.Equals(_CurrentWorkflow, value, StringComparison.Ordinal)) return;
                _CurrentWorkflow = value ?? string.Empty;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsRunning));
                OnPropertyChanged(nameof(RunningWorkflowDisplay));
                RefreshStatusBrushes();
                OnPropertyChanged(nameof(GroupStatusCategory));
            }
        }

        private string _Status = string.Empty;
        public string Status
        {
            get => _Status;
            set
            {
                if (string.Equals(_Status, value, StringComparison.Ordinal)) return;
                bool prevIsOnline = IsOnline;
                bool prevIsLaunching = IsLaunching;
                bool prevIsError = IsError;
                bool prevIsPaused = IsPaused;
                string prevCategory = GroupStatusCategory;

                _Status = value ?? string.Empty;
                OnPropertyChanged();
                OnPropertyChanged(nameof(DisplayStatus));

                bool nowIsOnline = IsOnline;
                bool nowIsLaunching = IsLaunching;
                bool nowIsError = IsError;
                bool nowIsPaused = IsPaused;
                string nowCategory = GroupStatusCategory;

                if (prevIsOnline != nowIsOnline)
                {
                    OnPropertyChanged(nameof(IsOnline));
                    OnPropertyChanged(nameof(CanLaunch));
                    OnPropertyChanged(nameof(ActiveActionsVisibility));
                    OnPropertyChanged(nameof(LaunchButtonVisibility));
                }

                if (prevIsLaunching != nowIsLaunching)
                {
                    OnPropertyChanged(nameof(IsLaunching));
                    OnPropertyChanged(nameof(CanClickLaunch));
                    OnPropertyChanged(nameof(LaunchButtonIcon));
                    OnPropertyChanged(nameof(LaunchButtonText));
                }

                if (prevIsError != nowIsError)
                {
                    OnPropertyChanged(nameof(IsError));
                }

                if (prevIsPaused != nowIsPaused)
                {
                    OnPropertyChanged(nameof(IsPaused));
                }

                if (!string.Equals(prevCategory, nowCategory, StringComparison.Ordinal))
                {
                    OnPropertyChanged(nameof(GroupStatusCategory));
                    OnPropertyChanged(nameof(StatusBadgeBackground));
                    OnPropertyChanged(nameof(StatusBadgeBorder));
                    OnPropertyChanged(nameof(StatusBadgeForeground));
                    OnPropertyChanged(nameof(StatusDotBrush));
                }
            }
        }

        public string DisplayStatus => string.IsNullOrWhiteSpace(_Status) ? "Idle" : _Status;

        public bool IsOnline => Device != null && Device.State == DeviceState.Online &&
                                !string.Equals(_Status, "closed", StringComparison.OrdinalIgnoreCase) &&
                                !string.Equals(_Status, "Chưa bật", StringComparison.OrdinalIgnoreCase) &&
                                !_Status.StartsWith("Đang bật", StringComparison.OrdinalIgnoreCase) &&
                                !_Status.StartsWith("Opening", StringComparison.OrdinalIgnoreCase) &&
                                !_Status.Contains("disconnect", StringComparison.OrdinalIgnoreCase) &&
                                !_Status.Contains("offline", StringComparison.OrdinalIgnoreCase);

        public bool CanLaunch => !IsOnline;

        public bool IsLaunching => _Status.StartsWith("Đang bật", StringComparison.OrdinalIgnoreCase) ||
                                   _Status.StartsWith("Opening", StringComparison.OrdinalIgnoreCase);

        public bool CanClickLaunch => !IsLaunching;

        public string LaunchButtonIcon => IsLaunching ? "⏳" : "🚀";

        public string LaunchButtonText => IsLaunching ? "Đang bật..." : "Bật máy";

        public Visibility LaunchButtonVisibility => CanLaunch ? Visibility.Visible : Visibility.Collapsed;

        public Visibility ActiveActionsVisibility => IsOnline ? Visibility.Visible : Visibility.Collapsed;

        public bool IsTaskActive => _Task != null && !_Task.IsCompleted;

        public bool IsRunning
        {
            get
            {
                if (IsTaskActive) return true;
                if (!string.IsNullOrWhiteSpace(_CurrentWorkflow)) return true;
                return false;
            }
        }

        public bool IsError
        {
            get
            {
                if (string.IsNullOrWhiteSpace(_Status)) return false;
                if (string.Equals(_Status, "Chưa bật", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(_Status, "closed", StringComparison.OrdinalIgnoreCase) ||
                    _Status.StartsWith("Đang bật", StringComparison.OrdinalIgnoreCase) ||
                    _Status.StartsWith("Opening", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
                return (_Status.Contains("error", StringComparison.OrdinalIgnoreCase) && !_Status.Contains("retry", StringComparison.OrdinalIgnoreCase)) ||
                       _Status.Contains("not connected", StringComparison.OrdinalIgnoreCase) ||
                       _Status.Contains("offline", StringComparison.OrdinalIgnoreCase) ||
                       _Status.Contains("unauthorized", StringComparison.OrdinalIgnoreCase);
            }
        }

        public bool IsPaused
        {
            get
            {
                if (string.IsNullOrWhiteSpace(_Status)) return false;
                return _Status.Contains("pause", StringComparison.OrdinalIgnoreCase);
            }
        }

        public string GroupStatusCategory
        {
            get
            {
                if (IsRunning) return "Đang chạy (Running)";
                if (IsLaunching) return "Đang khởi động (Launching)";
                if (IsPaused) return "Tạm dừng (Paused)";
                if (!IsOnline || string.Equals(_Status, "Chưa bật", StringComparison.OrdinalIgnoreCase) || string.Equals(_Status, "closed", StringComparison.OrdinalIgnoreCase)) return "Chưa bật (Offline / Closed)";
                if (IsError) return "Lỗi / Mất kết nối (Error)";
                return "Đang rảnh (Idle / Connected)";
            }
        }

        public Brush StatusBadgeBackground =>
            GetThemeBrush(IsError ? "BadgeErrorBgBrush" : (IsLaunching ? "BadgePauseBgBrush" : (IsPaused ? "BadgePauseBgBrush" : (IsRunning ? "BadgeRunBgBrush" : "BadgeIdleBgBrush"))),
                          IsError ? ErrorBgBrush : (IsLaunching ? PauseBgBrush : (IsPaused ? PauseBgBrush : (IsRunning ? RunBgBrush : IdleBgBrush))));

        public Brush StatusBadgeBorder =>
            GetThemeBrush(IsError ? "BadgeErrorBorderBrush" : (IsLaunching ? "BadgePauseBorderBrush" : (IsPaused ? "BadgePauseBorderBrush" : (IsRunning ? "BadgeRunBorderBrush" : "BadgeIdleBorderBrush"))),
                          IsError ? ErrorBorderBrush : (IsLaunching ? PauseBorderBrush : (IsPaused ? PauseBorderBrush : (IsRunning ? RunBorderBrush : IdleBorderBrush))));

        public Brush StatusBadgeForeground =>
            GetThemeBrush(IsError ? "BadgeErrorFgBrush" : (IsLaunching ? "BadgePauseFgBrush" : (IsPaused ? "BadgePauseFgBrush" : (IsRunning ? "BadgeRunFgBrush" : "BadgeIdleFgBrush"))),
                          IsError ? ErrorFgBrush : (IsLaunching ? PauseFgBrush : (IsPaused ? PauseFgBrush : (IsRunning ? RunFgBrush : IdleFgBrush))));

        public Brush StatusDotBrush =>
            GetThemeBrush(IsError ? "BadgeErrorDotBrush" : (IsLaunching ? "BadgePauseDotBrush" : (IsPaused ? "BadgePauseDotBrush" : (IsRunning ? "BadgeRunDotBrush" : "BadgeIdleDotBrush"))),
                          IsError ? ErrorDotBrush : (IsLaunching ? PauseDotBrush : (IsPaused ? PauseDotBrush : (IsRunning ? RunDotBrush : IdleDotBrush))));

        public void RefreshStatusBrushes()
        {
            OnPropertyChanged(nameof(StatusBadgeBackground));
            OnPropertyChanged(nameof(StatusBadgeBorder));
            OnPropertyChanged(nameof(StatusBadgeForeground));
            OnPropertyChanged(nameof(StatusDotBrush));
            OnPropertyChanged(nameof(IsOnline));
            OnPropertyChanged(nameof(CanLaunch));
            OnPropertyChanged(nameof(IsLaunching));
            OnPropertyChanged(nameof(CanClickLaunch));
            OnPropertyChanged(nameof(LaunchButtonIcon));
            OnPropertyChanged(nameof(LaunchButtonText));
            OnPropertyChanged(nameof(LaunchButtonVisibility));
            OnPropertyChanged(nameof(ActiveActionsVisibility));
        }

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Brush> _themeBrushCache = new();

        public static void ClearThemeBrushCache()
        {
            _themeBrushCache.Clear();
        }

        private static Brush GetThemeBrush(string key, Brush fallback)
        {
            if (_themeBrushCache.TryGetValue(key, out var cached))
            {
                return cached;
            }

            if (System.Windows.Application.Current != null &&
                System.Windows.Application.Current.TryFindResource(key) is Brush brush)
            {
                if (brush.CanFreeze && !brush.IsFrozen)
                {
                    try { brush.Freeze(); } catch { }
                }
                _themeBrushCache[key] = brush;
                return brush;
            }
            _themeBrushCache[key] = fallback;
            return fallback;
        }

        private string _Username = string.Empty;
        public string Username
        {
            get => _Username;
            set
            {
                if (_Username == value) return;
                _Username = value;
                OnPropertyChanged();
            }
        }

        private AdbClient? _Client;
        public AdbClient? Client
        {
            get => _Client;
            set
            {
                if (!ReferenceEquals(_Client, value))
                {
                    DisposeFramebuffer();
                    _Client = value;
                    OnPropertyChanged();
                }
            }
        }

        private static bool IsSameDevice(DeviceData? a, DeviceData? b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null) return false;
            return string.Equals(a.Serial, b.Serial, StringComparison.OrdinalIgnoreCase) &&
                   a.State == b.State &&
                   string.Equals(a.Model, b.Model, StringComparison.Ordinal) &&
                   string.Equals(a.Product, b.Product, StringComparison.Ordinal);
        }

        private DeviceData? _Device;
        public DeviceData? Device
        {
            get => _Device;
            set
            {
                if (!IsSameDevice(_Device, value))
                {
                    DisposeFramebuffer();
                    _Device = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(IsOnline));
                    OnPropertyChanged(nameof(CanLaunch));
                    OnPropertyChanged(nameof(IsLaunching));
                    OnPropertyChanged(nameof(CanClickLaunch));
                    OnPropertyChanged(nameof(LaunchButtonIcon));
                    OnPropertyChanged(nameof(LaunchButtonText));
                    OnPropertyChanged(nameof(LaunchButtonVisibility));
                    OnPropertyChanged(nameof(ActiveActionsVisibility));
                    OnPropertyChanged(nameof(GroupStatusCategory));
                }
                else
                {
                    _Device = value;
                }
            }
        }

        private readonly object _framebufferLock = new();
        private Framebuffer? _framebuffer;
        public Framebuffer? Framebuffer
        {
            get
            {
                lock (_framebufferLock)
                {
                    return _framebuffer;
                }
            }
            set
            {
                Framebuffer? oldFb = null;
                lock (_framebufferLock)
                {
                    if (!ReferenceEquals(_framebuffer, value))
                    {
                        oldFb = _framebuffer;
                        _framebuffer = value;
                    }
                }
                if (oldFb != null)
                {
                    _ = Task.Run(async () =>
                    {
                        bool acquired = false;
                        try
                        {
                            acquired = await CaptureLock.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
                            if (acquired)
                            {
                                oldFb.Dispose();
                            }
                        }
                        catch { }
                        finally
                        {
                            if (acquired)
                            {
                                try { CaptureLock.Release(); } catch { }
                            }
                        }
                    });
                }
            }
        }

        [Newtonsoft.Json.JsonIgnore]
        public SemaphoreSlim CaptureLock { get; } = new(1, 1);

        [Newtonsoft.Json.JsonIgnore]
        private CancellationTokenSource? _recoveryCts;

        [Newtonsoft.Json.JsonIgnore]
        public CancellationTokenSource? RecoveryCts => _recoveryCts;

        public CancellationToken ResetRecoveryToken()
        {
            CancelRecovery();
            _recoveryCts = new CancellationTokenSource();
            return _recoveryCts.Token;
        }

        public void CancelRecovery()
        {
            try
            {
                if (_recoveryCts != null && !_recoveryCts.IsCancellationRequested)
                {
                    _recoveryCts.Cancel();
                }
                _recoveryCts?.Dispose();
            }
            catch { }
            finally
            {
                _recoveryCts = null;
            }
        }

        private Emgu.CV.Mat? _rawCaptureMat;
        private readonly object _rawMatLock = new();

        public Emgu.CV.Mat GetOrCreateRawMat(int width, int height, Emgu.CV.CvEnum.DepthType depth, int channels)
        {
            lock (_rawMatLock)
            {
                if (_rawCaptureMat == null || _rawCaptureMat.Width != width || _rawCaptureMat.Height != height || _rawCaptureMat.NumberOfChannels != channels)
                {
                    _rawCaptureMat?.Dispose();
                    _rawCaptureMat = new Emgu.CV.Mat(height, width, depth, channels);
                }
                return _rawCaptureMat;
            }
        }

        public void DisposeRawCaptureMat()
        {
            lock (_rawMatLock)
            {
                _rawCaptureMat?.Dispose();
                _rawCaptureMat = null;
            }
        }

        public void DisposeFramebuffer()
        {
            Framebuffer? toDispose = null;
            lock (_framebufferLock)
            {
                toDispose = _framebuffer;
                _framebuffer = null;
            }

            if (toDispose != null)
            {
                _ = Task.Run(async () =>
                {
                    bool acquired = false;
                    try
                    {
                        acquired = await CaptureLock.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
                        if (acquired)
                        {
                            toDispose.Dispose();
                        }
                        else
                        {
                            AppLogger.LogWarn($"DisposeFramebuffer: CaptureLock timeout (2s) on {Name}, skipping dispose to prevent crash.");
                        }
                    }
                    catch (ObjectDisposedException) { }
                    catch (Exception ex)
                    {
                        AppLogger.LogWarn($"DisposeFramebuffer error on {Name}: {ex.Message}");
                    }
                    finally
                    {
                        if (acquired)
                        {
                            try
                            {
                                CaptureLock.Release();
                            }
                            catch (ObjectDisposedException) { }
                        }
                    }
                });
            }
        }

        public void Dispose()
        {
            try
            {
                CancelRecovery();
                StopTask();

                try
                {
                    if (!CaptureLock.Wait(500))
                    {
                        AppLogger.LogWarn($"ProfileDetail.Dispose: CaptureLock busy on {Name}, forcing cleanup.");
                    }
                }
                catch (ObjectDisposedException) { }

                lock (_framebufferLock)
                {
                    _framebuffer?.Dispose();
                    _framebuffer = null;
                }

                DisposeRawCaptureMat();

                try
                {
                    CaptureLock.Dispose();
                }
                catch (ObjectDisposedException) { }
            }
            catch (Exception ex)
            {
                AppLogger.LogWarn($"ProfileDetail.Dispose error on {Name}: {ex.Message}");
            }
        }
    }
}
