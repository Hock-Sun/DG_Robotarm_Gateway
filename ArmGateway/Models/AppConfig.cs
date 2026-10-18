using System.Collections.ObjectModel;
using Newtonsoft.Json;

namespace ArmGateway.Models
{
    /// <summary>
    /// 应用全局配置根对象（持久化到 &lt;EXE 目录&gt;/data/config.json）
    /// </summary>
    public class AppConfig
    {
        /// <summary>配置版本</summary>
        public string ConfigVersion { get; set; } = "1.0";

        /// <summary>机械臂连接列表</summary>
        public ObservableCollection<ArmConfig> Arms { get; set; } = new();

        /// <summary>动作列表</summary>
        public ObservableCollection<ActionConfig> Actions { get; set; } = new();

        /// <summary>外部触发监听配置</summary>
        public ExternalTriggerConfig ExternalTrigger { get; set; } = new();

        /// <summary>应用级别设置（开机自启动、最小化到托盘等）</summary>
        public AppSettings Settings { get; set; } = new();
    }
}