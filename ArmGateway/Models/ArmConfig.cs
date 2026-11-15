using System.ComponentModel;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;

namespace ArmGateway.Models
{
    /// <summary>
    /// 机械臂 TCP 长连接配置
    /// </summary>
    public class ArmConfig : INotifyPropertyChanged
    {
        private string _id = System.Guid.NewGuid().ToString("N");
        /// <summary>唯一 ID（GUID 字符串）</summary>
        public string Id
        {
            get => _id;
            set { if (_id != value) { _id = value; OnPropertyChanged(); } }
        }

        private string _name = "新机械臂";
        /// <summary>显示名称</summary>
        public string Name
        {
            get => _name;
            set { if (_name != value) { _name = value; OnPropertyChanged(); } }
        }

        private string _ip = "192.168.0.222";
        /// <summary>机械臂 IP</summary>
        public string Ip
        {
            get => _ip;
            set { if (_ip != value) { _ip = value; OnPropertyChanged(); } }
        }

        private int _port = 9760;
        /// <summary>机械臂端口（默认 9760）</summary>
        public int Port
        {
            get => _port;
            set { if (_port != value) { _port = value; OnPropertyChanged(); } }
        }

        private int _reconnectIntervalMs = 3000;
        /// <summary>断线重连间隔（毫秒）</summary>
        public int ReconnectIntervalMs
        {
            get => _reconnectIntervalMs;
            set { if (_reconnectIntervalMs != value) { _reconnectIntervalMs = value; OnPropertyChanged(); } }
        }

        private bool _autoConnect = true;
        /// <summary>程序启动时是否自动连接</summary>
        public bool AutoConnect
        {
            get => _autoConnect;
            set { if (_autoConnect != value) { _autoConnect = value; OnPropertyChanged(); } }
        }

        private string _description = string.Empty;
        /// <summary>备注</summary>
        public string Description
        {
            get => _description;
            set { if (_description != value) { _description = value; OnPropertyChanged(); } }
        }

        private string _brandId = string.Empty;
        /// <summary>绑定的机械臂品牌 ID（对应 ArmLibrary 中 ArmBrand.Id）</summary>
        public string BrandId
        {
            get => _brandId;
            set { if (_brandId != value) { _brandId = value; OnPropertyChanged(); } }
        }

        private bool _autoStartOnConnect = true;
        /// <summary>TCP 连接建立后自动发送启动指令（"start" 模板）</summary>
        public bool AutoStartOnConnect
        {
            get => _autoStartOnConnect;
            set { if (_autoStartOnConnect != value) { _autoStartOnConnect = value; OnPropertyChanged(); } }
        }

        private int _warmUpWaitSeconds = 180;
        /// <summary>启动上电后预热等待时长（秒，默认 180 秒即 3 分钟，可设为 0-600）</summary>
        public int WarmUpWaitSeconds
        {
            get => _warmUpWaitSeconds;
            set { if (_warmUpWaitSeconds != value) { _warmUpWaitSeconds = value; OnPropertyChanged(); } }
        }

        private HeartbeatConfig _heartbeat = new()
        {
            Enabled = false,
            IntervalSeconds = 15,
            Format = ArmCommandFormat.RawHex,
            Payload = "01",
            WaitReplyMs = 0
        };
        /// <summary>心跳包配置</summary>
        public HeartbeatConfig Heartbeat
        {
            get => _heartbeat;
            set { if (_heartbeat != value) { _heartbeat = value; OnPropertyChanged(); } }
        }

        // —— 运行期状态（不序列化，运行时通过 INPC 通知 UI） ——

        private string _status = "未连接";
        [JsonIgnore]
        public string Status
        {
            get => _status;
            set { if (_status != value) { _status = value; OnPropertyChanged(); } }
        }

        private string _lastError = string.Empty;
        [JsonIgnore]
        public string LastError
        {
            get => _lastError;
            set { if (_lastError != value) { _lastError = value; OnPropertyChanged(); } }
        }

        private bool _isConnected;
        [JsonIgnore]
        public bool IsConnected
        {
            get => _isConnected;
            set { if (_isConnected != value) { _isConnected = value; OnPropertyChanged(); } }
        }

        private bool _isWarmingUp;
        /// <summary>是否处于开机启动预热中</summary>
        [JsonIgnore]
        public bool IsWarmingUp
        {
            get => _isWarmingUp;
            set { if (_isWarmingUp != value) { _isWarmingUp = value; OnPropertyChanged(); } }
        }

        private int _warmUpRemainingSeconds;
        /// <summary>预热剩余秒数</summary>
        [JsonIgnore]
        public int WarmUpRemainingSeconds
        {
            get => _warmUpRemainingSeconds;
            set { if (_warmUpRemainingSeconds != value) { _warmUpRemainingSeconds = value; OnPropertyChanged(); } }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
