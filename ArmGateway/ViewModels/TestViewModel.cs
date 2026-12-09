using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ArmGateway.Models;
using ArmGateway.Services;

namespace ArmGateway.ViewModels
{
    /// <summary>
    /// 联调测试页 ViewModel：
    /// 1. 触发各个机械臂的动作（支持整套动作与仅测外设联动）
    /// 2. 联动的发送数据单项/批量测试
    /// 3. 外部中控 UDP 模拟发包
    /// 4. 现场快速自定义外设通信测试
    /// 5. 实时通信与执行日志监视
    /// </summary>
    public class TestViewModel : BaseViewModel
    {
        private readonly AppConfig _config;
        private readonly ActionExecutor _executor;
        private readonly CommandDispatcher _dispatcher;
        private readonly ExternalUdpListener _listener;
        private readonly LogService _log;

        public AppConfig Config => _config;
        public LogService Log => _log;

        /// <summary>所有动作包装列表</summary>
        public ObservableCollection<ActionTestItemViewModel> ActionItems { get; } = new();

        private ActionTestItemViewModel? _selectedActionItem;
        public ActionTestItemViewModel? SelectedActionItem
        {
            get => _selectedActionItem;
            set
            {
                if (SetProperty(ref _selectedActionItem, value))
                {
                    OnPropertyChanged(nameof(HasSelectedAction));
                    RefreshSelectedActionLinks();
                }
            }
        }

        public bool HasSelectedAction => _selectedActionItem != null;

        /// <summary>当前选中动作下的联动设备测试项</summary>
        public ObservableCollection<DeviceLinkTestItemViewModel> SelectedActionLinks { get; } = new();

        /// <summary>外部中控快捷触发项列表</summary>
        public ObservableCollection<ExternalTriggerMapping> TriggerMappings => _config.ExternalTrigger.Mappings;

        // ────── 模拟中控发包参数 ──────
        private string _simulatedTriggerInput = "亚洲";
        public string SimulatedTriggerInput
        {
            get => _simulatedTriggerInput;
            set => SetProperty(ref _simulatedTriggerInput, value);
        }

        private int _simulatedTriggerPort = 9000;
        public int SimulatedTriggerPort
        {
            get => _simulatedTriggerPort;
            set => SetProperty(ref _simulatedTriggerPort, value);
        }

        private string _simulatorStatus = "就绪 (可向本网关 UDP 端口模拟发包)";
        public string SimulatorStatus
        {
            get => _simulatorStatus;
            set => SetProperty(ref _simulatorStatus, value);
        }

        // ────── 快捷自定义测试发包 ──────
        private string _customTargetIp = "192.168.103.144";
        public string CustomTargetIp
        {
            get => _customTargetIp;
            set => SetProperty(ref _customTargetIp, value);
        }

        private int _customTargetPort = 9001;
        public int CustomTargetPort
        {
            get => _customTargetPort;
            set => SetProperty(ref _customTargetPort, value);
        }

        private SyncedTransport _customTransport = SyncedTransport.Udp;
        public SyncedTransport CustomTransport
        {
            get => _customTransport;
            set => SetProperty(ref _customTransport, value);
        }

        private SyncedDataFormat _customDataFormat = SyncedDataFormat.Utf8String;
        public SyncedDataFormat CustomDataFormat
        {
            get => _customDataFormat;
            set => SetProperty(ref _customDataFormat, value);
        }

        private string _customPayload = "CMD_ASIA";
        public string CustomPayload
        {
            get => _customPayload;
            set => SetProperty(ref _customPayload, value);
        }

        private string _customSendResult = "";
        public string CustomSendResult
        {
            get => _customSendResult;
            set => SetProperty(ref _customSendResult, value);
        }

        // ────── 命令 ──────
        public RelayCommand ExecuteFullActionCommand { get; }
        public RelayCommand ExecuteLinksOnlyCommand { get; }
        public RelayCommand TestAllSelectedLinksCommand { get; }
        public RelayCommand SimulateTriggerCommand { get; }
        public RelayCommand QuickSendCustomCommand { get; }
        public RelayCommand ClearLogsCommand { get; }
        public RelayCommand RefreshActionsCommand { get; }

