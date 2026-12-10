using System.Collections.ObjectModel;
using ArmGateway.Models;
using ArmGateway.Services;

namespace ArmGateway.ViewModels
{
    /// <summary>
    /// 系统设置 ViewModel：开机自启动、最小化到托盘等
    /// </summary>
    public class SettingsViewModel : BaseViewModel
    {
        private readonly AppConfig _config;
        private readonly StartupService _startup;
        private readonly LogService _log;
        private readonly CommandDispatcher? _dispatcher;

        public AppSettings Settings => _config.Settings;

        public ObservableCollection<ActionConfig> AvailableActions => _config.Actions;

        public bool AutoStart
        {
            get => _config.Settings.AutoStart;
            set
            {
                if (_config.Settings.AutoStart == value) return;
                _config.Settings.AutoStart = value;
                OnPropertyChanged();
                ApplyAutoStart(value);
            }
        }

        public bool AutoMinimizeToTray
        {
            get => _config.Settings.AutoMinimizeToTray;
            set
            {
                if (_config.Settings.AutoMinimizeToTray == value) return;
                _config.Settings.AutoMinimizeToTray = value;
                OnPropertyChanged();
                SaveRequested?.Invoke();
            }
        }

        public bool AutoStandbyEnabled
        {
            get => _config.Settings.AutoStandbyEnabled;
            set
            {
                if (_config.Settings.AutoStandbyEnabled == value) return;
                _config.Settings.AutoStandbyEnabled = value;
                OnPropertyChanged();
                SaveRequested?.Invoke();
            }
        }

        public int AutoStandbyTimeoutSeconds
        {
            get => _config.Settings.AutoStandbyTimeoutSeconds;
            set
            {
                int normalized = value < 1 ? 1 : value;
                if (_config.Settings.AutoStandbyTimeoutSeconds == normalized) return;
                _config.Settings.AutoStandbyTimeoutSeconds = normalized;
                OnPropertyChanged();
                SaveRequested?.Invoke();
            }
        }

        public string StandbyActionId
        {
            get => _config.Settings.StandbyActionId;
            set
            {
                var normalized = value ?? string.Empty;
                if (_config.Settings.StandbyActionId == normalized) return;
                _config.Settings.StandbyActionId = normalized;
                OnPropertyChanged();
                SaveRequested?.Invoke();
            }
        }

        public bool MotionLockEnabled
        {
            get => _config.Settings.MotionLockEnabled;
            set
            {
                if (_config.Settings.MotionLockEnabled == value) return;
                _config.Settings.MotionLockEnabled = value;
                OnPropertyChanged();
                SaveRequested?.Invoke();
            }
        }

        public int MotionLockTimeoutSeconds
        {
            get => _config.Settings.MotionLockTimeoutSeconds;
            set
            {
                int normalized = value < 1 ? 1 : value;
                if (_config.Settings.MotionLockTimeoutSeconds == normalized) return;
                _config.Settings.MotionLockTimeoutSeconds = normalized;
                OnPropertyChanged();
                SaveRequested?.Invoke();
            }
        }

        private bool _isStartupRegistered;
        public bool IsStartupRegistered
        {
            get => _isStartupRegistered;
            set
            {
                if (SetProperty(ref _isStartupRegistered, value))
                {
                    OnPropertyChanged(nameof(StartupStatusText));
                }
            }
        }

        public string StartupStatusText => _isStartupRegistered ? "已注册" : "未注册";

        public string ExePath { get; } = System.Environment.ProcessPath ?? "(未知)";

        public SettingsViewModel(AppConfig config, StartupService startup, LogService log, CommandDispatcher? dispatcher = null)
        {
            _config = config;
            _startup = startup;
            _log = log;
            _dispatcher = dispatcher;
            _config.Settings.ExitLightOffCommand ??= new DeviceLinkCommand
            {
                Name = "软件退出-沙盘灯光全关",
                DeviceCategory = "沙盘PLC",
                Transport = SyncedTransport.Udp,
                TargetIp = "127.0.0.1",
                TargetPort = 9002,
                DataFormat = SyncedDataFormat.Hex,
                Payload = "01 05 00 00 00 00"
            };
            _config.Settings.ExitLightOffCommand.PropertyChanged += (_, _) => SaveRequested?.Invoke();
            TestExitLightOffCommand = new RelayCommand(async _ => await TestExitLightOffAsync());
            IsStartupRegistered = _startup.IsRegistered();
        }

