using System;
using System.Drawing;
using System.Windows.Forms;
using ArmGateway.Models;

namespace ArmGateway.Services
{
    /// <summary>
    /// 系统托盘图标（NotifyIcon）封装：
    ///   - 双击：显示主窗口
    ///   - 右键菜单：显示 / 退出
    ///   - 显示气泡通知
    /// </summary>
    public class TrayService : IDisposable
    {
        private readonly NotifyIcon _notifyIcon;
        private readonly LogService _log;

        public event Action? ShowWindowRequested;
        public event Action? ExitRequested;

        public TrayService(string appName, LogService log)
        {
            _log = log;

            Icon? appIcon = null;
            try
            {
                var iconPath = System.IO.Path.Combine(AppContext.BaseDirectory, "app.ico");
                if (System.IO.File.Exists(iconPath))
                {
                    appIcon = new Icon(iconPath);
                }
                else
                {
                    var exePath = Environment.ProcessPath;
                    if (!string.IsNullOrEmpty(exePath) && System.IO.File.Exists(exePath))
                    {
                        appIcon = Icon.ExtractAssociatedIcon(exePath);
                    }
                }
            }
            catch (Exception ex)
            {
                _log.Warn($"加载托盘图标失败，回退系统默认: {ex.Message}");
            }

            _notifyIcon = new NotifyIcon
            {
                Icon = appIcon ?? SystemIcons.Application,
                Text = appName,
                Visible = false
            };

            var menu = new ContextMenuStrip();
            var showItem = new ToolStripMenuItem("📖 显示主界面");
            showItem.Click += (_, _) => ShowWindowRequested?.Invoke();
            var exitItem = new ToolStripMenuItem("❌ 退出");
            exitItem.Click += (_, _) => ExitRequested?.Invoke();
            menu.Items.Add(showItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);
            _notifyIcon.ContextMenuStrip = menu;

            _notifyIcon.DoubleClick += (_, _) => ShowWindowRequested?.Invoke();

            _log.Info("托盘服务已初始化");
        }

        /// <summary>显示托盘图标</summary>
        public void Show()
        {
            _notifyIcon.Visible = true;
        }

        /// <summary>隐藏托盘图标</summary>
        public void Hide()
        {
            _notifyIcon.Visible = false;
        }

        /// <summary>显示气泡通知（如"已最小化到托盘"）</summary>
        public void ShowBalloon(string title, string text, ToolTipIcon icon = ToolTipIcon.Info)
        {
            _notifyIcon.BalloonTipTitle = title;
            _notifyIcon.BalloonTipText = text;
            _notifyIcon.BalloonTipIcon = icon;
            _notifyIcon.ShowBalloonTip(3000);
        }

        /// <summary>更新托盘提示文字</summary>
        public void SetToolTip(string text)
        {
            _notifyIcon.Text = text.Length > 63 ? text.Substring(0, 63) : text;
        }

        public void Dispose()
        {
            try { _notifyIcon.Visible = false; } catch { /* ignore */ }
            _notifyIcon.Dispose();
        }
    }
}