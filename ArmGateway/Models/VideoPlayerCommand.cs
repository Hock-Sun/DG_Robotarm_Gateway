using Newtonsoft.Json;

namespace ArmGateway.Models
{
    /// <summary>
    /// 视频播放器联动指令（每个动作 0/1 条）。
    /// 继承 SyncedCommand 以复用 UDP/TCP 发送逻辑；DataFormat 默认改 UTF-8（视频播放器常见是文本协议）。
    /// Payload 支持 {Name} 占位符，执行时用 ArmSteps[0] 的同名参数值替换。
    /// </summary>
    public class VideoPlayerCommand : SyncedCommand
    {
        public VideoPlayerCommand()
        {
            Name = "视频联动";
            DataFormat = SyncedDataFormat.Utf8String;
            TargetIp = "127.0.0.1";
            TargetPort = 9000;
            Transport = SyncedTransport.Udp;
            Payload = "play {N}";
        }
    }
}
