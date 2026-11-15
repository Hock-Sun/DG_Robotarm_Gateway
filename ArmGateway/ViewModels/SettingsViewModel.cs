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

        public AppSettings Settings => _config.Settings;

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

        public SettingsViewModel(AppConfig config, StartupService startup, LogService log)
        {
            _config = config;
            _startup = startup;
            _log = log;
            IsStartupRegistered = _startup.IsRegistered();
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