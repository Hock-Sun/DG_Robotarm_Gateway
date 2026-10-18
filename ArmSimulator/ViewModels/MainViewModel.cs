using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using ArmGateway.Services;
using ArmSimulator.Models;
using ArmSimulator.Services;

namespace ArmSimulator.ViewModels
{
    /// <summary>
    /// 模拟器主 VM
    /// </summary>
    public class MainViewModel : BaseViewModel, IDisposable
    {
        public SimulatorConfig Config { get; }
        public SimulatorServer Server { get; }
        public AutoReplyEngine ReplyEngine { get; }

        public ObservableCollection<ClientConnection> Clients { get; } = new();
        public ObservableCollection<IncomingLog> Logs { get; } = new();
        public ObservableCollection<AutoReplyRule> Rules => Config.AutoReplyRules;
        public AboutViewModel AboutVm { get; }

        /// <summary>单条日志最大保留（避免内存膨胀）</summary>
        public int MaxLogs { get; set; } = 5000;

        private readonly SynchronizationContext _syncContext;
        private bool _disposed;

        public MainViewModel()
        {
            Config = ConfigStore.Load();
            _syncContext = SynchronizationContext.Current ?? new SynchronizationContext();
            AboutVm = new AboutViewModel();

            Server = new SimulatorServer();
            ReplyEngine = new AutoReplyEngine(Config.AutoReplyRules, Server);

            Server.StatusChanged += OnStatusChanged;
            Server.ClientConnected += OnClientConnected;
            Server.ClientDisconnected += OnClientDisconnected;
            Server.FrameReceived += OnFrameReceived;

            // 把 Rules 集合里的对象同步到 Clients/Logs（仅占位，主要给 XAML 绑定用）
            // 真正的 rules 在 Config.AutoReplyRules，已是 ObservableCollection

            StatusMessage = "未启动";
            IsRunning = false;

            if (Config.AutoStart)
            {
                _ = StartAsync();
            }
        }

        // ===== 绑定属性 =====
        private string _statusMessage = "";
        public string StatusMessage
        {
            get => _statusMessage;
            set { if (SetProperty(ref _statusMessage, value)) OnPropertyChanged(nameof(StatusColorHex)); }
        }

        public string StatusColorHex
        {
            get
            {
                if (!IsRunning) return "#6E7681";
                if (Clients.Count == 0) return "#D29922";
                return "#7EE787";
            }
        }

        private bool _isRunning;
        public bool IsRunning
        {
            get => _isRunning;
            set
            {
                if (SetProperty(ref _isRunning, value))
                {
                    OnPropertyChanged(nameof(CanStart));
                    OnPropertyChanged(nameof(CanStop));
                    OnPropertyChanged(nameof(StatusColorHex));
                    OnPropertyChanged(nameof(StartButtonText));
                }
            }
        }

        public bool CanStart => !IsRunning;
        public bool CanStop => IsRunning;
        public string StartButtonText => IsRunning ? "⏹ 停止监听" : "▶ 启动监听";

        public int BindIp_Port_Preview => Config.Port;

        // ===== 命令 =====
        public RelayCommand StartCommand => new(_ => _ = StartAsync(), _ => CanStart);
        public RelayCommand StopCommand => new(_ => _ = StopAsync(), _ => CanStop);
        /// <summary>顶栏大按钮：按当前状态切换启动/停止</summary>
        public RelayCommand ToggleCommand => new(_ =>
        {
            if (IsRunning) _ = StopAsync();
            else _ = StartAsync();
        }, _ => IsRunning ? CanStop : CanStart);
        public RelayCommand SaveConfigCommand => new(_ => SaveConfig());
        public RelayCommand ClearLogsCommand => new(_ => Logs.Clear());
        public RelayCommand DisconnectClientCommand => new(p =>
        {
            if (p is ClientConnection c)
            {
                try { c.Tcp.Close(); } catch { }
            }
        });
        public RelayCommand AddRuleCommand => new(_ => Rules.Add(new AutoReplyRule { Name = "新规则" }));
        public RelayCommand RemoveRuleCommand => new(p =>
        {
            if (p is AutoReplyRule r) Rules.Remove(r);
        });
        public RelayCommand AddPresetRuleCommand => new(p =>
        {
            if (p is PresetKind k) AddPreset(k);
        });

