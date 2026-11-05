using System;
using System.Drawing;
using System.Threading;
using AdvancedSharpAdbClient;
using Auto_LDPlayer;
using Emgu.CV;
using Newtonsoft.Json;
using Hauto.Model;
using Hauto.ViewModel;

namespace Hauto.Workflow
{
    public enum WorkflowSignal
    {
        None,
        ContinueLoop,
        Break,
        Stop
    }

    public sealed class WorkflowRunContext
    {
        public WorkflowRunContext(ProfileDetail profile, PauseTokenSource pauseToken, CancellationToken cancellationToken, string workflowName = "")
        {
            Profile = profile;
            PauseToken = pauseToken;
            CancellationToken = cancellationToken;
            WorkflowName = workflowName;
        }

        public ProfileDetail Profile { get; }
        public PauseTokenSource PauseToken { get; }
        public CancellationToken CancellationToken { get; }
        public string WorkflowName { get; }
        public Bitmap? CurrentScreen { get; set; }

        private Mat? _currentScreenMat;
        public Mat? CurrentScreenMat
        {
            get => _currentScreenMat;
            set
            {
                if (!ReferenceEquals(_currentScreenMat, value))
                {
                    _currentScreenGrayMat?.Dispose();
                    _currentScreenGrayMat = null;
                    _currentScreenMat = value;
                }
            }
        }

        private Mat? _currentScreenGrayMat;
        public Mat? CurrentScreenGrayMat
        {
            get
            {
                if (_currentScreenGrayMat == null && _currentScreenMat != null && !_currentScreenMat.IsEmpty)
                {
                    _currentScreenGrayMat = LDPlayer.EnsureGrayMat(_currentScreenMat);
                }
                return _currentScreenGrayMat;
            }
        }

        public bool IsScanning { get; set; }
        public bool ActionExecutedInScan { get; set; }
        public System.Drawing.Point? LastFoundPoint { get; set; }
        public bool StopRequested { get; set; }
        public string? StopReason { get; set; }
        public bool HasCustomStatus { get; set; }
        public string? LastStatusTemplate { get; set; }
        public bool ArenaNeedRefresh { get; set; }

        public void InvalidateScreen()
        {
            _currentScreenGrayMat?.Dispose();
            _currentScreenGrayMat = null;
            _currentScreenMat = null;
            CurrentScreen = null;
        }

        public int ConsecutiveCaptureFailures { get; set; }
        public const int MaxCaptureFailures = 5;

        public bool RecordCaptureResult(bool success)
        {
            if (success)
            {
                ConsecutiveCaptureFailures = 0;
                return true;
            }

            ConsecutiveCaptureFailures++;
            if (ConsecutiveCaptureFailures >= MaxCaptureFailures)
            {
                Profile.Status = Profile.IsEmulator ? "Chưa bật" : "Disconnected (Stopped)";
                Profile.Device = null;
                Profile.Client = null;
                Profile.CurrentWorkflow = string.Empty;
                Hauto.Core.AppLogger.LogWarn($"Profile {Profile.Name} ({Profile.Serial}) exceeded max capture attempts ({MaxCaptureFailures}). Stopping workflow and setting status to {Profile.Status}.");
                return false;
            }

            Profile.Status = $"reconnecting ({ConsecutiveCaptureFailures}/{MaxCaptureFailures})...";
            return true;
        }

        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, double> _variables = new(StringComparer.OrdinalIgnoreCase);

        public double GetVariable(string name, double defaultValue = 0) =>
            _variables.TryGetValue(name, out var val) ? val : defaultValue;

        public double SetVariable(string name, double value) =>
            _variables[name] = value;

        public double IncrementVariable(string name, double amount = 1) =>
            _variables.AddOrUpdate(name, amount, (_, old) => old + amount);

        public string InterpolateVariables(string template)
        {
            if (string.IsNullOrEmpty(template) || !template.Contains('{'))
            {
                return template;
            }
            return System.Text.RegularExpressions.Regex.Replace(template, @"\{([a-zA-Z0-9_]+)\}", match =>
            {
                string key = match.Groups[1].Value;
                if (_variables.TryGetValue(key, out var val))
                {
                    return val.ToString("G", System.Globalization.CultureInfo.InvariantCulture);
                }
                return "0";
            });
        }
    }

    public enum WorkflowSearchRegionKind
    {
        Auto,
        Full,
        Custom
    }

    public readonly struct WorkflowSearchRegion
    {
        private WorkflowSearchRegion(WorkflowSearchRegionKind kind, Rectangle? rectangle)
        {
            Kind = kind;
            Rectangle = rectangle;
        }

        public WorkflowSearchRegionKind Kind { get; }
        public Rectangle? Rectangle { get; }

        public static WorkflowSearchRegion Auto { get; } = new(WorkflowSearchRegionKind.Auto, null);
        public static WorkflowSearchRegion Full { get; } = new(WorkflowSearchRegionKind.Full, null);
        public static WorkflowSearchRegion Custom(Rectangle rectangle) => new(WorkflowSearchRegionKind.Custom, rectangle);
    }

    public sealed class ImageTemplateMetadata
    {
        [JsonProperty("crop")]
        public CropCoordinates? Crop { get; set; }

        [JsonProperty("searchPadding")]
        public int SearchPadding { get; set; }
    }

    public sealed class CropCoordinates
    {
        [JsonProperty("x1")]
        public int X1 { get; set; }

        [JsonProperty("y1")]
        public int Y1 { get; set; }

        [JsonProperty("x2")]
        public int X2 { get; set; }

        [JsonProperty("y2")]
        public int Y2 { get; set; }

        public bool IsValid => X1 != X2 && Y1 != Y2;
    }

    public readonly struct AdbConnectResult
    {
        private AdbConnectResult(bool success, string status, AdbClient? client, DeviceData? device)
        {
            Success = success;
            Status = status;
            Client = client;
            Device = device;
        }

        public bool Success { get; }
        public string Status { get; }
        public AdbClient? Client { get; }
        public DeviceData? Device { get; }

        public static AdbConnectResult Connected(AdbClient client, DeviceData device) => new(true, "connected", client, device);
        public static AdbConnectResult Failed(string status) => new(false, status, null, null);
    }
}
