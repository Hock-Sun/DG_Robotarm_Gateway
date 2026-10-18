using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;

namespace ArmGateway.Models.ArmLibrary
{
    /// <summary>
    /// 指令模板（可参数化）。模板字符串中用 {ParamName} 占位符，int 类型支持 {Name:X2} 格式说明。
    /// </summary>
    public class ArmCommandTemplate : INotifyPropertyChanged
    {
        /// <summary>模板 ID（品牌内唯一）</summary>
        private string _id = System.Guid.NewGuid().ToString("N");
        public string Id
        {
            get => _id;
            set { if (_id != value) { _id = value; OnPropertyChanged(); } }
        }

        /// <summary>显示名（如"启动机械臂"）</summary>
        private string _name = "新指令";
        public string Name
        {
            get => _name;
            set { if (_name != value) { _name = value; OnPropertyChanged(); } }
        }

        /// <summary>说明</summary>
        private string _description = "";
        public string Description
        {
            get => _description;
            set { if (_description != value) { _description = value; OnPropertyChanged(); } }
        }

        /// <summary>协议类型</summary>
        private ProtocolKind _protocol = ProtocolKind.ModbusTcp;
        public ProtocolKind Protocol
        {
            get => _protocol;
            set { if (_protocol != value) { _protocol = value; OnPropertyChanged(); } }
        }

        /// <summary>
        /// 帧模板字符串（HEX 用空格分隔；JSON 写 JSON 字符串；含 {Param} 占位符）
        /// 例："00 00 00 00 00 06 01 05 00 A{N:X2} FF 00"
        /// </summary>
        private string _payloadTemplate = "";
        public string PayloadTemplate
        {
            get => _payloadTemplate;
            set { if (_payloadTemplate != value) { _payloadTemplate = value; OnPropertyChanged(); } }
        }

        /// <summary>参数定义列表</summary>
        public ObservableCollection<ArmCommandParameter> Parameters { get; set; } = new();

        /// <summary>发送后等待回复毫秒数（0 表示不等待）</summary>
        private int _waitReplyMs = 1500;
        public int WaitReplyMs
        {
            get => _waitReplyMs;
            set { if (_waitReplyMs != value) { _waitReplyMs = value; OnPropertyChanged(); } }
        }

        /// <summary>
        /// 期望回复匹配模式（可选，HEX 子串或 JSON 字段）
        /// </summary>
        private string _expectReplyPattern = "";
        public string ExpectReplyPattern
        {
            get => _expectReplyPattern;
            set { if (_expectReplyPattern != value) { _expectReplyPattern = value; OnPropertyChanged(); } }
        }

        /// <summary>后续动作：发送后 N 毫秒自动发同模板的"停止"版（-1 = 关闭）</summary>
        private int _followUpStopMs = -1;
        public int FollowUpStopMs
        {
            get => _followUpStopMs;
            set { if (_followUpStopMs != value) { _followUpStopMs = value; OnPropertyChanged(); } }
        }

        /// <summary>
        /// 后续动作的负载覆盖模板（HEX 字符串或 JSON 字符串，{Param} 占位符同样生效）。
        /// 为空则使用"原模板" + "模板里的 ON 部分替换为 OFF"。
        /// </summary>
        private string _followUpPayloadTemplate = "";
        public string FollowUpPayloadTemplate
        {
            get => _followUpPayloadTemplate;
            set { if (_followUpPayloadTemplate != value) { _followUpPayloadTemplate = value; OnPropertyChanged(); } }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? n = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    }
}
