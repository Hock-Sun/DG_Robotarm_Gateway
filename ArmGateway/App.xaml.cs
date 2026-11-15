using System;
using System.IO;
using System.Text;
using System.Windows;
using KingtimeLicense.Wpf;
using KingtimeLicense.Wpf.Dialog;

namespace ArmGateway
{
    /// <summary>
    /// App.xaml 的交互逻辑：集成 Register 注册验证与主窗口拉起
    /// </summary>
    public partial class App : System.Windows.Application
    {
        public static LicenseService? LicenseService { get; private set; }

        protected override async void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            string appRoot = AppDomain.CurrentDomain.BaseDirectory;
            EnsureDefaultConfigFile(appRoot);

            if (!KingtimeLicense.Wpf.LicenseService.TryCreateFromConfigFile(appRoot, out var license, out var error))
            {
                System.Windows.MessageBox.Show($"{error}\n\n请在程序根目录 config.json 配置正确的 License 信息。",
                    "License 配置错误", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
                return;
            }

            LicenseService = license;

            // 调用 Register 弹窗验证组件
            var outcome = await LicensePrompt.EnsureLicensedAsync(license);
            if (outcome == LicensePromptOutcome.ExitRequested)
            {
                Shutdown(0);
                return;
            }

            // 验证通过，启动后台周期检查
            license.StartPeriodicCheck();

            // 启动主界面
            var mainWindow = new MainWindow();
            MainWindow = mainWindow;
            mainWindow.Show();
        }

        private static void EnsureDefaultConfigFile(string appRoot)
        {
            try
            {
                string configPath = Path.Combine(appRoot, "config.json");
                if (!File.Exists(configPath))
                {
                    // 默认东莞工业大数据项目 26_DG_YGADSJ
                    string defaultJson = @"{
  ""license"": {
    ""serverUrl"": ""https://show.kingtime.space"",
    ""projectId"": ""26_DG_YGADSJ"",
    ""code"": ""26_DG_YGADSJ"",
    ""checkIntervalHours"": 24
  }
}";
                    File.WriteAllText(configPath, defaultJson, Encoding.UTF8);
                }
            }
            catch
            {
                // 忽略非致命写错误，后续 TryCreateFromConfigFile 会有友好提示
            }
        }
    }
}