        // 手动发送响应
        private ClientConnection? _selectedClient;
        public ClientConnection? SelectedClient
        {
            get => _selectedClient;
            set => SetProperty(ref _selectedClient, value);
        }

        private string _manualPayload = "";
        public string ManualPayload
        {
            get => _manualPayload;
            set => SetProperty(ref _manualPayload, value);
        }

        private ResponseFormat _manualFormat = ResponseFormat.Hex;
        public ResponseFormat ManualFormat
        {
            get => _manualFormat;
            set => SetProperty(ref _manualFormat, value);
        }

        public RelayCommand SendManualCommand => new(async _ =>
        {
            if (SelectedClient == null)
            {
                AppendSystemLog("未选中客户端");
                return;
            }
            if (string.IsNullOrWhiteSpace(ManualPayload)) return;
            var bytes = ManualFormat == ResponseFormat.Hex
                ? ModbusCodec.ParseHex(ManualPayload)
                : Encoding.UTF8.GetBytes(ManualPayload);
            if (bytes.Length == 0) return;
            var ok = await Server.SendAsync(SelectedClient, bytes);
            if (ok)
            {
                AppendLog(new IncomingLog
                {
                    Direction = LogDirection.Send,
                    ClientId = SelectedClient.Id,
                    ClientLabel = SelectedClient.RemoteEndPoint,
                    Content = PreviewHexOrText(bytes, ManualFormat == ResponseFormat.Hex),
                    IsBinary = ManualFormat == ResponseFormat.Hex,
                    Note = "手动发送",
                });
            }
        });

        // ===== 启动 / 停止 =====
        public async Task StartAsync()
        {
            try
            {
                Server.Start(Config.BindIp, Config.Port);
                IsRunning = Server.IsRunning;
                if (IsRunning)
                {
                    AppendSystemLog($"已在 {Config.BindIp}:{Config.Port} 开始监听");
                }
            }
            catch (Exception ex)
            {
                AppendSystemLog($"启动失败：{ex.Message}");
            }
            await Task.CompletedTask;
        }

        public async Task StopAsync()
        {
            try
            {
                await Server.StopAsync();
                AppendSystemLog("已停止监听");
            }
            finally
            {
                IsRunning = false;
                Clients.Clear();
            }
        }

        public void SaveConfig()
        {
            var ok = ConfigStore.Save(Config);
            AppendSystemLog(ok ? "配置已保存" : "配置保存失败");
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try
            {
                Server.StatusChanged -= OnStatusChanged;
                Server.ClientConnected -= OnClientConnected;
                Server.ClientDisconnected -= OnClientDisconnected;
                Server.FrameReceived -= OnFrameReceived;
            }
            catch { }
            try { Server.Dispose(); } catch { }
        }

        // ===== 服务端事件回调（后台线程）=====
        private void OnStatusChanged(string msg) => Post(() => StatusMessage = msg);

        private void OnClientConnected(ClientConnection c) => Post(() =>
        {
            Clients.Add(c);
            if (SelectedClient == null) SelectedClient = c;
            AppendSystemLog($"客户端连接：{c.RemoteEndPoint} (id={c.Id})");
        });

        private void OnClientDisconnected(ClientConnection c) => Post(() =>
        {
            Clients.Remove(c);
            AppendSystemLog($"客户端断开：{c.RemoteEndPoint} (id={c.Id})");
        });

