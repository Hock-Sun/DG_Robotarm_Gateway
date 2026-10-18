using ArmSimulator.Services;

namespace ArmSimulator.ViewModels
{
    /// <summary>
    /// 关于页 ViewModel：展示版本、构建时间、版权等静态信息
    /// </summary>
    public class AboutViewModel : BaseViewModel
    {
        public string AppName => AppInfo.AppName;
        public string Version => AppInfo.Version;
        public string InformationalVersion => AppInfo.InformationalVersion;
        public string Company => AppInfo.Company;
        public string Copyright => AppInfo.Copyright;
        public string BuildDate => AppInfo.BuildDate;
        public string FilePath => AppInfo.FilePath;
        public string Description => AppInfo.Description;
        public string FrameworkVersion => $"net{System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription.Replace(".NET ", "").Replace(" ", "")}";
    }
}
