using System.Collections.ObjectModel;
using ArmGateway.Models.ArmLibrary;
using Newtonsoft.Json;

namespace ArmGateway.Models
{
    /// <summary>
    /// 单步失败时的处理策略
    /// </summary>
    public enum StepFailPolicy
    {
        /// <summary>继续下一步（不中断整动作）</summary>
        Continue,
        /// <summary>中止整动作</summary>
        Abort,
        /// <summary>中止并取消已启动的视频联动</summary>
        SkipVideo
    }

    /// <summary>
    /// 动作内的一步机械臂指令：选模板 + 填参数 + 可选延时。
    /// 协议（Format/Payload）从模板继承；不再有"原始模式"——所有步骤必须用 ArmLibrary 里的模板。
    /// </summary>
    public class ArmCommandStep
    {
        /// <summary>唯一 ID</summary>
        public string Id { get; set; } = System.Guid.NewGuid().ToString("N");

        /// <summary>步骤名（用于显示，可空）</summary>
        public string Name { get; set; } = "步骤";

        /// <summary>引用的指令模板 ID（空 = 该步骤未配置，执行时跳过）</summary>
        public string TemplateId { get; set; } = string.Empty;

        /// <summary>模板参数值</summary>
        public ObservableCollection<ParameterValue> ParameterValues { get; set; } = new();

        /// <summary>本步开始前等待毫秒（0 = 立即）</summary>
        public int DelayBeforeMs { get; set; } = 0;

        /// <summary>等待回复毫秒（null = 用模板默认）</summary>
        public int? WaitReplyMs { get; set; }

        /// <summary>期望回复匹配模式（null = 用模板默认）</summary>
        public string? ExpectReplyPattern { get; set; }

        /// <summary>本步失败时的处理策略（默认 Continue）</summary>
        public StepFailPolicy OnStepFailed { get; set; } = StepFailPolicy.Continue;

        /// <summary>备注</summary>
        public string Description { get; set; } = string.Empty;
    }
}
