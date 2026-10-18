using System.ComponentModel;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;

namespace ArmSimulator.Models
{
    /// <summary>
    /// 自动应答规则：匹配（按子串 / HEX 字节匹配） → 响应（HEX / JSON / 文本）
    /// </summary>
    public class AutoReplyRule : INotifyPropertyChanged
    {
        private bool _enabled = true;
        private string _name = "新规则";
        private MatchMode _matchMode = MatchMode.ContainsText;
        private string _matchPattern = "";
        private ResponseFormat _responseFormat = ResponseFormat.Json;
        private string _responsePayload = "";
        private int _delayMs = 50;

        public bool Enabled
        {
            get => _enabled;
            set { if (_enabled != value) { _enabled = value; OnPropertyChanged(); } }
        }

        public string Name
        {
            get => _name;
            set { if (_name != value) { _name = value; OnPropertyChanged(); } }
        }

        public MatchMode MatchMode
        {
            get => _matchMode;
            set { if (_matchMode != value) { _matchMode = value; OnPropertyChanged(); } }
        }

        /// <summary>匹配内容（文本或 HEX，空格分隔）</summary>
        public string MatchPattern
        {
            get => _matchPattern;
            set { if (_matchPattern != value) { _matchPattern = value; OnPropertyChanged(); } }
        }

        public ResponseFormat ResponseFormat
        {
            get => _responseFormat;
            set { if (_responseFormat != value) { _responseFormat = value; OnPropertyChanged(); } }
        }

        /// <summary>响应内容：HEX / JSON / 文本 取决于 ResponseFormat</summary>
        public string ResponsePayload
        {
            get => _responsePayload;
            set { if (_responsePayload != value) { _responsePayload = value; OnPropertyChanged(); } }
        }

        /// <summary>匹配后延时多久再回（毫秒）</summary>
        public int DelayMs
        {
            get => _delayMs;
            set { if (_delayMs != value) { _delayMs = value; OnPropertyChanged(); } }
        }

        [JsonIgnore]
        public string Summary => $"{Name} ({MatchMode} → {ResponseFormat})";

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? n = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    }

    public enum MatchMode
    {
        /// <summary>按文本子串匹配（UTF-8 解码）</summary>
        ContainsText,
        /// <summary>按 HEX 字节匹配（按子序列）</summary>
        ContainsHex,
        /// <summary>完全匹配（HEX）</summary>
        ExactHex,
    }

    public enum ResponseFormat
    {
        Json,
        Text,
        Hex,
    }
}
