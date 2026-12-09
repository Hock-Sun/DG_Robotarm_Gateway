using System;
using System.Collections.ObjectModel;
using System.Linq;
using ArmGateway.Models;
using ArmGateway.Models.ArmLibrary;
using ArmGateway.Services;

namespace ArmGateway.ViewModels
{
    /// <summary>
    /// 动作配置页 ViewModel（v1.3）：
    /// 动作 = N 个机械臂步骤（1..10） + 动作到位延时 + 多外设联动列表（条屏1/2/3、沙盘PLC、机械臂播放屏等）
    /// </summary>
    public class ActionsViewModel : BaseViewModel
    {
        private readonly AppConfig _config;
        private readonly ActionExecutor _executor;
        private readonly CommandDispatcher? _dispatcher;
        private readonly Func<ArmLibrary>? _lib;
        private ActionConfig? _selected;

        public ObservableCollection<ActionConfig> Actions => _config.Actions;

        /// <summary>下拉框用：所有可用机械臂</summary>
        public ObservableCollection<ArmConfig> AvailableArms => _config.Arms;

        /// <summary>当前选中动作所属品牌下的全部模板（用于步骤下拉框）</summary>
        public ObservableCollection<ArmCommandTemplate> BrandTemplates { get; } = new();

        /// <summary>当前选中动作的步骤包装 VM 列表</summary>
        public ObservableCollection<ArmStepRowViewModel> StepViewModels { get; } = new();

        public ActionConfig? Selected
        {
            get => _selected;
            set
            {
                if (SetProperty(ref _selected, value))
                {
                    OnPropertyChanged(nameof(HasSelection));
                    OnPropertyChanged(nameof(LinkedCommands));
                    RebuildForCurrentArm();
                    RebuildStepViewModels();
                }
            }
        }

        public bool HasSelection => _selected != null;

        public ObservableCollection<DeviceLinkCommand>? LinkedCommands => _selected?.LinkedCommands;

        public RelayCommand AddActionCommand { get; }
        public RelayCommand RemoveActionCommand { get; }
        public RelayCommand AddStepCommand { get; }
        public RelayCommand RemoveStepCommand { get; }
        public RelayCommand MoveUpCommand { get; }
        public RelayCommand MoveDownCommand { get; }
        public RelayCommand ExecuteCommand { get; }

        public RelayCommand AddLedScreenLinkCommand { get; }
        public RelayCommand AddPlcLinkCommand { get; }
        public RelayCommand AddPlayerLinkCommand { get; }
        public RelayCommand AddCustomLinkCommand { get; }
        public RelayCommand RemoveLinkCommand { get; }
        public RelayCommand TestSendLinkCommand { get; }