        public TestViewModel(
            AppConfig config,
            ActionExecutor executor,
            CommandDispatcher dispatcher,
            ExternalUdpListener listener,
            LogService log)
        {
            _config = config;
            _executor = executor;
            _dispatcher = dispatcher;
            _listener = listener;
            _log = log;

            SimulatedTriggerPort = _config.ExternalTrigger.Port > 0 ? _config.ExternalTrigger.Port : 9000;

            ExecuteFullActionCommand = new RelayCommand(
                async p => await RunFullActionAsync(p as ActionTestItemViewModel ?? SelectedActionItem),
                _ => (SelectedActionItem != null && !SelectedActionItem.IsRunning));

            ExecuteLinksOnlyCommand = new RelayCommand(
                async p => await RunLinksOnlyAsync(p as ActionTestItemViewModel ?? SelectedActionItem),
                _ => (SelectedActionItem != null && !SelectedActionItem.IsRunning));

            TestAllSelectedLinksCommand = new RelayCommand(
                async _ => await RunLinksOnlyAsync(SelectedActionItem),
                _ => HasSelectedAction && SelectedActionLinks.Count > 0);

            SimulateTriggerCommand = new RelayCommand(
                async p => await SimulateTriggerAsync(p as string ?? SimulatedTriggerInput));

            QuickSendCustomCommand = new RelayCommand(
                async _ => await SendCustomPacketAsync());

            ClearLogsCommand = new RelayCommand(_ => _log.Entries.Clear());

            RefreshActionsCommand = new RelayCommand(_ => ReloadActions());

            // 监听配置中动作列表变化
            _config.Actions.CollectionChanged += (_, _) => ReloadActions();

            ReloadActions();
        }

        public void ReloadActions()
        {
            var currentSelectedId = SelectedActionItem?.Action.Id;
            ActionItems.Clear();

            foreach (var act in _config.Actions)
            {
                var arm = _config.Arms.FirstOrDefault(a => a.Id == act.ArmId);
                var itemVm = new ActionTestItemViewModel(act, arm?.Name ?? "未指定机械臂", this);
                ActionItems.Add(itemVm);
            }

            if (currentSelectedId != null)
            {
                SelectedActionItem = ActionItems.FirstOrDefault(a => a.Action.Id == currentSelectedId);
            }
            if (SelectedActionItem == null && ActionItems.Count > 0)
            {
                SelectedActionItem = ActionItems[0];
            }
            else
            {
                RefreshSelectedActionLinks();
            }
        }

        public void RefreshSelectedActionLinks()
        {
            SelectedActionLinks.Clear();
            if (SelectedActionItem == null) return;

            var action = SelectedActionItem.Action;

            // 包含 LinkedCommands
            foreach (var link in action.LinkedCommands)
            {
                SelectedActionLinks.Add(new DeviceLinkTestItemViewModel(link, action, _dispatcher, _log));
            }

            // 兼容老 VideoCommand
            if (action.VideoCommand != null && SelectedActionLinks.All(l => l.Command.Name != action.VideoCommand.Name))
            {
                var vCmd = new DeviceLinkCommand
                {
                    Name = action.VideoCommand.Name,
                    DeviceCategory = "播放端",
                    Transport = action.VideoCommand.Transport,
                    TargetIp = action.VideoCommand.TargetIp,
                    TargetPort = action.VideoCommand.TargetPort,
                    DataFormat = action.VideoCommand.DataFormat,
                    Payload = action.VideoCommand.Payload,
                    Timing = LinkTriggerTiming.WithArmStart,
                    DelayMs = action.VideoCommand.DelayBeforeMs,
                    DelayAfterMs = action.VideoCommand.DelayAfterMs,
                    CloseAfterSend = action.VideoCommand.CloseAfterSend,
                    TcpConnectTimeoutMs = action.VideoCommand.TcpConnectTimeoutMs
                };
                SelectedActionLinks.Insert(0, new DeviceLinkTestItemViewModel(vCmd, action, _dispatcher, _log));
            }
        }

