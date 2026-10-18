using System.Collections.ObjectModel;
using Newtonsoft.Json;

namespace ArmSimulator.Models
{
    /// <summary>
    /// 模拟器配置（持久化到 &lt;EXE 目录&gt;/data/config.json）
    /// </summary>
    public class SimulatorConfig
    {
        /// <summary>绑定 IP，默认 0.0.0.0</summary>
        public string BindIp { get; set; } = "0.0.0.0";

        /// <summary>监听端口，默认 9760（与 ArmGateway 默认一致）</summary>
        public int Port { get; set; } = 9760;

        /// <summary>收到请求后自动应答规则</summary>
        public ObservableCollection<AutoReplyRule> AutoReplyRules { get; set; } = new();

        /// <summary>启动时自动开始监听</summary>
        public bool AutoStart { get; set; } = false;
    }
}
