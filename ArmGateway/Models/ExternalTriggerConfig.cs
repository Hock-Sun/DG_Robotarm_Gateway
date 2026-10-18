using System.Collections.ObjectModel;
using Newtonsoft.Json;

namespace ArmGateway.Models
{
    /// <summary>
    /// 外部三方设备 UDP 触发：触发码 → 动作 的映射
    /// </summary>
    public class ExternalTriggerMapping
    {
        /// <summary>触发码（UDP 收到的纯文本，去掉首尾空白后整体匹配）</summary>
        public string TriggerKey { get; set; } = string.Empty;

        /// <summary>触发的动作 ID（对应 ActionConfig.Id）</summary>
        public string ActionId { get; set; } = string.Empty;

        /// <summary>备注</summary>
        public string Description { get; set; } = string.Empty;
    }

    /// <summary>
    /// 外部 UDP 触发监听配置
    /// </summary>
    public class ExternalTriggerConfig
    {
        /// <summary>是否启用</summary>
        public bool Enabled { get; set; } = false;

        /// <summary>绑定 IP（默认 0.0.0.0）</summary>
        public string BindIp { get; set; } = "0.0.0.0";

        /// <summary>监听端口</summary>
        public int Port { get; set; } = 9000;

        /// <summary>
        /// 文本编码：
        ///   Utf8 / Ascii / Gb2312
        /// </summary>
        public string Encoding { get; set; } = "Utf8";

        /// <summary>触发码→动作 映射列表</summary>
        public ObservableCollection<ExternalTriggerMapping> Mappings { get; set; } = new();

        [JsonIgnore]
        public bool IsListening { get; set; }
    }
}