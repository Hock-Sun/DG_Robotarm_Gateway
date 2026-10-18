using System.ComponentModel;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;

namespace ArmGateway.Models.ArmLibrary
{
    /// <summary>
    /// 指令模板参数定义
    /// </summary>
    public class ArmCommandParameter : INotifyPropertyChanged
    {
        /// <summary>参数名（占位符 {Name}）</summary>
        private string _name = "Param";
        public string Name
        {
            get => _name;
            set { if (_name != value) { _name = value; OnPropertyChanged(); } }
        }

        /// <summary>显示标签</summary>
        private string _label = "参数";
        public string Label
        {
            get => _label;
            set { if (_label != value) { _label = value; OnPropertyChanged(); } }
        }

        /// <summary>参数类型</summary>
        private string _type = "int"; // int / string
        public string Type
        {
            get => _type;
            set { if (_type != value) { _type = value; OnPropertyChanged(); } }
        }

        /// <summary>最小值（int 类型有效）</summary>
        private int _min;
        public int Min
        {
            get => _min;
            set { if (_min != value) { _min = value; OnPropertyChanged(); } }
        }

        /// <summary>最大值（int 类型有效）</summary>
        private int _max = 15;
        public int Max
        {
            get => _max;
            set { if (_max != value) { _max = value; OnPropertyChanged(); } }
        }

        /// <summary>默认值（int 类型时为整数；string 类型时为字符串）</summary>
        private string _defaultValue = "0";
        public string DefaultValue
        {
            get => _defaultValue;
            set { if (_defaultValue != value) { _defaultValue = value; OnPropertyChanged(); } }
        }

        /// <summary>格式说明（int 时使用，如 "X2" 表示两位十六进制；空表示十进制）</summary>
        private string _intFormat = "";
        public string IntFormat
        {
            get => _intFormat;
            set { if (_intFormat != value) { _intFormat = value; OnPropertyChanged(); } }
        }

        /// <summary>说明</summary>
        private string _description = "";
        public string Description
        {
            get => _description;
            set { if (_description != value) { _description = value; OnPropertyChanged(); } }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? n = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    }

    /// <summary>
    /// 参数值（动作绑定模板时的实际取值）
    /// </summary>
    public class ParameterValue
    {
        public string Name { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
    }
}