        /// <summary>
        /// 完整执行动作（机械臂串行步骤 + 延时 + 伴随/到位后外设联动）
        /// </summary>
        public async Task RunFullActionAsync(ActionTestItemViewModel? item)
        {
            if (item == null || item.IsRunning) return;
            item.IsRunning = true;
            item.LastResult = "⏳ 正在执行动作全流程...";
            var sw = Stopwatch.StartNew();

            try
            {
                _log.Info($"[测试界面] ▶ 开始触发完整动作: [{item.Action.Name}] (机械臂+延时+联动外设)");
                await _executor.ExecuteAsync(item.Action);
                sw.Stop();
                item.IsSuccess = true;
                item.LastResult = $"✔ {DateTime.Now:HH:mm:ss} 完整动作执行完毕 (耗时 {sw.ElapsedMilliseconds}ms)";
            }
            catch (Exception ex)
            {
                sw.Stop();
                item.IsSuccess = false;
                item.LastResult = $"❌ {DateTime.Now:HH:mm:ss} 执行失败: {ex.Message}";
                _log.Error($"[测试界面] 动作 [{item.Action.Name}] 执行异常: {ex.Message}");
            }
            finally
            {
                item.IsRunning = false;
            }
        }

        /// <summary>
        /// 仅测试外设联动（跳过机械臂物理运动延时，直接发送大屏、条屏、PLC等外设指令）
        /// </summary>
        public async Task RunLinksOnlyAsync(ActionTestItemViewModel? item)
        {
            if (item == null || item.IsRunning) return;
            item.IsRunning = true;
            item.LastResult = "⏳ 正在发送外设联动指令...";
            var sw = Stopwatch.StartNew();

            try
            {
                _log.Info($"[测试界面] ⚡ 快速测试外设联动: [{item.Action.Name}] (跳过机械臂移动)");
                await _executor.ExecuteLinksOnlyAsync(item.Action);
                sw.Stop();
                item.IsSuccess = true;
                item.LastResult = $"✔ {DateTime.Now:HH:mm:ss} 所有外设联动已发出 (耗时 {sw.ElapsedMilliseconds}ms)";
            }
            catch (Exception ex)
            {
                sw.Stop();
                item.IsSuccess = false;
                item.LastResult = $"❌ {DateTime.Now:HH:mm:ss} 发送失败: {ex.Message}";
                _log.Error($"[测试界面] 动作 [{item.Action.Name}] 联动发送异常: {ex.Message}");
            }
            finally
            {
                item.IsRunning = false;
            }
        }

