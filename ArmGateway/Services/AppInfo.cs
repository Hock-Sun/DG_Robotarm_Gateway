using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;

namespace ArmGateway.Services
{
    /// <summary>
    /// 应用版本与版权信息（从 csproj 的 Version / Product / Company / Copyright 元数据读取）
    /// </summary>
    public static class AppInfo
    {
        public static string AppName { get; }
        public static string Version { get; }
        public static string InformationalVersion { get; }
        public static string Company { get; }
        public static string Copyright { get; }
        public static string BuildDate { get; }
        public static string FilePath { get; }
        public static string Description { get; }

        static AppInfo()
        {
            var asm = Assembly.GetExecutingAssembly();
            var productAttr = asm.GetCustomAttribute<AssemblyProductAttribute>();
            var companyAttr = asm.GetCustomAttribute<AssemblyCompanyAttribute>();
            var copyrightAttr = asm.GetCustomAttribute<AssemblyCopyrightAttribute>();
            var infoAttr = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
            var descAttr = asm.GetCustomAttribute<AssemblyDescriptionAttribute>();

            AppName = productAttr?.Product ?? asm.GetName().Name ?? "ArmGateway";
            Version = asm.GetName().Version?.ToString() ?? "1.0.0.0";
            InformationalVersion = infoAttr?.InformationalVersion ?? Version;
            Company = companyAttr?.Company ?? "金泰集团";
            Copyright = copyrightAttr?.Copyright ?? "知识产权所有：金泰集团";
            Description = descAttr?.Description ?? "机械臂 TCP 长连接 + 联动 UDP/TCP 指令 + 外部 UDP 触发";

            try
            {
                FilePath = asm.Location;
                BuildDate = File.Exists(FilePath)
                    ? File.GetLastWriteTime(FilePath).ToString("yyyy-MM-dd HH:mm")
                    : DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            }
            catch
            {
                FilePath = "(未知)";
                BuildDate = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            }
        }
    }
}