        public bool ExitLightOffEnabled
        {
            get => _config.Settings.ExitLightOffEnabled;
            set
            {
                if (_config.Settings.ExitLightOffEnabled == value) return;
                _config.Settings.ExitLightOffEnabled = value;
                OnPropertyChanged();
                SaveRequested?.Invoke();
            }
        }

        public DeviceLinkCommand ExitLightOffCommand => _config.Settings.ExitLightOffCommand;

        public RelayCommand TestExitLightOffCommand { get; }

        private string _exitLightOffTestStatus = string.Empty;
        public string ExitLightOffTestStatus
        {
            get => _exitLightOffTestStatus;
            set => SetProperty(ref _exitLightOffTestStatus, value);
        }

        private string _exitLightOffTestStatusColor = "#8B949E";
        public string ExitLightOffTestStatusColor
        {
            get => _exitLightOffTestStatusColor;
            set => SetProperty(ref _exitLightOffTestStatusColor, value);
        }

        private async System.Threading.Tasks.Task TestExitLightOffAsync()
        {
            if (_dispatcher == null)
            {
                ExitLightOffTestStatusColor = "#F85149";
                ExitLightOffTestStatus = "❌ 发送器未初始化";
                return;
            }

            var cmd = ExitLightOffCommand;
            string ip = cmd.TargetIp?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(ip) || cmd.TargetPort < 1 || cmd.TargetPort > 65535)
            {
                ExitLightOffTestStatusColor = "#F85149";
                ExitLightOffTestStatus = "❌ 请填写有效的目标 IP 和端口 (1-65535)";
                return;
            }

            if (string.IsNullOrWhiteSpace(cmd.Payload))
            {
                ExitLightOffTestStatusColor = "#F85149";
                ExitLightOffTestStatus = "❌ 报文内容不能为空";
                return;
            }

            ExitLightOffTestStatusColor = "#58A6FF";
            ExitLightOffTestStatus = $"⏳ 正在通过 {cmd.Transport} 发送到 {ip}:{cmd.TargetPort}...";
            try
            {
                bool ok = await _dispatcher.SendAsync(cmd);
                if (ok)
                {
                    ExitLightOffTestStatusColor = "#3FB950";
                    ExitLightOffTestStatus = $"✅ 测试发送成功 ({cmd.Transport} → {ip}:{cmd.TargetPort})";
                }
                else
                {
                    ExitLightOffTestStatusColor = "#F85149";
                    ExitLightOffTestStatus = $"❌ 发送失败，请到【日志】页查看详细原因";
                }
            }
            catch (System.Exception ex)
            {
                ExitLightOffTestStatusColor = "#F85149";
                ExitLightOffTestStatus = $"❌ 发送异常：{ex.Message}";
            }
        }

        /// <summary>
        /// 启动时同步注册表与配置（修正配置与注册表的不一致）
        /// </summary>
        public void SyncOnStartup()
        {
            // 让注册表与配置保持一致
            _startup.SyncToDesired(_config.Settings.AutoStart);
            IsStartupRegistered = _startup.IsRegistered();
        }

        private void ApplyAutoStart(bool enabled)
        {
            // 立刻应用 + 持久化
            var ok = _startup.SetEnabled(enabled);
            IsStartupRegistered = _startup.IsRegistered();
            if (ok)
            {
                // 触发主 VM 保存配置
                SaveRequested?.Invoke();
            }
        }

        /// <summary>主 VM 订阅：用户改了开关后请求保存</summary>
        public event System.Action? SaveRequested;
    }
}