        /// <summary>
        /// 模拟外部中控通过 UDP 向网关端口发包
        /// </summary>
        public async Task SimulateTriggerAsync(string triggerText)
        {
            if (string.IsNullOrWhiteSpace(triggerText)) return;
            var port = _config.ExternalTrigger.Port > 0 ? _config.ExternalTrigger.Port : SimulatedTriggerPort;

            try
            {
                SimulatorStatus = $"⏳ 正在向 127.0.0.1:{port} 发送 [{triggerText}]...";
                using var udp = new UdpClient();
                var bytes = Encoding.UTF8.GetBytes(triggerText.Trim());
                var ep = new IPEndPoint(IPAddress.Loopback, port);
                await udp.SendAsync(bytes, bytes.Length, ep);

                SimulatorStatus = $"✔ {DateTime.Now:HH:mm:ss} 已模拟中控发送 [{triggerText}] 至 127.0.0.1:{port}";
                _log.Success($"[中控模拟] 成功向 127.0.0.1:{port} 发送中控触发包: \"{triggerText}\" ({bytes.Length} 字节)");
            }
            catch (Exception ex)
            {
                SimulatorStatus = $"❌ 发送失败: {ex.Message}";
                _log.Error($"[中控模拟] 发送中控指令 [{triggerText}] 失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 现场快速自定义数据包测试发送
        /// </summary>
        public async Task SendCustomPacketAsync()
        {
            if (string.IsNullOrWhiteSpace(CustomTargetIp))
            {
                CustomSendResult = "❌ 请输入目标 IP";
                return;
            }

            var cmd = new DeviceLinkCommand
            {
                Name = "现场临时测试",
                DeviceCategory = "临时测试",
                TargetIp = CustomTargetIp.Trim(),
                TargetPort = CustomTargetPort,
                Transport = CustomTransport,
                DataFormat = CustomDataFormat,
                Payload = CustomPayload ?? string.Empty,
                CloseAfterSend = true,
                TcpConnectTimeoutMs = 2000
            };

            CustomSendResult = "⏳ 正在发送...";
            try
            {
                var ok = await _dispatcher.SendAsync(cmd);
                if (ok)
                {
                    CustomSendResult = $"✔ {DateTime.Now:HH:mm:ss} 发送成功 ({CustomTransport} → {cmd.TargetIp}:{cmd.TargetPort})";
                }
                else
                {
                    CustomSendResult = $"❌ {DateTime.Now:HH:mm:ss} 发送失败，请检查IP/端口或日志详情";
                }
            }
            catch (Exception ex)
            {
                CustomSendResult = $"❌ 异常: {ex.Message}";
            }
        }
    }

    /// <summary>
    /// 动作测试项 ViewModel
    /// </summary>
    public class ActionTestItemViewModel : BaseViewModel
    {
        private readonly TestViewModel _parent;
        public ActionConfig Action { get; }
        public string ArmName { get; }

        private bool _isRunning;
        public bool IsRunning
        {
            get => _isRunning;
            set => SetProperty(ref _isRunning, value);
        }

        private bool _isSuccess = true;
        public bool IsSuccess
        {
            get => _isSuccess;
            set => SetProperty(ref _isSuccess, value);
        }

        private string _lastResult = "就绪";
        public string LastResult
        {
            get => _lastResult;
            set => SetProperty(ref _lastResult, value);
        }

        public string SummaryText =>
            $"{ArmName} · {Action.ArmSteps.Count} 步动作 · {Action.LinkedCommands.Count} 个外设 · 到位延时 {Action.ArmMoveDurationMs}ms";

        public RelayCommand RunFullCommand { get; }
        public RelayCommand RunLinksOnlyCommand { get; }

        public ActionTestItemViewModel(ActionConfig action, string armName, TestViewModel parent)
        {
            Action = action;
            ArmName = armName;
            _parent = parent;

            RunFullCommand = new RelayCommand(async _ => await _parent.RunFullActionAsync(this));
            RunLinksOnlyCommand = new RelayCommand(async _ => await _parent.RunLinksOnlyAsync(this));
        }
    }

    /// <summary>
    /// 外设联动单项测试 ViewModel
    /// </summary>
    public class DeviceLinkTestItemViewModel : BaseViewModel
    {
        private readonly ActionConfig _action;
        private readonly CommandDispatcher _dispatcher;
        private readonly LogService _log;

        public DeviceLinkCommand Command { get; }

        private bool _isSending;
        public bool IsSending
        {
            get => _isSending;
            set => SetProperty(ref _isSending, value);
        }

        private bool _isSuccess = true;
        public bool IsSuccess
        {
            get => _isSuccess;
            set => SetProperty(ref _isSuccess, value);
        }

        private string _lastResult = "就绪 (点击右侧按钮测试发送)";
        public string LastResult
        {
            get => _lastResult;
            set => SetProperty(ref _lastResult, value);
        }

        public RelayCommand SendCommand { get; }

        public DeviceLinkTestItemViewModel(
            DeviceLinkCommand command,
            ActionConfig action,
            CommandDispatcher dispatcher,
            LogService log)
        {
            Command = command;
            _action = action;
            _dispatcher = dispatcher;
            _log = log;

            SendCommand = new RelayCommand(async _ => await SendAsync());
        }

        public async Task SendAsync()
        {
            if (IsSending) return;
            IsSending = true;
            LastResult = "⏳ 正在发送...";

            try
            {
                var ok = await _dispatcher.SendAsync(Command);
                IsSuccess = ok;
                if (ok)
                {
                    LastResult = $"✔ {DateTime.Now:HH:mm:ss} 已成功发送至 {Command.TargetIp}:{Command.TargetPort} ({Command.Transport}/{Command.DataFormat})";
                }
                else
                {
                    LastResult = $"❌ {DateTime.Now:HH:mm:ss} 发送失败，请检查 IP、端口或目标服务是否开启";
                }
            }
            catch (Exception ex)
            {
                IsSuccess = false;
                LastResult = $"❌ {DateTime.Now:HH:mm:ss} 异常: {ex.Message}";
                _log.Error($"[外设测试] {Command.Name} 异常: {ex.Message}");
            }
            finally
            {
                IsSending = false;
            }
        }
    }
}
