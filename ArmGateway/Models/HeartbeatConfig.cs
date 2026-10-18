using Newtonsoft.Json;

namespace ArmGateway.Models
{
    /// <summary>
    /// 心跳包配置。每个机械臂独立一份，可启用/禁用、独立配置帧内容与发送间隔。
    /// 心跳包发送与控制指令并发，由独立的 Timer 驱动，不阻塞控制通道。
    /// </summary>
    public class HeartbeatConfig
    {
        /// <summary>是否启用心跳</summary>
        public bool Enabled { get; set; } = false;

        /// <summary>发送间隔（秒）</summary>
        public int IntervalSeconds { get; set; } = 5;

        /// <summary>帧格式</summary>
        public ArmCommandFormat Format { get; set; } = ArmCommandFormat.ModbusTcp;

        /// <summary>
        /// 帧负载：
        ///   ModbusTcp / ModbusRtu → HEX 字符串，空格分隔
        ///   Json → JSON 字符串
        /// 例（HC 心跳）："00 00 00 00 00 06 01 06 4E 24 00 01"（FC06 写 0x4E24=1，保持伺服活跃）
        /// </summary>
        public string Payload { get; set; } = string.Empty;

        /// <summary>发送后等待回复毫秒数（机械臂可不回，建议 0）</summary>
        public int WaitReplyMs { get; set; } = 0;

        /// <summary>期望回包匹配（空=不校验，机械臂可不回，留空即可）</summary>
        public string ExpectReplyPattern { get; set; } = string.Empty;
    }
}
