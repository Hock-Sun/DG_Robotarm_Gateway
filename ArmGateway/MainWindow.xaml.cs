using System.ComponentModel;
using System.Windows;
using ArmGateway.ViewModels;

namespace ArmGateway
{
    public partial class MainWindow : Window
    {
        private readonly MainViewModel _viewModel;
        private bool _reallyClose;

        public MainWindow()
        {
            InitializeComponent();
            _viewModel = (MainViewModel)DataContext;

            // 托盘事件
            _viewModel.ShowWindowRequested += ShowFromTray;
            _viewModel.ExitRequested += () =>
            {
                _reallyClose = true;
                Close();
            };

            // 启动时根据配置决定是否最小化到托盘
            Loaded += OnLoaded;
            StateChanged += OnStateChanged;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (_viewModel.SettingsVm.AutoMinimizeToTray)
            {
                MinimizeToTray();
            }
            else
            {
                _viewModel.TrayService.Show();
                _viewModel.TrayService.SetToolTip("机械臂联动控制网关 - 运行中");
            }
        }

        private void OnStateChanged(object? sender, System.EventArgs e)
        {
            // 用户手动点最小化按钮也走托盘逻辑
            if (WindowState == WindowState.Minimized && _viewModel.SettingsVm.AutoMinimizeToTray)
            {
                MinimizeToTray();
            }
        }

        private void MinimizeToTray()
        {
            Hide();
            _viewModel.TrayService.Show();
            _viewModel.TrayService.ShowBalloon("机械臂联动控制网关", "程序已最小化到托盘，双击或右键菜单恢复窗口");
        }

        private void ShowFromTray()
        {
            Show();
            WindowState = WindowState.Normal;
            Activate();
            _viewModel.TrayService.Hide();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            // 关闭前保存配置
            try
            {
                _viewModel.SaveConfigCommand.Execute(null);
            }
            catch { /* best effort */ }

            // 如果启用了"最小化到托盘"且不是真正的退出 → 取消关闭、隐藏到托盘
            if (!_reallyClose && _viewModel.SettingsVm.AutoMinimizeToTray)
            {
                e.Cancel = true;
                MinimizeToTray();
                return;
            }

            // 软件真正退出前发送沙盘灯光全关指令
            _viewModel.SendExitLightOffBlocking();

            _viewModel.Dispose();
            base.OnClosing(e);
        }
    }
}