        public ActionsViewModel(AppConfig config, ActionExecutor executor, Func<ArmLibrary>? libraryAccessor, CommandDispatcher? dispatcher = null)
        {
            _config = config;
            _executor = executor;
            _lib = libraryAccessor;
            _dispatcher = dispatcher;

            AddActionCommand = new RelayCommand(_ => AddAction());
            RemoveActionCommand = new RelayCommand(_ => RemoveAction(), _ => HasSelection);
            AddStepCommand = new RelayCommand(_ => AddStep(), _ => HasSelection);
            RemoveStepCommand = new RelayCommand(p => RemoveStep(p as ArmStepRowViewModel), p => p is ArmStepRowViewModel);
            MoveUpCommand = new RelayCommand(p => MoveStep(p as ArmStepRowViewModel, -1), p => p is ArmStepRowViewModel);
            MoveDownCommand = new RelayCommand(p => MoveStep(p as ArmStepRowViewModel, +1), p => p is ArmStepRowViewModel);
            ExecuteCommand = new RelayCommand(_ => Execute(), _ => HasSelection);

            AddLedScreenLinkCommand = new RelayCommand(_ => AddPredefinedLink("条屏", "条屏", 9001, SyncedTransport.Udp, SyncedDataFormat.Utf8String, "screen standby", LinkTriggerTiming.AfterArmComplete), _ => HasSelection);
            AddPlcLinkCommand = new RelayCommand(_ => AddPredefinedLink("沙盘PLC灯光", "沙盘PLC", 9002, SyncedTransport.Udp, SyncedDataFormat.Hex, "01 05 00 00 00 00", LinkTriggerTiming.AfterArmComplete), _ => HasSelection);
            AddPlayerLinkCommand = new RelayCommand(_ => AddPredefinedLink("机械臂播放端", "播放屏", 9000, SyncedTransport.Udp, SyncedDataFormat.Utf8String, "play {N}", LinkTriggerTiming.WithArmStart), _ => HasSelection);
            AddCustomLinkCommand = new RelayCommand(_ => AddPredefinedLink("新联动设备", "自定义", 9000, SyncedTransport.Udp, SyncedDataFormat.Utf8String, "", LinkTriggerTiming.AfterArmComplete), _ => HasSelection);

            RemoveLinkCommand = new RelayCommand(p => RemoveLink(p as DeviceLinkCommand), p => p is DeviceLinkCommand);
            TestSendLinkCommand = new RelayCommand(p => TestSendLink(p as DeviceLinkCommand), p => p is DeviceLinkCommand);

            if (Actions.Count > 0)
                Selected = Actions[0];
        }

        private string? _currentLoadedBrandId;

        public void RebuildForCurrentArm()
        {
            if (_selected == null)
            {
                BrandTemplates.Clear();
                _currentLoadedBrandId = null;
                return;
            }

            var brand = GetBrandForSelected();
            var brandId = brand?.Id;

            // 仅在品牌确实变更时才清空重建 BrandTemplates，避免引起 UI ComboBox 选区重置震荡
            if (_currentLoadedBrandId != brandId || BrandTemplates.Count == 0)
            {
                BrandTemplates.Clear();
                if (brand != null)
                {
                    foreach (var tpl in brand.Commands) BrandTemplates.Add(tpl);
                }
                _currentLoadedBrandId = brandId;
            }

            foreach (var svm in StepViewModels) svm.OnBrandChanged(brand);
        }

        public void RebuildStepViewModels()
        {
            StepViewModels.Clear();
            if (_selected == null) return;
            var brand = GetBrandForSelected();
            for (int i = 0; i < _selected.ArmSteps.Count; i++)
            {
                var svm = new ArmStepRowViewModel(_selected.ArmSteps[i]) { Index = i };
                svm.OnBrandChanged(brand);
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
            var act = new ActionConfig
            {
                Name = $"动作{Actions.Count + 1}",
                ArmMoveDurationMs = 3000
            };
            if (AvailableArms.Count > 0)
                act.ArmId = AvailableArms[0].Id;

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
            if (Selected.ArmSteps.Count >= 10) return;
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

        private void AddPredefinedLink(string name, string category, int port, SyncedTransport transport, SyncedDataFormat format, string payload, LinkTriggerTiming timing)
        {
            if (Selected == null) return;
            var cmd = new DeviceLinkCommand
            {
                Name = $"{name}{(Selected.LinkedCommands.Count(l => l.DeviceCategory == category) + 1)}",
                DeviceCategory = category,
                TargetIp = "127.0.0.1",
                TargetPort = port,
                Transport = transport,
                DataFormat = format,
                Payload = payload,
                Timing = timing
            };
            Selected.LinkedCommands.Add(cmd);
        }

        private void RemoveLink(DeviceLinkCommand? link)
        {
            if (Selected == null || link == null) return;
            Selected.LinkedCommands.Remove(link);
        }

        private async void TestSendLink(DeviceLinkCommand? link)
        {
            if (link == null || _dispatcher == null) return;
            await _dispatcher.SendAsync(link);
        }
    }
}
