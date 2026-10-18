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
        /// <summary>唯一 ID（GUID 字符串）</summary>
        public string Id { get; set; } = System.Guid.NewGuid().ToString("N");

        /// <summary>显示名称</summary>
        public string Name { get; set; } = "新机械臂";

        /// <summary>机械臂 IP</summary>
        public string Ip { get; set; } = "192.168.0.222";

        /// <summary>机械臂端口（默认 9760）</summary>
        public int Port { get; set; } = 9760;

        /// <summary>断线重连间隔（毫秒）</summary>
        public int ReconnectIntervalMs { get; set; } = 3000;

        /// <summary>程序启动时是否自动连接</summary>
        public bool AutoConnect { get; set; } = true;

        /// <summary>备注</summary>
        public string Description { get; set; } = string.Empty;

        /// <summary>绑定的机械臂品牌 ID（对应 ArmLibrary 中 ArmBrand.Id；空表示"未指定/原始模式"）</summary>
        public string BrandId { get; set; } = string.Empty;

        /// <summary>TCP 连接建立后自动发送启动指令（"start" 模板）</summary>
        public bool AutoStartOnConnect { get; set; } = true;

        /// <summary>心跳包配置</summary>
        public HeartbeatConfig Heartbeat { get; set; } = new();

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

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
