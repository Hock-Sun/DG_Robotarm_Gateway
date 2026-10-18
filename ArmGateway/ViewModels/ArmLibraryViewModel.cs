using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Linq;
using ArmGateway.Models.ArmLibrary;
using ArmGateway.Services;
using Win32 = Microsoft.Win32;

namespace ArmGateway.ViewModels
{
    /// <summary>
    /// 机械臂库管理 VM：品牌列表 + 当前选中品牌的指令列表 + CRUD + 导入导出
    /// </summary>
    public class ArmLibraryViewModel : BaseViewModel
    {
        private readonly ArmLibrary _library;
        private readonly ArmLibraryStore _store;
        private readonly LogService _log;

        public ObservableCollection<ArmBrand> Brands => _library.Brands;

        private ArmBrand? _selectedBrand;
        public ArmBrand? SelectedBrand
        {
            get => _selectedBrand;
            set
            {
                if (SetProperty(ref _selectedBrand, value))
                {
                    OnPropertyChanged(nameof(HasBrand));
                    OnPropertyChanged(nameof(SelectedBrandName));
                    OnPropertyChanged(nameof(SelectedBrandDescription));
                    OnPropertyChanged(nameof(SelectedBrandDefaultPort));
                    OnPropertyChanged(nameof(SelectedBrandProtocolsText));
                    OnPropertyChanged(nameof(BrandCommands));
                }
            }
        }

        public bool HasBrand => _selectedBrand != null;
        public string SelectedBrandName
        {
            get => _selectedBrand?.Name ?? string.Empty;
            set { if (_selectedBrand != null) { _selectedBrand.Name = value; OnPropertyChanged(); } }
        }
        public string SelectedBrandDescription
        {
            get => _selectedBrand?.Description ?? string.Empty;
            set { if (_selectedBrand != null) { _selectedBrand.Description = value; OnPropertyChanged(); } }
        }
        public int SelectedBrandDefaultPort
        {
            get => _selectedBrand?.DefaultPort ?? 9760;
            set { if (_selectedBrand != null) { _selectedBrand.DefaultPort = value; OnPropertyChanged(); } }
        }
        public string SelectedBrandProtocolsText
        {
            get => _selectedBrand == null ? "" : string.Join(", ", _selectedBrand.SupportedProtocols);
        }

        /// <summary>当前选中品牌的指令模板列表（视图直接绑定）</summary>
        public ObservableCollection<ArmCommandTemplate>? BrandCommands
            => _selectedBrand?.Commands;

        private ArmCommandTemplate? _selectedCommand;
        public ArmCommandTemplate? SelectedCommand
        {
            get => _selectedCommand;
            set
            {
                if (SetProperty(ref _selectedCommand, value))
                {
                    OnPropertyChanged(nameof(HasCommand));
                }
            }
        }
        public bool HasCommand => _selectedCommand != null;

        public RelayCommand AddBrandCommand { get; }
        public RelayCommand RemoveBrandCommand { get; }
        public RelayCommand AddCommandCommand { get; }
        public RelayCommand RemoveCommandCommand { get; }
        public RelayCommand MoveUpCommand { get; }
        public RelayCommand MoveDownCommand { get; }
        public RelayCommand SaveCommand { get; }
        public RelayCommand ImportCommand { get; }
        public RelayCommand ExportCommand { get; }

        public ArmLibraryViewModel(ArmLibrary library, ArmLibraryStore store, LogService log)
        {
            _library = library;
            _store = store;
            _log = log;

            // 监听所有品牌的 Commands 集合变化，让 BrandCommands 属性刷新
            _library.Brands.CollectionChanged += OnBrandsCollectionChanged;
            foreach (var b in _library.Brands)
            {
                AttachBrand(b);
            }

            if (_library.Brands.Count > 0)
                SelectedBrand = _library.Brands[0];

            AddBrandCommand = new RelayCommand(_ => AddBrand());
            RemoveBrandCommand = new RelayCommand(_ => RemoveBrand(), _ => HasBrand && _library.Brands.Count > 1);
            AddCommandCommand = new RelayCommand(_ => AddCommand(), _ => HasBrand);
            RemoveCommandCommand = new RelayCommand(_ => RemoveCommand(), _ => HasCommand);
            MoveUpCommand = new RelayCommand(_ => Move(-1), _ => HasCommand && CanMove(-1));
            MoveDownCommand = new RelayCommand(_ => Move(+1), _ => HasCommand && CanMove(+1));
            SaveCommand = new RelayCommand(_ => Save());
            ImportCommand = new RelayCommand(_ => Import());
            ExportCommand = new RelayCommand(_ => Export(), _ => HasBrand);
        }

