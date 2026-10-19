using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using ArmGateway.Models;
using ArmGateway.Models.ArmLibrary;
using ArmGateway.Services;

namespace ArmGateway.ViewModels
{
    /// <summary>
    /// 动作配置页 ViewModel（v1.2）：
    /// 动作 = N 个机械臂步骤（1..10）+ 0/1 个视频联动指令。
    /// 步骤必须用模板（无"原始模式"），视频联动可选启用。
    /// </summary>
    public class ActionsViewModel : BaseViewModel
    {
        private readonly AppConfig _config;
        private readonly ActionExecutor _executor;
        private readonly Func<ArmLibrary>? _lib;
        private ActionConfig? _selected;

        public ObservableCollection<ActionConfig> Actions => _config.Actions;

        /// <summary>下拉框用：所有可用机械臂</summary>
        public ObservableCollection<ArmConfig> AvailableArms => _config.Arms;

        /// <summary>当前选中动作所属品牌下的全部模板（用于步骤下拉框）</summary>
        public ObservableCollection<ArmCommandTemplate> BrandTemplates { get; } = new();

        /// <summary>当前选中动作的步骤包装 VM 列表（用于 UI 渲染和编辑）</summary>
        public ObservableCollection<ArmStepRowViewModel> StepViewModels { get; } = new();

        public ActionConfig? Selected
        {
            get => _selected;
            set
            {
                if (SetProperty(ref _selected, value))
                {
                    OnPropertyChanged(nameof(HasSelection));
                    OnPropertyChanged(nameof(VideoCommandEnabled));
                    OnPropertyChanged(nameof(VideoCommand));
                    RebuildForCurrentArm();
                    RebuildStepViewModels();
                }
            }
        }

        public bool HasSelection => _selected != null;

        /// <summary>当前动作的 VideoCommand 引用（用于编辑器 DataContext 绑定）</summary>
        public VideoPlayerCommand? VideoCommand => _selected?.VideoCommand;

        /// <summary>视频联动启用开关（包装 _selected.VideoCommand != null）</summary>
        public bool VideoCommandEnabled
        {
            get => _selected?.VideoCommand != null;
            set
            {
                if (_selected == null) return;
                if (value && _selected.VideoCommand == null)
                {
                    _selected.VideoCommand = new VideoPlayerCommand();
                }
                else if (!value && _selected.VideoCommand != null)
                {
                    _selected.VideoCommand = null;
                }
                else
                {
                    return; // 状态未变
                }
                OnPropertyChanged(nameof(VideoCommandEnabled));
                OnPropertyChanged(nameof(VideoCommand));
            }
        }

        public RelayCommand AddActionCommand { get; }
        public RelayCommand RemoveActionCommand { get; }
        public RelayCommand AddStepCommand { get; }
        public RelayCommand RemoveStepCommand { get; }
        public RelayCommand MoveUpCommand { get; }
        public RelayCommand MoveDownCommand { get; }
        public RelayCommand ExecuteCommand { get; }

        public ActionsViewModel(AppConfig config, ActionExecutor executor, Func<ArmLibrary>? libraryAccessor)
        {
            _config = config;
            _executor = executor;
            _lib = libraryAccessor;

            AddActionCommand = new RelayCommand(_ => AddAction());
            RemoveActionCommand = new RelayCommand(_ => RemoveAction(), _ => HasSelection);
            AddStepCommand = new RelayCommand(_ => AddStep(), _ => HasSelection);
            RemoveStepCommand = new RelayCommand(p => RemoveStep(p as ArmStepRowViewModel), p => p is ArmStepRowViewModel);
            MoveUpCommand = new RelayCommand(p => MoveStep(p as ArmStepRowViewModel, -1), p => p is ArmStepRowViewModel);
            MoveDownCommand = new RelayCommand(p => MoveStep(p as ArmStepRowViewModel, +1), p => p is ArmStepRowViewModel);
            ExecuteCommand = new RelayCommand(_ => Execute(), _ => HasSelection);

            if (Actions.Count > 0)
                Selected = Actions[0];
        }

