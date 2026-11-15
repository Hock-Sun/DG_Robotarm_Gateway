using System.Collections.ObjectModel;
using Newtonsoft.Json;

namespace ArmGateway.Models
{
    /// <summary>
    /// 动作配置：
    ///   - 1..10 个机械臂指令步骤（按序串行执行）
    ///   - 机械臂预估到位/移动耗时（毫秒）
    ///   - 任意多条外设联动指令（支持条屏、沙盘PLC灯光、机械臂播放屏等，按时机执行）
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

        /// <summary>机械臂动作预估运动到位时间（毫秒，0 表示仅以指令回包或步骤延时为准）</summary>
        public int ArmMoveDurationMs { get; set; } = 3000;

        /// <summary>机械臂指令步骤列表（1..10 步）</summary>
        public ObservableCollection<ArmCommandStep> ArmSteps { get; set; } = new();

        /// <summary>外设联动指令列表（支持条屏1/2/3、沙盘PLC、机械臂播放端等多设备）</summary>
        public ObservableCollection<DeviceLinkCommand> LinkedCommands { get; set; } = new();

        // ─────────────── 历史版本老字段（保留 JSON 反序列化兼容）───────────────

        /// <summary>[已弃用 v1.3] 老的单条视频联动指令，迁移后转换为 LinkedCommands[0]</summary>
        [System.Obsolete("Use LinkedCommands. Kept for JSON compatibility.")]
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public VideoPlayerCommand? VideoCommand { get; set; }

        /// <summary>[已弃用 v1.2] 老的单条机械臂指令，迁移后会从该字段合成 ArmSteps</summary>
        [System.Obsolete("Use ArmSteps. Kept for JSON compatibility.")]
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public ArmCommand? ArmCommand { get; set; }

        /// <summary>[已弃用 v1.2] 老的多条联动指令</summary>
        [System.Obsolete("Use LinkedCommands. Kept for JSON compatibility.")]
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public ObservableCollection<SyncedCommand>? SyncedCommands { get; set; }
    }
}
