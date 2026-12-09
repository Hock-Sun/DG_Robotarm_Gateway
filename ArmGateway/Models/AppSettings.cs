namespace ArmGateway.Models
{
    /// <summary>
    /// 应用级别的设置项（与机械臂/动作/触发无关，独立持久化）
    /// </summary>
    public class AppSettings
    {
        /// <summary>开机自启动：写入 HKCU\Software\Microsoft\Windows\CurrentVersion\Run</summary>
        public bool AutoStart { get; set; } = false;

        /// <summary>自动最小化到托盘：启动时即最小化，关闭时也最小化（右键托盘退出）</summary>
        public bool AutoMinimizeToTray { get; set; } = false;

        /// <summary>是否启用空闲超时自动返回待机</summary>
        public bool AutoStandbyEnabled { get; set; } = true;

        /// <summary>无操作超时时长（秒），默认 60 秒</summary>
        public int AutoStandbyTimeoutSeconds { get; set; } = 60;

        /// <summary>超时后执行的待机动作 ID（默认 act_standby）</summary>
        public string StandbyActionId { get; set; } = "act_standby";

        /// <summary>是否启用动作执行期间互斥锁（运动过程中直接丢弃新指令）</summary>
        public bool MotionLockEnabled { get; set; } = true;

        /// <summary>等待 ArmPlayer 到位回执的最长兜底超时（秒），默认 15 秒</summary>
        public int MotionLockTimeoutSeconds { get; set; } = 15;

        /// <summary>ArmPlayer 运动完成后回发给网关的解锁指令（默认 MOTION_DONE）</summary>
        public string MotionDoneTriggerKey { get; set; } = "MOTION_DONE";

        /// <summary>是否启用软件真正退出时自动发送沙盘灯光全关指令</summary>
        public bool ExitLightOffEnabled { get; set; } = false;

        /// <summary>软件退出时发送的沙盘关灯指令配置（IP / 端口 / 协议 / 数据形式 / 报文内容）</summary>
        public DeviceLinkCommand ExitLightOffCommand { get; set; } = new()
        {
            Name = "软件退出-沙盘灯光全关",
            DeviceCategory = "沙盘PLC",
            Transport = SyncedTransport.Udp,
            TargetIp = "127.0.0.1",
            TargetPort = 9002,
            DataFormat = SyncedDataFormat.Hex,
            Payload = "01 05 00 00 00 00",
            CloseAfterSend = true
        };
    }
}