        /// <summary>
        /// 当动作的 ArmId 变化时（由 View 代码-behind 的 ComboBox.SelectionChanged 触发），
        /// 重建 BrandTemplates + 重新解析所有步骤的当前模板 + 重建参数行。
        /// </summary>
        public void RebuildForCurrentArm()
        {
            BrandTemplates.Clear();
            if (_selected == null) return;
            var brand = GetBrandForSelected();
            if (brand == null) return;
            foreach (var tpl in brand.Commands) BrandTemplates.Add(tpl);
            // 同步每个步骤的当前模板（和参数行）
            foreach (var svm in StepViewModels) svm.OnBrandChanged(brand);
        }

        private void RebuildStepViewModels()
        {
            StepViewModels.Clear();
            if (_selected == null) return;
            for (int i = 0; i < _selected.ArmSteps.Count; i++)
            {
                var svm = new ArmStepRowViewModel(_selected.ArmSteps[i]) { Index = i };
                svm.OnBrandChanged(GetBrandForSelected());
                StepViewModels.Add(svm);
            }
        }

        private ArmBrand? GetBrandForSelected()
        {
            if (_selected == null || _lib == null) return null;
            var lib = _lib();
            if (lib == null) return null;
            var arm = _config.Arms.FirstOrDefault(a => a.Id == _selected.ArmId);
            if (arm == null || string.IsNullOrEmpty(arm.BrandId)) return null;
            return lib.Brands.FirstOrDefault(b => b.Id == arm.BrandId);
        }

        public async void Execute()
        {
            if (Selected == null) return;
            await _executor.ExecuteAsync(Selected);
        }

        private void AddAction()
        {
            var act = new ActionConfig { Name = $"动作{Actions.Count + 1}" };
            if (AvailableArms.Count > 0)
                act.ArmId = AvailableArms[0].Id;

            // 默认放一个空步骤
            act.ArmSteps.Add(new ArmCommandStep { Name = "步骤 1" });

            Actions.Add(act);
            Selected = act;
        }

        private void RemoveAction()
        {
            if (Selected == null) return;
            var idx = Actions.IndexOf(Selected);
            Actions.Remove(Selected);
            Selected = Actions.Count > 0 ? Actions[Math.Min(idx, Actions.Count - 1)] : null;
        }

        private void AddStep()
        {
            if (Selected == null) return;
            if (Selected.ArmSteps.Count >= 10)
            {
                // 限制上限 10
                return;
            }
            var newStep = new ArmCommandStep { Name = $"步骤 {Selected.ArmSteps.Count + 1}" };
            Selected.ArmSteps.Add(newStep);
            var svm = new ArmStepRowViewModel(newStep) { Index = Selected.ArmSteps.Count - 1 };
            svm.OnBrandChanged(GetBrandForSelected());
            StepViewModels.Add(svm);
        }

        private void RemoveStep(ArmStepRowViewModel? svm)
        {
            if (Selected == null || svm == null) return;
            var idx = StepViewModels.IndexOf(svm);
            if (idx < 0) return;
            Selected.ArmSteps.RemoveAt(idx);
            StepViewModels.RemoveAt(idx);
            for (int i = idx; i < StepViewModels.Count; i++)
                StepViewModels[i].Index = i;
        }

        private void MoveStep(ArmStepRowViewModel? svm, int delta)
        {
            if (Selected == null || svm == null) return;
            var idx = StepViewModels.IndexOf(svm);
            if (idx < 0) return;
            var newIdx = idx + delta;
            if (newIdx < 0 || newIdx >= StepViewModels.Count) return;

            Selected.ArmSteps.Move(idx, newIdx);
            StepViewModels.Move(idx, newIdx);
            for (int i = 0; i < StepViewModels.Count; i++)
                StepViewModels[i].Index = i;
        }
    }
}
