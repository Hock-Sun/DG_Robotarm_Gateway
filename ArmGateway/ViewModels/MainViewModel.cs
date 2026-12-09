using System;
using System.Linq;
using System.Threading.Tasks;
using ArmGateway.Models;
using ArmGateway.Services;

namespace ArmGateway.ViewModels
{
    /// <summary>
    /// 主 ViewModel：持有所有子 VM 和服务，负责应用级别启动/停止
    /// </summary>
    public class MainViewModel : BaseViewModel, IDisposable
    {
        public AppConfig Config { get; }
        public Models.ArmLibrary.ArmLibrary Library { get; }

        public LogService LogService { get; }
        public ConfigStore ConfigStore { get; }
        public ArmLibraryStore LibraryStore { get; }
        public ArmConnectionManager ArmManager { get; }
        public CommandDispatcher Dispatcher { get; }
        public ActionExecutor Executor { get; }
        public ExternalUdpListener UdpListener { get; }
        public StartupService StartupService { get; }
        public TrayService TrayService { get; }
        public IdleStandbyService IdleStandby { get; }

        public ArmsViewModel ArmsVm { get; }
        public ActionsViewModel ActionsVm { get; }
        public ArmLibraryViewModel LibraryVm { get; }
        public ExternalTriggerViewModel ExternalTriggerVm { get; }
        public TestViewModel TestVm { get; }
        public LogsViewModel LogsVm { get; }
        public SettingsViewModel SettingsVm { get; }
        public AboutViewModel AboutVm { get; }

        private string _statusMessage = "就绪";
        public string StatusMessage
        {
            get => _statusMessage;
            set => SetProperty(ref _statusMessage, value);
        }

        private int _logCount;
        public int LogCount
        {
            get => _logCount;
            set => SetProperty(ref _logCount, value);
        }

        public string StandbyStatusText => IdleStandby.StatusText;
        public string BusyStatusText => Executor.IsExecuting ? $"🔒 运动锁定: {Executor.CurrentActionName}" : "🔓 空闲就绪";

        public RelayCommand SaveConfigCommand { get; }
        public RelayCommand StartAllCommand { get; }
        public RelayCommand StopAllCommand { get; }

        /// <summary>托盘"显示主界面"事件（MainWindow 订阅）</summary>
        public event Action? ShowWindowRequested;
        /// <summary>托盘"退出"事件</summary>
        public event Action? ExitRequested;

        public MainViewModel()
        {
            // 1. 日志 & 配置
            LogService = new LogService();
            ConfigStore = new ConfigStore(LogService);
            ConfigStore.MigrateFromAppDataIfNeeded();
            Config = ConfigStore.Load();
            // 兼容老配置（settings 字段缺失）
            Config.Settings ??= new AppSettings();

            // 2. 机械臂库
            LibraryStore = new ArmLibraryStore(LogService);
            LibraryStore.MigrateFromAppDataIfNeeded();
            Library = LibraryStore.Load();

            // 3. 服务
            ArmManager = new ArmConnectionManager(LogService, () => Library);
            Dispatcher = new CommandDispatcher(LogService);
            Executor = new ActionExecutor(LogService, ArmManager, Dispatcher, () => Library, Config.Settings);
            Executor.BusyStateChanged += () => OnPropertyChanged(nameof(BusyStatusText));
            UdpListener = new ExternalTriggerConfigurator(Config, LogService, Executor).Listener;
            StartupService = new StartupService(LogService);
            TrayService = new TrayService("机械臂联动控制网关", LogService);
            IdleStandby = new IdleStandbyService(Config, Executor, LogService);
            Executor.ActionExecuted += action => IdleStandby.OnActionExecuted(action);
            IdleStandby.StateChanged += () => OnPropertyChanged(nameof(StandbyStatusText));

            // 4. 子 VM
            ArmsVm = new ArmsViewModel(Config, ArmManager, () => Library, ConfigStore, LogService);
            ActionsVm = new ActionsViewModel(Config, Executor, () => Library, Dispatcher);
            LibraryVm = new ArmLibraryViewModel(Library, LibraryStore, LogService);
            ExternalTriggerVm = new ExternalTriggerViewModel(Config.ExternalTrigger, Config.Actions, UdpListener, LogService);
            TestVm = new TestViewModel(Config, Executor, Dispatcher, UdpListener, LogService);
            LogsVm = new LogsViewModel(LogService);
            SettingsVm = new SettingsViewModel(Config, StartupService, LogService, Dispatcher);
            AboutVm = new AboutViewModel();

            // 设置变更自动保存
            SettingsVm.SaveRequested += () =>
            {
                IdleStandby.RefreshSettings();
                SaveConfig();
            };

            // 4. 托盘事件
            TrayService.ShowWindowRequested += () => ShowWindowRequested?.Invoke();
            TrayService.ExitRequested += () => ExitRequested?.Invoke();

            // 5. 日志计数联动
            LogService.Entries.CollectionChanged += (_, _) =>
            {
                LogCount = LogService.Entries.Count;
            };
            LogCount = LogService.Entries.Count;

            // 6. 命令
            SaveConfigCommand = new RelayCommand(_ => SaveConfig());
            StartAllCommand = new RelayCommand(_ => StartAll());
            StopAllCommand = new RelayCommand(_ => StopAll());

            // 7. 启动机械臂
            ArmManager.SyncFromConfig(Config.Arms);
            ArmManager.StartAll();

            // 8. 启动外部 UDP 监听
            ExternalTriggerVm.ApplyStartIfNeeded();

            // 9. 同步开机自启动配置 & 启动空闲待机计时器
            SettingsVm.SyncOnStartup();
            IdleStandby.Start();

            StatusMessage = "已启动";
        }

