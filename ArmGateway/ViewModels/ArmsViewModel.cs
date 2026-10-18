using System;
using System.Collections.ObjectModel;
using System.Linq;
using ArmGateway.Models;
using ArmGateway.Models.ArmLibrary;
using ArmGateway.Services;

namespace ArmGateway.ViewModels
{
    /// <summary>
    /// 机械臂连接配置页 ViewModel
    /// </summary>
    public class ArmsViewModel : BaseViewModel
    {
        private readonly AppConfig _config;
        private readonly ArmConnectionManager _connections;
        private readonly Func<ArmLibrary>? _libraryAccessor;
        private ArmConfig? _selected;

        public ObservableCollection<ArmConfig> Arms => _config.Arms;
        public ObservableCollection<ArmBrand> AvailableBrands =>
            _libraryAccessor != null ? _libraryAccessor().Brands : new ObservableCollection<ArmBrand>();

        public ArmConfig? Selected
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

        public RelayCommand AddCommand { get; }
        public RelayCommand RemoveCommand { get; }
        public RelayCommand ConnectCommand { get; }
        public RelayCommand DisconnectCommand { get; }

        public ArmsViewModel(AppConfig config, ArmConnectionManager connections, Func<ArmLibrary>? libraryAccessor = null)
        {
            _config = config;
            _connections = connections;
            _libraryAccessor = libraryAccessor;
            AddCommand = new RelayCommand(_ => AddArm());
            RemoveCommand = new RelayCommand(_ => RemoveArm(), _ => HasSelection);
            ConnectCommand = new RelayCommand(_ => Connect(), _ => HasSelection);
            DisconnectCommand = new RelayCommand(_ => Disconnect(), _ => HasSelection);

            if (Arms.Count > 0)
                Selected = Arms[0];
        }

        public void SyncConnections() => _connections.SyncFromConfig(Arms);

        private void AddArm()
        {
            var firstBrand = AvailableBrands.FirstOrDefault();
            var arm = new ArmConfig
            {
                Name = $"机械臂{Arms.Count + 1}",
                Port = firstBrand?.DefaultPort ?? 9760,
                BrandId = firstBrand?.Id ?? string.Empty,
            };
            Arms.Add(arm);
            Selected = arm;
        }

        private void RemoveArm()
        {
            if (Selected == null) return;
            var idx = Arms.IndexOf(Selected);
            Arms.Remove(Selected);
            Selected = Arms.Count > 0 ? Arms[Math.Min(idx, Arms.Count - 1)] : null;
        }

        private void Connect()
        {
            SyncConnections();
            if (Selected != null)
            {
                var c = _connections.GetById(Selected.Id);
                c?.Start();
            }
        }

        private void Disconnect()
        {
            if (Selected != null)
            {
                var c = _connections.GetById(Selected.Id);
                c?.StopAsync();
            }
        }
    }
}