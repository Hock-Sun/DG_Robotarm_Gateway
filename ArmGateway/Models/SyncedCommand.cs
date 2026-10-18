using Newtonsoft.Json;

namespace ArmGateway.Models
{
    /// <summary>
    /// 联动指令传输方式
    /// </summary>
    public enum SyncedTransport
    {
        Udp,
        Tcp
    }

    /// <summary>
    /// 联动指令数据格式
    /// </summary>
    public enum SyncedDataFormat
    {
        /// <summary>UTF-8 字符串</summary>
        Utf8String,
        /// <summary>ASCII 字符串</summary>
        Ascii,
        /// <summary>JSON 字符串（UTF-8 编码发送）</summary>
        Json,
        /// <summary>十六进制字节串（空格分隔）</summary>
        Hex
    }

    /// <summary>
    /// 机械臂动作时联动发送给其他设备（屏幕/视频播放器）的指令
    /// </summary>
    public class SyncedCommand
    {
        /// <summary>唯一 ID</summary>
        public string Id { get; set; } = System.Guid.NewGuid().ToString("N");

        /// <summary>联动指令名（用于显示）</summary>
        public string Name { get; set; } = "新联动指令";

        /// <summary>传输方式（UDP / TCP）</summary>
        public SyncedTransport Transport { get; set; } = SyncedTransport.Udp;

        /// <summary>目标 IP</summary>
        public string TargetIp { get; set; } = "127.0.0.1";

        /// <summary>目标端口</summary>
        public int TargetPort { get; set; } = 9000;

        /// <summary>数据格式</summary>
        public SyncedDataFormat DataFormat { get; set; } = SyncedDataFormat.Hex;

        /// <summary>负载内容（按 DataFormat 解析）</summary>
        public string Payload { get; set; } = string.Empty;

        /// <summary>发送前延时（毫秒）；用于"两秒后发第二段"</summary>
        public int DelayBeforeMs { get; set; } = 0;

        /// <summary>发送后延时（毫秒）</summary>
        public int DelayAfterMs { get; set; } = 0;

        /// <summary>TCP 模式下：发送后是否关闭连接（默认短连即用即关）</summary>
        public bool CloseAfterSend { get; set; } = true;

        /// <summary>TCP 连接超时毫秒</summary>
        public int TcpConnectTimeoutMs { get; set; } = 3000;

        /// <summary>备注</summary>
        public string Description { get; set; } = string.Empty;
    }
}