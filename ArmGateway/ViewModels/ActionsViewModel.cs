using System;
using System.Collections.ObjectModel;
using ArmGateway.Models;
using ArmGateway.Models.ArmLibrary;
using ArmGateway.Services;

namespace ArmGateway.ViewModels
{
    /// <summary>
    /// 动作配置页 ViewModel
    /// </summary>
    public class ActionsViewModel : BaseViewModel
    {
        private readonly AppConfig _config;
        private readonly ActionExecutor _executor;
        private readonly Func<ArmLibrary>? _libraryAccessor;
        private ActionConfig? _selected;

        public ObservableCollection<ActionConfig> Actions => _config.Actions;

        /// <summary>下拉框用：所有可用机械臂</summary>
        public ObservableCollection<ArmConfig> AvailableArms => _config.Arms;

        public ActionConfig? Selected
        {
            get => _selected;
            set
            {
                if (SetProperty(ref _selected, value))
                {
                    OnPropertyChanged(nameof(HasSelection));
                }
            }
        }

        public bool HasSelection => _selected != null;

        public RelayCommand AddActionCommand { get; }
        public RelayCommand RemoveActionCommand { get; }
        public RelayCommand AddSyncedCommandCommand { get; }
        public RelayCommand RemoveSyncedCommandCommand { get; }
        public RelayCommand ExecuteCommand { get; }

        public ActionsViewModel(AppConfig config, ActionExecutor executor, Func<ArmLibrary>? libraryAccessor = null)
        {
            _config = config;
            _executor = executor;
            _libraryAccessor = libraryAccessor;
            AddActionCommand = new RelayCommand(_ => AddAction());
            RemoveActionCommand = new RelayCommand(_ => RemoveAction(), _ => HasSelection);
            AddSyncedCommandCommand = new RelayCommand(_ => AddSyncedCommand(), _ => HasSelection);
            RemoveSyncedCommandCommand = new RelayCommand(p => RemoveSyncedCommand(p), _ => HasSelection);
            ExecuteCommand = new RelayCommand(_ => Execute(), _ => HasSelection);

            if (Actions.Count > 0)
                Selected = Actions[0];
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
                ArmCommand = new ArmCommand
                {
                    Name = "启动机械臂",
                    Format = ArmCommandFormat.ModbusTcp,
                    Payload = "01 06 4E 23 00 01",
                    WaitReplyMs = 1500
                }
            };
            if (AvailableArms.Count > 0)
                act.ArmId = AvailableArms[0].Id;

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

        private void AddSyncedCommand()
        {
            if (Selected == null) return;
            var sc = new SyncedCommand
            {
                Name = $"联动指令{Selected.SyncedCommands.Count + 1}",
                Transport = SyncedTransport.Udp,
                TargetIp = "127.0.0.1",
                TargetPort = 9000,
                DataFormat = SyncedDataFormat.Hex,
                Payload = "01 05 00 A0 FF 00"
            };
            Selected.SyncedCommands.Add(sc);
        }

        private void RemoveSyncedCommand(object? parameter)
        {
            if (Selected == null || parameter is not SyncedCommand sc) return;
            Selected.SyncedCommands.Remove(sc);
        }
    }
}