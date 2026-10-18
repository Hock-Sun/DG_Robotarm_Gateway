using System.Collections.ObjectModel;
using Newtonsoft.Json;

namespace ArmGateway.Models
{
    /// <summary>
    /// 一个动作 = 1 条机械臂指令 + N 条联动指令
    /// 执行顺序：先发送机械臂指令（可选等待回复），再按顺序串行发送联动指令
    /// </summary>
    public class ActionConfig
    {
        /// <summary>唯一 ID</summary>
        public string Id { get; set; } = System.Guid.NewGuid().ToString("N");

        /// <summary>动作名称（用于显示/触发）</summary>
        public string Name { get; set; } = "新动作";

        /// <summary>备注</summary>
        public string Description { get; set; } = string.Empty;

        /// <summary>目标机械臂 ID（对应 ArmConfig.Id）</summary>
        public string ArmId { get; set; } = string.Empty;

        /// <summary>发送给机械臂的命令</summary>
        public ArmCommand ArmCommand { get; set; } = new();

        /// <summary>联动指令列表</summary>
        public ObservableCollection<SyncedCommand> SyncedCommands { get; set; } = new();
    }
}