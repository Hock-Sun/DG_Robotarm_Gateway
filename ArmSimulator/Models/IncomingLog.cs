using System;
using Newtonsoft.Json;

namespace ArmSimulator.Models
{
    public enum LogDirection
    {
        /// <summary>客户端 → 服务端（收到）</summary>
        Receive,
        /// <summary>服务端 → 客户端（发送）</summary>
        Send,
        /// <summary>系统事件（连接/断开/异常/信息）</summary>
        System,
    }

    /// <summary>
    /// 一条入站/出站/系统事件日志
    /// </summary>
    public class IncomingLog
    {
        public DateTime Timestamp { get; set; } = DateTime.Now;
        public LogDirection Direction { get; set; }
        public string ClientId { get; set; } = "";
        public string ClientLabel { get; set; } = "";
        public string Content { get; set; } = "";
        public bool IsBinary { get; set; }
        public string Note { get; set; } = "";

        [JsonIgnore]
        public string TimeText => Timestamp.ToString("HH:mm:ss.fff");

        [JsonIgnore]
        public string DirectionText => Direction switch
        {
            LogDirection.Receive => "← 收",
            LogDirection.Send => "→ 发",
            _ => "⚙ 系统",
        };

        [JsonIgnore]
        public string DirectionColorHex => Direction switch
        {
            LogDirection.Receive => "#7EE787",
            LogDirection.Send => "#58A6FF",
            _ => "#D29922",
        };
    }
}
