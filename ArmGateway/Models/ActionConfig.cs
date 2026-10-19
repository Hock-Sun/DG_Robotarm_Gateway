using System.Collections.ObjectModel;
using Newtonsoft.Json;

namespace ArmGateway.Models
{
    /// <summary>
    /// 一个动作 = 1..10 个机械臂指令步骤（序列执行，每步可独立延时） + 0/1 个视频播放器联动指令（可选，并行触发）
    /// 执行顺序：视频联动与 ArmSteps[0] 并行启动；ArmSteps 内部按序串行。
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

        /// <summary>机械臂指令步骤（1..10 步）</summary>
        public ObservableCollection<ArmCommandStep> ArmSteps { get; set; } = new();

        /// <summary>视频播放器联动指令（null = 不联动）</summary>
        public VideoPlayerCommand? VideoCommand { get; set; }

        // ─────────────── v1.1 老字段（保留 JSON 兼容，不再使用）───────────────

        /// <summary>[已弃用 v1.2] 老的单条机械臂指令，迁移后会从该字段合成 ArmSteps</summary>
        [System.Obsolete("Use ArmSteps. Kept for v1.1 JSON compatibility.")]
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public ArmCommand? ArmCommand { get; set; }

        /// <summary>[已弃用 v1.2] 老的多条联动指令，迁移后仅首条会被采纳为 VideoCommand</summary>
        [System.Obsolete("Use VideoCommand. Kept for v1.1 JSON compatibility.")]
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public ObservableCollection<SyncedCommand>? SyncedCommands { get; set; }
    }
}