        private void SaveConfig()
        {
            // 同步机械臂连接
            ArmManager.SyncFromConfig(Config.Arms);

            if (ConfigStore.Save(Config))
            {
                StatusMessage = "配置已保存";
                LogService.Success($"配置已保存到 {ConfigStore.ConfigPath}");
            }
            else
            {
                StatusMessage = "配置保存失败";
            }
        }

        private void StartAll()
        {
            ArmManager.StartAll();
            ExternalTriggerVm.ApplyStartIfNeeded();
            StatusMessage = "已启动所有连接";
        }

        private void StopAll()
        {
            ExternalTriggerVm.Stop();
            ArmManager.StopAll();
            StatusMessage = "已停止所有连接";
        }

        /// <summary>
        /// 软件真正退出时发送沙盘关灯指令（最多等待 2.5 秒，避免阻塞退出）
        /// </summary>
        public void SendExitLightOffBlocking()
        {
            var settings = Config.Settings;
            if (settings == null || !settings.ExitLightOffEnabled || settings.ExitLightOffCommand == null)
                return;

            try
            {
                LogService.Info($"[退出关灯] 正在发送沙盘关灯指令到 {settings.ExitLightOffCommand.TargetIp}:{settings.ExitLightOffCommand.TargetPort}...");
                Task.Run(() => Dispatcher.SendAsync(settings.ExitLightOffCommand)).Wait(2500);
            }
            catch (Exception ex)
            {
                LogService.Warn($"[退出关灯] 发送异常：{ex.Message}");
            }
        }

        public void Dispose()
        {
            IdleStandby.Dispose();
            ExternalTriggerVm.Stop();
            ArmManager.Dispose();
            UdpListener.Dispose();
            TrayService.Dispose();
        }
    }

    /// <summary>
    /// 用于组装 ExternalUdpListener，并提供 ActionId→ActionConfig 的查询回调
    /// </summary>
    internal class ExternalTriggerConfigurator
    {
        public ExternalUdpListener Listener { get; }

        public ExternalTriggerConfigurator(AppConfig config, LogService log, ActionExecutor executor)
        {
            Listener = new ExternalUdpListener(
                config.ExternalTrigger,
                log,
                async (actionId) =>
                {
                    var action = config.Actions.FirstOrDefault(a => a.Id == actionId);
                    if (action == null)
                    {
                        log.Warn($"[外部触发] 未找到 ActionId={actionId} 对应的动作");
                    }
                    else
                    {
                        await executor.ExecuteAsync(action).ConfigureAwait(false);
                    }
                },
                (key) =>
                {
                    var doneKey = config.Settings?.MotionDoneTriggerKey?.Trim();
                    if (!string.IsNullOrEmpty(doneKey) &&
                        string.Equals(key, doneKey, StringComparison.OrdinalIgnoreCase))
                    {
                        executor.NotifyExternalMotionDone();
                        return true;
                    }
                    return false;
                });
        }
    }
}