        private async void OnFrameReceived(ClientConnection c, SimulatorServer.ReadFrame frame)
        {
            // 记录入站
            var content = PreviewHexOrText(frame.Data, !frame.IsText);
            Post(() => AppendLog(new IncomingLog
            {
                Direction = LogDirection.Receive,
                ClientId = c.Id,
                ClientLabel = c.RemoteEndPoint,
                Content = content,
                IsBinary = !frame.IsText,
                Note = frame.IsText ? "JSON/文本" : "Modbus TCP",
            }));

            // 自动应答
            try
            {
                var hit = await ReplyEngine.TryReplyAsync(frame, c);
                if (hit != null)
                {
                    Post(() => AppendLog(new IncomingLog
                    {
                        Direction = LogDirection.Send,
                        ClientId = c.Id,
                        ClientLabel = c.RemoteEndPoint,
                        Content = PreviewHexOrText(hit.Response, hit.Rule.ResponseFormat == ResponseFormat.Hex),
                        IsBinary = hit.Rule.ResponseFormat == ResponseFormat.Hex,
                        Note = $"自动应答：{hit.Rule.Name}",
                    }));
                }
            }
            catch (Exception ex)
            {
                Post(() => AppendSystemLog($"自动应答异常：{ex.Message}"));
            }
        }

        // ===== 工具方法 =====
        private static string PreviewHexOrText(byte[] data, bool isBinary)
        {
            if (data == null || data.Length == 0) return "(空)";
            if (isBinary)
            {
                var hex = ModbusCodec.ToHex(data);
                return data.Length > 12 ? hex.Substring(0, 12 * 3) + "..." : hex;
            }
            try
            {
                var s = Encoding.UTF8.GetString(data);
                return s.Length > 200 ? s.Substring(0, 200) + "..." : s;
            }
            catch
            {
                return ModbusCodec.ToHex(data);
            }
        }

        private void AppendLog(IncomingLog log)
        {
            Logs.Insert(0, log);
            while (Logs.Count > MaxLogs) Logs.RemoveAt(Logs.Count - 1);
        }

        private void AppendSystemLog(string msg) => AppendLog(new IncomingLog
        {
            Direction = LogDirection.System,
            Content = msg,
        });

        private void Post(Action a)
        {
            if (_syncContext == null) { a(); return; }
            _syncContext.Post(_ => a(), null);
        }

        public enum PresetKind
        {
            /// <summary>JSON version 查询回包</summary>
            VersionQuery,
            /// <summary>Modbus TCP 标准写寄存器回包（FC06 启动机械臂 01 06 4E 23 00 01）</summary>
            ModbusStartEcho,
            /// <summary>Modbus TCP 标准写线圈回包（FC05 视频控制 01 05 00 A0 FF 00）</summary>
            ModbusVideoEcho,
        }

        private void AddPreset(PresetKind kind)
        {
            switch (kind)
            {
                case PresetKind.VersionQuery:
                    Rules.Add(new AutoReplyRule
                    {
                        Name = "查询版本 → 返回版本号",
                        MatchMode = MatchMode.ContainsText,
                        MatchPattern = "queryAddr",
                        ResponseFormat = ResponseFormat.Json,
                        ResponsePayload = "{\"dsID\":\"MCRemoteMonitor\",\"cmdType\":\"queryEcho\",\"queryData\":[\"HC-QC-RX-2.0.2.7-beta56-BKT_1.0.2_lsw\"]}",
                    });
                    break;
                case PresetKind.ModbusStartEcho:
                    Rules.Add(new AutoReplyRule
                    {
                        Name = "Modbus 启动 → 回包 01 06 4E 23 00 01",
                        MatchMode = MatchMode.ContainsHex,
                        MatchPattern = "01 06 4E 23 00 01",
                        ResponseFormat = ResponseFormat.Hex,
                        // 完整 MBAP 回包（与真实机械臂回包一致）
                        ResponsePayload = "00 00 00 00 00 06 01 06 4E 23 00 01",
                    });
                    break;
                case PresetKind.ModbusVideoEcho:
                    Rules.Add(new AutoReplyRule
                    {
                        Name = "Modbus 视频控制 → 回包 01 05 00 A0 FF 00",
                        MatchMode = MatchMode.ContainsHex,
                        MatchPattern = "01 05 00 A0 FF 00",
                        ResponseFormat = ResponseFormat.Hex,
                        // 完整 MBAP 回包
                        ResponsePayload = "00 00 00 00 00 06 01 05 00 A0 FF 00",
                    });
                    break;
            }
        }
    }
}
