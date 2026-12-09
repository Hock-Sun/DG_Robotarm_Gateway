using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using ArmGateway.Models;
using ArmGateway.Models.ArmLibrary;

namespace ArmGateway.ViewModels
{
    /// <summary>
    /// ArmCommandStep 的 UI 包装：负责暴露动态属性（当前模板、参数行列表），
    /// 让 XAML 可以响应 INPC 通知并自动刷新参数编辑区。
    /// 真实数据仍在 Step 上，包装只做"找模板 + 算参数行"。
    /// </summary>
    public class ArmStepRowViewModel : INotifyPropertyChanged
    {
        private readonly ArmCommandStep _step;
        private ArmCommandTemplate? _currentTemplate;
        private ArmBrand? _currentBrand;

        public ArmCommandStep Step => _step;
        public int Index { get; set; }
        public string DisplayName => $"第 {Index + 1} 步";

        /// <summary>当前步骤的动态参数行（来自当前模板的 Parameters 定义 + 步骤的取值）</summary>
        public ObservableCollection<ParameterRowViewModel> ParameterRows { get; } = new();

        /// <summary>当前步骤选中的模板（绑 ComboBox.SelectedItem）</summary>
        public ArmCommandTemplate? CurrentTemplate
        {
            get => _currentTemplate;
            set
            {
                // WPF ComboBox 在 ItemsSource 清空、重构或控件卸载时会自动将 SelectedItem 置为 null。
                // 绝不能在非用户显式操作时将已保存的 _step.TemplateId 抹除！
                if (value == null)
                {
                    if (string.IsNullOrEmpty(_step.TemplateId))
                    {
                        _currentTemplate = null;
                        RebuildParameterRows();
                        OnPropertyChanged();
                        OnPropertyChanged(nameof(HasTemplate));
                    }
                    return;
                }

                var newId = value.Id ?? string.Empty;
                if (_currentTemplate?.Id == newId && _step.TemplateId == newId) return;

                _currentTemplate = value;
                _step.TemplateId = newId;
                RebuildParameterRows();
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasTemplate));
            }
        }

        public bool HasTemplate => _currentTemplate != null;

        public ArmStepRowViewModel(ArmCommandStep step)
        {
            _step = step;
        }

        /// <summary>
        /// 当所属动作的 ArmId 变化（导致品牌变化）时由 ViewModel 调用：
        /// 根据新品牌重新解析当前模板，并刷新参数行。
        /// </summary>
        public void OnBrandChanged(ArmBrand? brand)
        {
            _currentBrand = brand;
            if (brand != null && !string.IsNullOrEmpty(_step.TemplateId))
            {
                _currentTemplate = brand.Commands.FirstOrDefault(c => c.Id == _step.TemplateId);
            }
            else
            {
                _currentTemplate = null;
            }
            RebuildParameterRows();
            OnPropertyChanged(nameof(CurrentTemplate));
            OnPropertyChanged(nameof(HasTemplate));
        }

        private void RebuildParameterRows()
        {
            ParameterRows.Clear();
            if (_currentTemplate == null) return;
            foreach (var def in _currentTemplate.Parameters)
            {
                var existing = _step.ParameterValues.FirstOrDefault(pv => pv.Name == def.Name);
                if (existing == null)
                {
                    existing = new ParameterValue { Name = def.Name, Value = def.DefaultValue };
                    _step.ParameterValues.Add(existing);
                }
                ParameterRows.Add(new ParameterRowViewModel(def, existing));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string? n = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    }

    /// <summary>
    /// 单个参数行：参数定义 + 实际取值（双向绑到 TextBox）
    /// </summary>
    public class ParameterRowViewModel : INotifyPropertyChanged
    {
        private readonly ParameterValue _value;

        public ArmCommandParameter Def { get; }
        public string Label => string.IsNullOrEmpty(Def.Label) ? Def.Name : Def.Label;
        public string Hint
        {
            get
            {
                if (Def.Type == "int")
                {
                    var range = (Def.Min > 0 || Def.Max > 0) ? $"（{Def.Min}..{Def.Max}）" : "";
                    var fmt = string.IsNullOrEmpty(Def.IntFormat) ? "十进制" : $"X{Def.IntFormat.TrimStart('X')}";
                    return $"整数 {fmt}{range}";
                }
                return "字符串";
            }
        }

        public string CurrentValue
        {
            get => _value.Value;
            set
            {
                if (_value.Value == value) return;
                _value.Value = value;
                OnPropertyChanged();
            }
        }

        public ParameterRowViewModel(ArmCommandParameter def, ParameterValue value)
        {
            Def = def;
            _value = value;
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string? n = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    }
}
