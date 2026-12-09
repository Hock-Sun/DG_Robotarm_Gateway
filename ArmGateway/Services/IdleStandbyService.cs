using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ArmGateway.Models;

namespace ArmGateway.Services
{
    /// <summary>
    /// 全局空闲超时自动返回待机服务：
    /// - 执行非待机、非巡航动作后开始倒计时；
    /// - 在规定时间内未收到新动作指令，自动触发待机动作（复位机械臂 + 挂屏 + 条屏）；
    /// - 进入巡航模式时自动关闭/暂停待机倒计时；
    /// - 收到任何外部/手动非巡航开启指令打断巡航后，退出巡航并重新开始待机倒计时（若该指令本身就是待机则直接进入已待机状态）。
    /// </summary>
    public class IdleStandbyService : IDisposable
    {
        private readonly AppConfig _config;
        private readonly ActionExecutor _executor;
        private readonly LogService _log;
        private readonly object _sync = new();
        private System.Timers.Timer? _timer;
        private bool _disposed;

        public bool IsCruiseMode { get; private set; }
        public bool IsInStandby { get; private set; } = true;
        public int RemainingSeconds { get; private set; }

        public event Action? StateChanged;

        public string StatusText
        {
            get
            {
                lock (_sync)
                {
                    if (IsCruiseMode) return "巡航中 (已暂停待机)";
                    if (!_config.Settings.AutoStandbyEnabled) return "自动待机已关闭";
                    if (IsInStandby) return "已待机";
                    return RemainingSeconds > 0 ? $"待机倒计时: {RemainingSeconds}s" : "待机准备中";
                }
            }
        }

        public IdleStandbyService(AppConfig config, ActionExecutor executor, LogService log)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _executor = executor ?? throw new ArgumentNullException(nameof(executor));
            _log = log ?? throw new ArgumentNullException(nameof(log));
        }

        public void Start()
        {
            lock (_sync)
            {
                if (_disposed || _timer != null) return;
                _timer = new System.Timers.Timer(1000) { AutoReset = true };
                _timer.Elapsed += (_, _) => _ = TickAsync();
                _timer.Start();
            }
        }

        public void Stop()
        {
            lock (_sync)
            {
                _timer?.Stop();
                _timer?.Dispose();
                _timer = null;
            }
        }

        /// <summary>
        /// 当任意动作被执行（外部 UDP 触发或界面手动触发）时调用，更新巡航/待机状态并重置倒计时。
        /// </summary>
        public void OnActionExecuted(ActionConfig? action)
        {
            if (action == null) return;

            bool raiseChanged = false;
            lock (_sync)
            {
                if (IsCruiseOnAction(action))
                {
                    if (!IsCruiseMode || RemainingSeconds != 0)
                    {
                        IsCruiseMode = true;
                        IsInStandby = false;
                        RemainingSeconds = 0;
                        raiseChanged = true;
                    }
                    _log.Info("[空闲待机] 已进入巡航模式，暂停自动返回待机倒计时");
                }
                else if (IsCruiseOffAction(action))
                {
                    bool wasCruise = IsCruiseMode;
                    IsCruiseMode = false;
                    IsInStandby = false;
                    RemainingSeconds = GetEffectiveTimeout();
                    raiseChanged = true;
                    if (wasCruise)
                    {
                        _log.Info($"[空闲待机] 已退出巡航模式，恢复自动待机倒计时 ({RemainingSeconds}s)");
                    }
                }
                else
                {
                    bool wasCruise = IsCruiseMode;
                    if (wasCruise)
                    {
                        IsCruiseMode = false;
                        _log.Info($"[空闲待机] 收到指令 [{action.Name}]，打断巡航模式");
                    }

                    if (IsStandbyAction(action))
                    {
                        IsInStandby = true;
                        RemainingSeconds = 0;
                        raiseChanged = true;
                    }
                    else
                    {
                        IsInStandby = false;
                        RemainingSeconds = GetEffectiveTimeout();
                        raiseChanged = true;
                        if (wasCruise && _config.Settings.AutoStandbyEnabled)
                        {
                            _log.Info($"[空闲待机] 已重新启动返回待机倒计时 ({RemainingSeconds}s)");
                        }
                    }
                }
            }

            if (raiseChanged)
            {
                StateChanged?.Invoke();
            }
        }

        /// <summary>
        /// 配置变更时调用（如开关变化或超时秒数修改）
        /// </summary>
        public void RefreshSettings()
        {
            lock (_sync)
            {
                if (!_config.Settings.AutoStandbyEnabled)
                {
                    RemainingSeconds = 0;
                }
                else if (!IsCruiseMode && !IsInStandby)
                {
                    RemainingSeconds = GetEffectiveTimeout();
                }
            }
            StateChanged?.Invoke();
        }

        /// <summary>
        /// 每秒推进一次倒计时；超时则异步触发待机动作。
        /// </summary>
        public async Task TickAsync(CancellationToken ct = default)
        {
            ActionConfig? standbyToRun = null;
            int timeoutSeconds = 0;

            lock (_sync)
            {
                if (!_config.Settings.AutoStandbyEnabled || IsCruiseMode || IsInStandby)
                {
                    return;
                }

                if (RemainingSeconds > 1)
                {
                    RemainingSeconds--;
                }
                else
                {
                    RemainingSeconds = 0;
                    IsInStandby = true;
                    timeoutSeconds = GetEffectiveTimeout();
                    standbyToRun = ResolveStandbyAction();
                }
            }

            StateChanged?.Invoke();

            if (standbyToRun != null)
            {
                _log.Info($"[空闲待机] 连续 {timeoutSeconds}s 无新指令，自动触发 [{standbyToRun.Name}] 复位机械臂与大屏");
                try
                {
                    await _executor.ExecuteAsync(standbyToRun, ct).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _log.Error($"[空闲待机] 自动执行待机动作失败：{ex.Message}");
                }
            }
        }

        private int GetEffectiveTimeout()
        {
            return Math.Max(1, _config.Settings.AutoStandbyTimeoutSeconds);
        }

        private ActionConfig? ResolveStandbyAction()
        {
            var id = _config.Settings.StandbyActionId;
            if (!string.IsNullOrWhiteSpace(id))
            {
                var found = _config.Actions.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase));
                if (found != null) return found;
            }
            return _config.Actions.FirstOrDefault(IsStandbyAction);
        }

        public bool IsStandbyAction(ActionConfig action)
        {
            var configuredId = _config.Settings.StandbyActionId;
            if (!string.IsNullOrWhiteSpace(configuredId) &&
                string.Equals(action.Id, configuredId, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (string.Equals(action.Id, "act_standby", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            return action.LinkedCommands.Any(l =>
                string.Equals(l.Payload?.Trim(), "CMD_STANDBY", StringComparison.OrdinalIgnoreCase));
        }

        public static bool IsCruiseOnAction(ActionConfig action)
        {
            if (action.Id.Contains("cruise_on", StringComparison.OrdinalIgnoreCase) ||
                action.Id.Contains("cruise-on", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            return action.LinkedCommands.Any(l =>
                string.Equals(l.Payload?.Trim(), "CMD_CRUISE_ON", StringComparison.OrdinalIgnoreCase));
        }

        public static bool IsCruiseOffAction(ActionConfig action)
        {
            if (action.Id.Contains("cruise_off", StringComparison.OrdinalIgnoreCase) ||
                action.Id.Contains("cruise-off", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            return action.LinkedCommands.Any(l =>
                string.Equals(l.Payload?.Trim(), "CMD_CRUISE_OFF", StringComparison.OrdinalIgnoreCase));
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Stop();
        }
    }
}
