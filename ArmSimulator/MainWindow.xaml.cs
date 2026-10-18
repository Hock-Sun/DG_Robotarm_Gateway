using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using ArmSimulator.Models;
using ArmSimulator.ViewModels;
using ArmSimulator.Views;

namespace ArmSimulator
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            Closing += OnClosing;
        }

        private void OnClosing(object? sender, CancelEventArgs e)
        {
            // 关闭前保存配置
            if (DataContext is MainViewModel vm)
            {
                try { vm.SaveConfig(); } catch { }
                vm.Dispose();
            }
        }

        private void OnAboutClick(object sender, RoutedEventArgs e)
        {
            var about = new Window
            {
                Title = "关于 - 机械臂模拟器",
                Width = 800,
                Height = 700,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x0D, 0x11, 0x17)),
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xE6, 0xED, 0xF3)),
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei"),
                Content = new AboutView
                {
                    DataContext = DataContext is MainViewModel vm ? vm.AboutVm : new AboutViewModel()
                }
            };
            about.ShowDialog();
        }

        // ===== 自动应答预设规则 =====
        private void OnAddVersionQueryPreset(object sender, RoutedEventArgs e)
        {
            if (DataContext is MainViewModel vm)
            {
                vm.AddPresetRuleCommand.Execute(MainViewModel.PresetKind.VersionQuery);
            }
        }

        private void OnAddModbusStartPreset(object sender, RoutedEventArgs e)
        {
            if (DataContext is MainViewModel vm)
            {
                vm.AddPresetRuleCommand.Execute(MainViewModel.PresetKind.ModbusStartEcho);
            }
        }

        private void OnAddModbusVideoPreset(object sender, RoutedEventArgs e)
        {
            if (DataContext is MainViewModel vm)
            {
                vm.AddPresetRuleCommand.Execute(MainViewModel.PresetKind.ModbusVideoEcho);
            }
        }

        private void OnAddEmptyRule(object sender, RoutedEventArgs e)
        {
            if (DataContext is MainViewModel vm)
            {
                vm.AddRuleCommand.Execute(null);
            }
        }

        private void OnRemoveRuleClick(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.Tag is AutoReplyRule rule)
            {
                if (DataContext is MainViewModel vm)
                {
                    vm.RemoveRuleCommand.Execute(rule);
                }
            }
        }
    }
}
