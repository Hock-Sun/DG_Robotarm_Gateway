using System.Collections.ObjectModel;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using ArmGateway.Models;
using ArmGateway.Services;

namespace ArmGateway.ViewModels
{
    /// <summary>
    /// 外部 UDP 触发配置页 ViewModel
    /// </summary>
    public class ExternalTriggerViewModel : BaseViewModel
    {
        private readonly ExternalTriggerConfig _config;
        private readonly ExternalUdpListener _listener;
        private readonly LogService _log;

        public ExternalTriggerConfig Config => _config;

        public ObservableCollection<ExternalTriggerMapping> Mappings => _config.Mappings;

        /// <summary>用于选择目标动作</summary>
        public ObservableCollection<ActionConfig> Actions { get; }

        public bool IsListening
        {
            get => _config.IsListening;
            set
            {
                if (_config.IsListening == value) return;
                _config.IsListening = value;
                OnPropertyChanged();
            }
        }

        public RelayCommand StartStopCommand { get; }
        public RelayCommand AddMappingCommand { get; }
        public RelayCommand RemoveMappingCommand { get; }
        public RelayCommand TestSendCommand { get; }

        public ExternalTriggerViewModel(
            ExternalTriggerConfig config,
            ObservableCollection<ActionConfig> actions,
            ExternalUdpListener listener,
            LogService log)
        {
            _config = config;
            Actions = actions;
            _listener = listener;
            _log = log;

            StartStopCommand = new RelayCommand(_ => StartStop());
            AddMappingCommand = new RelayCommand(_ => AddMapping());
            RemoveMappingCommand = new RelayCommand(p => RemoveMapping(p));
            TestSendCommand = new RelayCommand(async _ => await TestSendAsync());

            _listener.StateChanged += () =>
            {
                IsListening = _listener.IsListening;
            };
            IsListening = _listener.IsListening;
        }

        public void ApplyStartIfNeeded()
        {
            if (_config.Enabled && !IsListening)
            {
                _listener.Start();
                IsListening = true;
            }
        }

        public void Stop()
        {
            if (IsListening)
            {
                _listener.Stop();
                IsListening = false;
            }
        }

        private void StartStop()
        {
            if (IsListening)
                Stop();
            else
            {
                _listener.Start();
                IsListening = true;
            }
        }

        private void AddMapping()
        {
            var m = new ExternalTriggerMapping
            {
                TriggerKey = $"key_{Mappings.Count + 1}",
                ActionId = Actions.Count > 0 ? Actions[0].Id : string.Empty,
                Description = string.Empty
            };
            Mappings.Add(m);
        }

        private void RemoveMapping(object? p)
        {
            if (p is ExternalTriggerMapping m) Mappings.Remove(m);
        }

        private async Task TestSendAsync()
        {
            try
            {
                using var udp = new UdpClient();
                var bytes = Encoding.UTF8.GetBytes("__TEST__");
                var ep = new IPEndPoint(IPAddress.Parse("127.0.0.1"), _config.Port);
                await udp.SendAsync(bytes, bytes.Length, ep);
                _log.Info($"[测试] 已向 127.0.0.1:{_config.Port} 发送 __TEST__");
            }
            catch (Exception ex)
            {
                _log.Error($"[测试] 发送失败：{ex.Message}");
            }
        }
    }
}