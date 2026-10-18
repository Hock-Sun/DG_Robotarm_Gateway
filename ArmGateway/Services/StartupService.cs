using System;
using Microsoft.Win32;

namespace ArmGateway.Services
{
    /// <summary>
    /// 开机自启动：读写 HKCU\Software\Microsoft\Windows\CurrentVersion\Run
    /// 使用 HKCU 而非 HKLM，无需管理员权限
    /// </summary>
    public class StartupService
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "ArmGateway";

        private readonly LogService _log;

        public StartupService(LogService log)
        {
            _log = log;
        }

        /// <summary>查询当前系统是否已为当前用户启用开机自启动</summary>
        public bool IsRegistered()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
                if (key == null) return false;
                var value = key.GetValue(ValueName) as string;
                return !string.IsNullOrEmpty(value);
            }
            catch (Exception ex)
            {
                _log.Warn($"读取自启动注册表失败：{ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// 启用/禁用开机自启动
        /// </summary>
        /// <returns>操作结果</returns>
        public bool SetEnabled(bool enabled)
        {
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
                if (key == null)
                {
                    _log.Error("无法打开 Run 注册表项");
                    return false;
                }

                if (enabled)
                {
                    var exePath = GetExecutablePath();
                    if (string.IsNullOrEmpty(exePath))
                    {
                        _log.Error("无法获取当前可执行文件路径，跳过自启动设置");
                        return false;
                    }
                    key.SetValue(ValueName, $"\"{exePath}\"");
                    _log.Success($"已开启开机自启动：HKCU\\...\\Run\\{ValueName} = \"{exePath}\"");
                }
                else
                {
                    if (key.GetValue(ValueName) != null)
                    {
                        key.DeleteValue(ValueName, throwOnMissingValue: false);
                    }
                    _log.Success("已关闭开机自启动");
                }
                return true;
            }
            catch (Exception ex)
            {
                _log.Error($"设置开机自启动失败：{ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// 根据期望状态同步注册表（如有差异则修正）
        /// </summary>
        public void SyncToDesired(bool desired)
        {
            var current = IsRegistered();
            if (current != desired)
            {
                SetEnabled(desired);
            }
        }

        /// <summary>
        /// 获取当前 exe 的完整路径（处理 .NET 通过 dll 启动的情况）
        /// </summary>
        private static string? GetExecutablePath()
        {
            // 优先使用 Environment.ProcessPath（.NET 6+）
            var path = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(path)) return path;

            // 兜底：通过 MainModule 获取
            try
            {
                using var p = System.Diagnostics.Process.GetCurrentProcess();
                return p.MainModule?.FileName;
            }
            catch { return null; }
        }
    }
}