using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using Hauto.ViewModel;

namespace Hauto.Model
{
    public class SettingData : BaseViewModel
    {
        private string _LastWorkflow = "Skip";
        public string LastWorkflow
        {
            get => _LastWorkflow;
            set
            {
                _LastWorkflow = string.IsNullOrWhiteSpace(value) ? "Skip" : value;
                OnPropertyChanged();
            }
        }

        private string _IgnoredDevices = "192.168.50.10";
        public string IgnoredDevices
        {
            get => _IgnoredDevices;
            set
            {
                _IgnoredDevices = value ?? string.Empty;
                OnPropertyChanged();
            }
        }

        private double _Interval = 1.0;
        public double Interval
        {
            get => _Interval;
            set
            {
                _Interval = value <= 0.05 ? 0.1 : Math.Round(value, 2);
                OnPropertyChanged();
            }
        }

        private string _AdbPath = string.Empty;
        public string AdbPath
        {
            get => _AdbPath;
            set
            {
                _AdbPath = value ?? string.Empty;
                OnPropertyChanged();
            }
        }

        private string _SkipWorkflow = string.Empty;
        public string SkipWorkflow
        {
            get => _SkipWorkflow;
            set
            {
                _SkipWorkflow = value ?? string.Empty;
                OnPropertyChanged();
            }
        }

        private string _ArenaWorkflow = string.Empty;
        public string ArenaWorkflow
        {
            get => _ArenaWorkflow;
            set
            {
                _ArenaWorkflow = value ?? string.Empty;
                OnPropertyChanged();
            }
        }

        private double _WindowLeft;
        public double WindowLeft
        {
            get => _WindowLeft;
            set
            {
                _WindowLeft = value;
                OnPropertyChanged();
            }
        }

        private double _WindowTop;
        public double WindowTop
        {
            get => _WindowTop;
            set
            {
                _WindowTop = value;
                OnPropertyChanged();
            }
        }

        private double _WindowWidth;
        public double WindowWidth
        {
            get => _WindowWidth;
            set
            {
                _WindowWidth = value;
                OnPropertyChanged();
            }
        }

        private double _WindowHeight;
        public double WindowHeight
        {
            get => _WindowHeight;
            set
            {
                _WindowHeight = value;
                OnPropertyChanged();
            }
        }

        private WindowState _WindowState = WindowState.Normal;
        public WindowState WindowState
        {
            get => _WindowState;
            set
            {
                _WindowState = value;
                OnPropertyChanged();
            }
        }

        private double _StudioLeft;
        public double StudioLeft
        {
            get => _StudioLeft;
            set
            {
                _StudioLeft = value;
                OnPropertyChanged();
            }
        }

        private double _StudioTop;
        public double StudioTop
        {
            get => _StudioTop;
            set
            {
                _StudioTop = value;
                OnPropertyChanged();
            }
        }

        private double _StudioWidth;
        public double StudioWidth
        {
            get => _StudioWidth;
            set
            {
                _StudioWidth = value;
                OnPropertyChanged();
            }
        }

        private double _StudioHeight;
        public double StudioHeight
        {
            get => _StudioHeight;
            set
            {
                _StudioHeight = value;
                OnPropertyChanged();
            }
        }

        private WindowState _StudioState = WindowState.Normal;
        public WindowState StudioState
        {
            get => _StudioState;
            set
            {
                _StudioState = value;
                OnPropertyChanged();
            }
        }

        private string _Theme = "Light";
        public string Theme
        {
            get => _Theme;
            set
            {
                _Theme = string.IsNullOrWhiteSpace(value) ? "Light" : value;
                OnPropertyChanged();
            }
        }

        private string _GroupBy = "Không nhóm";
        public string GroupBy
        {
            get => _GroupBy;
            set
            {
                _GroupBy = string.IsNullOrWhiteSpace(value) ? "Không nhóm" : value;
                OnPropertyChanged();
            }
        }

        private Dictionary<string, string> _DeviceGroups = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> DeviceGroups
        {
            get => _DeviceGroups;
            set
            {
                _DeviceGroups = value ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                OnPropertyChanged();
            }
        }

        private List<string> _SelectedDevices = new();
        public List<string> SelectedDevices
        {
            get => _SelectedDevices;
            set
            {
                _SelectedDevices = value ?? new List<string>();
                OnPropertyChanged();
            }
        }

        private bool _AutoRecoverOnCrash = false;
        public bool AutoRecoverOnCrash
        {
            get => _AutoRecoverOnCrash;
            set
            {
                _AutoRecoverOnCrash = value;
                OnPropertyChanged();
            }
        }

        private bool _EnableNotifications = false;
        public bool EnableNotifications
        {
            get => _EnableNotifications;
            set
            {
                _EnableNotifications = value;
                OnPropertyChanged();
            }
        }

        private string _TelegramBotToken = string.Empty;
        public string TelegramBotToken
        {
            get => _TelegramBotToken;
            set
            {
                _TelegramBotToken = value ?? string.Empty;
                OnPropertyChanged();
            }
        }

        private string _TelegramChatId = string.Empty;
        public string TelegramChatId
        {
            get => _TelegramChatId;
            set
            {
                _TelegramChatId = value ?? string.Empty;
                OnPropertyChanged();
            }
        }

        private string _DiscordWebhookUrl = string.Empty;
        public string DiscordWebhookUrl
        {
            get => _DiscordWebhookUrl;
            set
            {
                _DiscordWebhookUrl = value ?? string.Empty;
                OnPropertyChanged();
            }
        }
    }
}
