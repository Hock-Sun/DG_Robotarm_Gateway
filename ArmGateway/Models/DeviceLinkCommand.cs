using System.ComponentModel;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;

namespace ArmGateway.Models
{
    /// <summary>
    /// 联动触发时机
    /// </summary>
    public enum LinkTriggerTiming
    {
        /// <summary>与机械臂动作同时启动（并行）</summary>
        WithArmStart = 0,
        /// <summary>等待机械臂动作完成/到位后再触发</summary>
        AfterArmComplete = 1,
        /// <summary>动作启动后自定义延迟发送</summary>
        CustomDelay = 2
    }

    /// <summary>
    /// 外设联动指令（支持条屏、沙盘PLC灯光、机械臂播放屏等任意外部设备）
    /// </summary>
    public class DeviceLinkCommand : INotifyPropertyChanged
    {
        private string _id = System.Guid.NewGuid().ToString("N");
        public string Id
        {
            get => _id;
            set { if (_id != value) { _id = value; OnPropertyChanged(); } }
        }

        private string _name = "联动设备";
        /// <summary>指令或设备名称（如：条屏1、沙盘灯光PLC、机械臂播放端）</summary>
        public string Name
        {
            get => _name;
            set { if (_name != value) { _name = value; OnPropertyChanged(); } }
        }

        private string _deviceCategory = "自定义";
        /// <summary>设备类别分类（条屏 / 沙盘PLC / 播放屏 / 自定义）</summary>
        public string DeviceCategory
        {
            get => _deviceCategory;
            set { if (_deviceCategory != value) { _deviceCategory = value; OnPropertyChanged(); } }
        }

        private SyncedTransport _transport = SyncedTransport.Udp;
        /// <summary>网络传输协议（UDP / TCP）</summary>
        public SyncedTransport Transport
        {
            get => _transport;
            set { if (_transport != value) { _transport = value; OnPropertyChanged(); } }
        }

        private string _targetIp = "127.0.0.1";
        /// <summary>目标 IP 地址</summary>
        public string TargetIp
        {
            get => _targetIp;
            set { if (_targetIp != value) { _targetIp = value; OnPropertyChanged(); } }
        }

        private int _targetPort = 9000;
        /// <summary>目标端口</summary>
        public int TargetPort
        {
            get => _targetPort;
            set { if (_targetPort != value) { _targetPort = value; OnPropertyChanged(); } }
        }

        private SyncedDataFormat _dataFormat = SyncedDataFormat.Utf8String;
        /// <summary>数据格式（Hex / Utf8String / Json / Ascii）</summary>
        public SyncedDataFormat DataFormat
        {
            get => _dataFormat;
            set { if (_dataFormat != value) { _dataFormat = value; OnPropertyChanged(); } }
        }

        private string _payload = string.Empty;
        /// <summary>发送的数据内容（支持 {Name} 占位符引用机械臂参数）</summary>
        public string Payload
        {
            get => _payload;
            set { if (_payload != value) { _payload = value; OnPropertyChanged(); } }
        }

        private LinkTriggerTiming _timing = LinkTriggerTiming.WithArmStart;
        /// <summary>发送时机</summary>
        public LinkTriggerTiming Timing
        {
            get => _timing;
            set { if (_timing != value) { _timing = value; OnPropertyChanged(); } }
        }

        private int _delayMs = 0;
        /// <summary>延迟毫秒数（在对应时机触发前等待的时间，如到位后等待 N 毫秒）</summary>
        public int DelayMs
        {
            get => _delayMs;
            set { if (_delayMs != value) { _delayMs = value; OnPropertyChanged(); } }
        }

        private int _delayAfterMs = 0;
        /// <summary>发送后等待毫秒数</summary>
        public int DelayAfterMs
        {
            get => _delayAfterMs;
            set { if (_delayAfterMs != value) { _delayAfterMs = value; OnPropertyChanged(); } }
        }

        private bool _closeAfterSend = true;
        /// <summary>TCP 模式下发送后是否立即关闭连接</summary>
        public bool CloseAfterSend
        {
            get => _closeAfterSend;
            set { if (_closeAfterSend != value) { _closeAfterSend = value; OnPropertyChanged(); } }
        }

        private int _tcpConnectTimeoutMs = 1500;
        /// <summary>TCP 连接超时毫秒数</summary>
        public int TcpConnectTimeoutMs
        {
            get => _tcpConnectTimeoutMs;
            set { if (_tcpConnectTimeoutMs != value) { _tcpConnectTimeoutMs = value; OnPropertyChanged(); } }
        }

        private string _description = string.Empty;
        /// <summary>备注说明</summary>
        public string Description
        {
            get => _description;
            set { if (_description != value) { _description = value; OnPropertyChanged(); } }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