        private void OnBrandsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.NewItems != null)
                foreach (ArmBrand b in e.NewItems) AttachBrand(b);
            OnPropertyChanged(nameof(Brands));
            OnPropertyChanged(nameof(BrandCommands));
        }

        private void AttachBrand(ArmBrand b)
        {
            b.PropertyChanged += OnBrandPropertyChanged;
        }

        private void OnBrandPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ArmBrand.Name))
                OnPropertyChanged(nameof(SelectedBrandName));
            else if (e.PropertyName == nameof(ArmBrand.Description))
                OnPropertyChanged(nameof(SelectedBrandDescription));
            else if (e.PropertyName == nameof(ArmBrand.DefaultPort))
                OnPropertyChanged(nameof(SelectedBrandDefaultPort));
            else if (e.PropertyName == nameof(ArmBrand.SupportedProtocols))
                OnPropertyChanged(nameof(SelectedBrandProtocolsText));
        }

        private void AddBrand()
        {
            var newBrand = new ArmBrand
            {
                Name = "新品牌",
                Description = "在此添加品牌说明",
                DefaultPort = 9760,
            };
            newBrand.SupportedProtocols.Add(ProtocolKind.ModbusTcp);
            newBrand.Commands.Add(new ArmCommandTemplate
            {
                Name = "示例指令",
                Protocol = ProtocolKind.ModbusTcp,
                PayloadTemplate = "00 00 00 00 00 06 01 06 00 00 00 01",
            });
            _library.Brands.Add(newBrand);
            SelectedBrand = newBrand;
            _log.Info($"已新增品牌 [{newBrand.Name}]，记得点[保存库]");
        }

        private void RemoveBrand()
        {
            if (_selectedBrand == null) return;
            if (System.Windows.MessageBox.Show($"确认删除品牌 [{_selectedBrand.Name}]？", "删除品牌",
                    System.Windows.MessageBoxButton.OKCancel, System.Windows.MessageBoxImage.Warning) != System.Windows.MessageBoxResult.OK)
                return;
            var idx = _library.Brands.IndexOf(_selectedBrand);
            _library.Brands.Remove(_selectedBrand);
            if (_library.Brands.Count > 0)
                SelectedBrand = _library.Brands[Math.Min(idx, _library.Brands.Count - 1)];
            _log.Info("已删除品牌，记得点[保存库]");
        }

        private void AddCommand()
        {
            if (_selectedBrand == null) return;
            var tpl = new ArmCommandTemplate
            {
                Name = "新指令",
                Protocol = _selectedBrand.SupportedProtocols.FirstOrDefault(),
                PayloadTemplate = "00 00 00 00 00 06 01 06 00 00 00 01",
            };
            _selectedBrand.Commands.Add(tpl);
            SelectedCommand = tpl;
            OnPropertyChanged(nameof(BrandCommands));
        }

        private void RemoveCommand()
        {
            if (_selectedBrand == null || _selectedCommand == null) return;
            _selectedBrand.Commands.Remove(_selectedCommand);
            SelectedCommand = _selectedBrand.Commands.LastOrDefault();
            OnPropertyChanged(nameof(BrandCommands));
        }

        private bool CanMove(int delta)
        {
            if (_selectedBrand == null || _selectedCommand == null) return false;
            var idx = _selectedBrand.Commands.IndexOf(_selectedCommand);
            var target = idx + delta;
            return target >= 0 && target < _selectedBrand.Commands.Count;
        }

        private void Move(int delta)
        {
            if (!CanMove(delta)) return;
            var idx = _selectedBrand!.Commands.IndexOf(_selectedCommand!);
            var newIdx = idx + delta;
            _selectedBrand.Commands.Move(idx, newIdx);
            OnPropertyChanged(nameof(BrandCommands));
        }

        private void Save()
        {
            if (_store.Save(_library))
            {
                System.Windows.MessageBox.Show("库已保存", "保存成功", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
            }
            else
            {
                System.Windows.MessageBox.Show("保存失败，请查看日志", "保存失败", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
        }

        private void Import()
        {
            var dlg = new Win32.OpenFileDialog
            {
                Filter = "JSON 文件|*.json|所有文件|*.*",
                Title = "导入品牌定义",
            };
            if (dlg.ShowDialog() != true) return;
            var brand = _store.ImportBrand(dlg.FileName);
            if (brand == null)
            {
                System.Windows.MessageBox.Show("导入失败，请检查文件格式", "导入失败", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                return;
            }
            _library.Brands.Add(brand);
            SelectedBrand = brand;
            _log.Success($"已导入品牌 [{brand.Name}]");
        }

        private void Export()
        {
            if (_selectedBrand == null) return;
            var dlg = new Win32.SaveFileDialog
            {
                Filter = "JSON 文件|*.json",
                Title = "导出品牌定义",
                FileName = $"{_selectedBrand.Name}-品牌定义.json",
            };
            if (dlg.ShowDialog() != true) return;
            if (_store.ExportBrand(_selectedBrand, dlg.FileName))
                _log.Success($"已导出品牌到 {dlg.FileName}");
            else
                System.Windows.MessageBox.Show("导出失败，请查看日志", "导出失败", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
        }
    }
}
