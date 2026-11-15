using System;
using System.IO;
using ArmGateway.Models;
using Newtonsoft.Json;

namespace ArmGateway.Services
{
    /// <summary>
    /// 配置加载/保存到 EXE 根目录下的 data/ 文件夹（首次启动自动创建）
    /// 默认路径：&lt;EXE_DIR&gt;/data/config.json
    /// </summary>
    public class ConfigStore
    {
        private readonly LogService _log;
        private readonly string _configPath;

        public string ConfigPath => _configPath;

        public ConfigStore(LogService log, string? overridePath = null)
        {
            _log = log;
            _configPath = overridePath ?? GetDefaultConfigPath();
        }

        public static string GetDataDir()
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "data");
            Directory.CreateDirectory(dir);
            return dir;
        }

        public static string GetDefaultConfigPath()
        {
            return Path.Combine(GetDataDir(), "config.json");
        }

        /// <summary>
        /// 如果新位置没有配置但老 AppData 有，自动迁移到新位置（一次性）。
        /// </summary>
        public void MigrateFromAppDataIfNeeded()
        {
            try
            {
                if (File.Exists(_configPath)) return;
                var oldPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "ArmGateway", "config.json");
                if (!File.Exists(oldPath)) return;
                File.Copy(oldPath, _configPath, overwrite: false);
                _log.Info($"已从老位置迁移配置：{oldPath} → {_configPath}");
            }
            catch (Exception ex)
            {
                _log.Warn($"迁移配置失败：{ex.Message}");
            }
        }

        /// <summary>
        /// 加载配置；失败时返回带默认值的对象并记日志
        /// </summary>
        public AppConfig Load()
        {
            try
            {
                if (!File.Exists(_configPath))
                {
                    _log.Info($"配置文件不存在，使用默认配置：{_configPath}");
                    return new AppConfig();
                }

                var json = File.ReadAllText(_configPath);
                var cfg = JsonConvert.DeserializeObject<AppConfig>(json);
                if (cfg == null)
                {
                    _log.Warn("配置文件解析为空，使用默认配置");
                    return new AppConfig();
                }

                // 兼容默认值
                cfg.Arms ??= new();
                cfg.Actions ??= new();
                cfg.ExternalTrigger ??= new();
                cfg.ExternalTrigger.Mappings ??= new();
                foreach (var act in cfg.Actions)
                {
                    act.ArmSteps ??= new();
                    act.LinkedCommands ??= new();
                    MigrateActionsToSteps(act, _log);
                }

                _log.Success($"已加载配置：{_configPath}（机械臂 {cfg.Arms.Count} 个，动作 {cfg.Actions.Count} 个）");
                return cfg;
            }
            catch (Exception ex)
            {
                _log.Error($"加载配置失败，使用默认配置：{ex.Message}");
                return new AppConfig();
            }
        }

        /// <summary>
        /// 动作模型迁移：
        ///   - 老 ArmCommand → ArmSteps[0]
        ///   - 老 VideoCommand / SyncedCommands → LinkedCommands (多外设联动)
        /// </summary>
        public static void MigrateActionsToSteps(ActionConfig act, LogService? log = null)
        {
            if (act == null) return;
            act.LinkedCommands ??= new();
            act.ArmSteps ??= new();

            // 1. 老 ArmCommand → ArmSteps[0]
            if (act.ArmSteps.Count == 0 && act.ArmCommand != null)
            {
                var old = act.ArmCommand;
                var step = new ArmCommandStep
                {
                    Name = old.Name,
                    TemplateId = old.TemplateId,
                    ParameterValues = old.ParameterValues ?? new(),
                    DelayBeforeMs = 0,
                    WaitReplyMs = old.WaitReplyMs,
                    ExpectReplyPattern = old.ExpectReplyPattern,
                    Description = old.Description,
                };
                act.ArmSteps.Add(step);
                log?.Info($"[迁移] 动作 [{act.Name}]：老 ArmCommand → ArmSteps[0]");
            }

            // 2. 老 VideoCommand → LinkedCommands
            if (act.LinkedCommands.Count == 0 && act.VideoCommand != null)
            {
                var vc = act.VideoCommand;
                act.LinkedCommands.Add(new DeviceLinkCommand
                {
                    Name = vc.Name,
                    DeviceCategory = "播放端",
                    Transport = vc.Transport,
                    TargetIp = vc.TargetIp,
                    TargetPort = vc.TargetPort,
                    DataFormat = vc.DataFormat,
                    Payload = vc.Payload,
                    Timing = LinkTriggerTiming.WithArmStart,
                    DelayMs = vc.DelayBeforeMs,
                    DelayAfterMs = vc.DelayAfterMs,
                    CloseAfterSend = vc.CloseAfterSend,
                    TcpConnectTimeoutMs = vc.TcpConnectTimeoutMs,
                    Description = vc.Description
                });
                log?.Info($"[迁移] 动作 [{act.Name}]：老 VideoCommand → LinkedCommands[0]");
            }
            // 3. 老 SyncedCommands → LinkedCommands
            else if (act.LinkedCommands.Count == 0 && act.SyncedCommands != null && act.SyncedCommands.Count > 0)
            {
                var first = act.SyncedCommands[0];
                act.VideoCommand = new VideoPlayerCommand
                {
                    Name = first.Name,
                    Transport = first.Transport,
                    TargetIp = first.TargetIp,
                    TargetPort = first.TargetPort,
                    DataFormat = first.DataFormat == SyncedDataFormat.Hex ? SyncedDataFormat.Utf8String : first.DataFormat,
                    Payload = first.Payload,
                    DelayBeforeMs = first.DelayBeforeMs,
                    DelayAfterMs = first.DelayAfterMs,
                    CloseAfterSend = first.CloseAfterSend,
                    TcpConnectTimeoutMs = first.TcpConnectTimeoutMs,
                    Description = first.Description,
                };

                foreach (var src in act.SyncedCommands)
                {
                    act.LinkedCommands.Add(new DeviceLinkCommand
                    {
                        Name = src.Name,
                        DeviceCategory = "外设",
                        Transport = src.Transport,
                        TargetIp = src.TargetIp,
                        TargetPort = src.TargetPort,
                        DataFormat = src.DataFormat == SyncedDataFormat.Hex ? SyncedDataFormat.Utf8String : src.DataFormat,
                        Payload = src.Payload,
                        Timing = LinkTriggerTiming.WithArmStart,
                        DelayMs = src.DelayBeforeMs,
                        DelayAfterMs = src.DelayAfterMs,
                        CloseAfterSend = src.CloseAfterSend,
                        TcpConnectTimeoutMs = src.TcpConnectTimeoutMs,
                        Description = src.Description
                    });
                }
                log?.Info($"[迁移] 动作 [{act.Name}]：老 SyncedCommands ({act.SyncedCommands.Count}条) → LinkedCommands");
            }
        }

        /// <summary>
        /// 保存配置到 JSON 文件
        /// </summary>
        public bool Save(AppConfig config)
        {
            try
            {
                var json = JsonConvert.SerializeObject(config, Formatting.Indented);
                // 先写临时文件再原子替换，避免半写状态
                var tmp = _configPath + ".tmp";
                File.WriteAllText(tmp, json);
                if (File.Exists(_configPath))
                {
                    File.Replace(tmp, _configPath, null);
                }
                else
                {
                    File.Move(tmp, _configPath);
                }
                _log.Success($"配置已保存：{_configPath}");
                return true;
            }
            catch (Exception ex)
            {
                _log.Error($"保存配置失败：{ex.Message}");
                return false;
            }
        }
    }
}