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
    }
}