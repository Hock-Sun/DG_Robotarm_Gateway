using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;

namespace ArmGateway.Models.ArmLibrary
{
    /// <summary>
    /// 机械臂品牌定义（包含一组协议类型 + 指令模板）
    /// </summary>
    public class ArmBrand : INotifyPropertyChanged
    {
        /// <summary>品牌 ID（全局唯一）</summary>
        private string _id = System.Guid.NewGuid().ToString("N");
        public string Id
        {
            get => _id;
            set { if (_id != value) { _id = value; OnPropertyChanged(); } }
        }

        /// <summary>品牌名（显示用）</summary>
        private string _name = "新品牌";
        public string Name
        {
            get => _name;
            set { if (_name != value) { _name = value; OnPropertyChanged(); } }
        }

        /// <summary>描述</summary>
        private string _description = "";
        public string Description
        {
            get => _description;
            set { if (_description != value) { _description = value; OnPropertyChanged(); } }
        }

        /// <summary>默认端口（新建机械臂时使用）</summary>
        private int _defaultPort = 9760;
        public int DefaultPort
        {
            get => _defaultPort;
            set { if (_defaultPort != value) { _defaultPort = value; OnPropertyChanged(); } }
        }

        /// <summary>支持的协议列表（用于在 UI 中过滤可选协议）</summary>
        public ObservableCollection<ProtocolKind> SupportedProtocols { get; set; } = new()
        {
            ProtocolKind.ModbusTcp,
            ProtocolKind.JsonRemote
        };

        /// <summary>该品牌的指令模板列表</summary>
        public ObservableCollection<ArmCommandTemplate> Commands { get; set; } = new();

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? n = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));

        /// <summary>用于显示的下拉项</summary>
        [JsonIgnore]
        public string DisplayName => string.IsNullOrEmpty(_description) ? _name : $"{_name}";
    }

    /// <summary>
    /// 机械臂库（所有品牌的根集合）
    /// </summary>
    public class ArmLibrary
    {
        public string LibraryVersion { get; set; } = "1.0";
        public ObservableCollection<ArmBrand> Brands { get; set; } = new();
    }
}
