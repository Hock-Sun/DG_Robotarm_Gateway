using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ArmGateway.Models;
using ArmGateway.Models.ArmLibrary;
using ArmGateway.Services.Protocols;

namespace ArmGateway.Services
{
    /// <summary>
    /// 管理所有机械臂连接 + 心跳服务 + 自动启动
    /// </summary>
    public class ArmConnectionManager : IDisposable
    {
        private readonly LogService _log;
        private readonly Dictionary<string, ArmConnection> _connections = new();
        private readonly Dictionary<string, HeartbeatService> _heartbeats = new();
        private readonly Dictionary<string, CancellationTokenSource> _warmUpCts = new();
        private readonly Func<ArmLibrary>? _libraryAccessor;

        public IReadOnlyList<ArmConnection> Connections => _connections.Values.ToList();

        public event Action? ConnectionsChanged;

        public ArmConnectionManager(LogService log, Func<ArmLibrary>? libraryAccessor = null)
        {
            _log = log;
            _libraryAccessor = libraryAccessor;
        }

        /// <summary>用当前配置刷新所有连接（增删改）</summary>
        public void SyncFromConfig(IEnumerable<ArmConfig> arms)
        {
            var incoming = arms.ToList();
            var incomingIds = new HashSet<string>(incoming.Select(a => a.Id));

            // 移除已不存在的连接
            var toRemove = _connections.Keys.Where(id => !incomingIds.Contains(id)).ToList();
            foreach (var id in toRemove)
            {
                if (_connections.TryGetValue(id, out var conn))
                {
                    DetachConnection(conn);
                    conn.StopAsync().GetAwaiter().GetResult();
                    _connections.Remove(id);
                    _heartbeats.Remove(id);
                    _log.Info($"[连接管理] 已移除机械臂 {conn.Name}");
                }
            }

            // 新增/更新
            foreach (var arm in incoming)
            {
                if (_connections.TryGetValue(arm.Id, out var existing))
                {
                    // IP/端口变更 → 重启连接
                    if (existing.Config.Ip != arm.Ip || existing.Config.Port != arm.Port)
                    {
                        _log.Info($"[连接管理] {arm.Name} 地址变更，重启连接");
                        DetachConnection(existing);
                        existing.StopAsync().GetAwaiter().GetResult();
                        _connections.Remove(arm.Id);
                        _heartbeats.Remove(arm.Id);
                        var conn = CreateConnection(arm);
                        _connections[arm.Id] = conn;
                        if (arm.AutoConnect) conn.Start();
                    }
                    else
                    {
                        // 配置有变（心跳开关、autoStart 等） → 重新应用心跳
                        if (_heartbeats.TryGetValue(arm.Id, out var hb))
                            hb.Apply();
                    }
                }
                else
                {
                    var conn = CreateConnection(arm);
                    _connections[arm.Id] = conn;
                    _log.Info($"[连接管理] 新增机械臂 {arm.Name} ({arm.Ip}:{arm.Port})");
                    if (arm.AutoConnect) conn.Start();
                }
            }

            ConnectionsChanged?.Invoke();
        }

        private ArmConnection CreateConnection(ArmConfig arm)
        {
            var conn = new ArmConnection(arm, _log);
            conn.StateChanged += OnConnectionStateChanged;
            var hb = new HeartbeatService(conn, _log);
            _heartbeats[arm.Id] = hb;
            return conn;
        }

        private void DetachConnection(ArmConnection conn)
        {
            conn.StateChanged -= OnConnectionStateChanged;
        }

        private void OnConnectionStateChanged(ArmConnection conn, ArmConnection.ConnectionState state, string msg)
        {
            // 心跳：连接就绪时启动，断开/停止时关闭
            if (_heartbeats.TryGetValue(conn.Id, out var hb))
            {
                if (state == ArmConnection.ConnectionState.Connected)
                {
                    // 应用配置（如果禁用就不会启）
                    hb.Apply();
                    // 自动启动指令
                    if (conn.Config.AutoStartOnConnect)
                    {
                        _ = Task.Run(() => SendStartCommandAsync(conn));
                    }
                }
                else
                {
                    hb.Stop();
                    CancelWarmUp(conn.Id);
                    conn.Config.IsWarmingUp = false;
                    conn.Config.WarmUpRemainingSeconds = 0;
                }
            }
        }

        /// <summary>
        /// 连接建立后自动发送"启动"指令
        /// </summary>
        private async Task SendStartCommandAsync(ArmConnection conn)
        {
            // 找品牌中的 "start" 模板
            ArmCommandTemplate? tpl = null;
            if (_libraryAccessor != null)
            {
                var lib = _libraryAccessor();
                var brand = lib.Brands.FirstOrDefault(b => b.Id == conn.Config.BrandId);
                tpl = brand?.Commands.FirstOrDefault(c => c.Id == "start");
            }
            if (tpl == null)
            {
                _log.Warn($"[{conn.Name}] 自动启动：品牌 [{conn.Config.BrandId}] 中未找到 [start] 模板，跳过");
                return;
            }
            try
            {
                var (rendered, errs) = TemplateRenderer.Render(tpl.PayloadTemplate, tpl.Parameters, null);
                foreach (var e in errs) _log.Warn($"[{conn.Name}] 自动启动渲染：{e}");
                var encoder = ProtocolEncoderFactory.Create(tpl.Protocol);
                var bytes = encoder.Encode(rendered);
                _log.Info($"[{conn.Name}] 自动启动 → {rendered}");
                var (ok, _) = await conn.SendAndWaitAsync(bytes, tpl.WaitReplyMs, tpl.ExpectReplyPattern).ConfigureAwait(false);
                if (ok && conn.Config.WarmUpWaitSeconds > 0)
                {
                    StartWarmUp(conn);
                }
            }
            catch (Exception ex)
            {
                _log.Error($"[{conn.Name}] 自动启动异常：{ex.Message}");
            }
        }

        private void StartWarmUp(ArmConnection conn)
        {
            CancelWarmUp(conn.Id);
            var cts = new CancellationTokenSource();
            _warmUpCts[conn.Id] = cts;
            _ = Task.Run(async () =>
            {
                var ct = cts.Token;
                conn.Config.IsWarmingUp = true;
                conn.Config.WarmUpRemainingSeconds = conn.Config.WarmUpWaitSeconds;
                _log.Info($"[{conn.Name}] 机械臂已发启动指令，开始预热等待（共 {conn.Config.WarmUpWaitSeconds} 秒）...");

                try
                {
                    while (conn.Config.WarmUpRemainingSeconds > 0 && !ct.IsCancellationRequested)
                    {
                        await Task.Delay(1000, ct).ConfigureAwait(false);
                        conn.Config.WarmUpRemainingSeconds--;
                    }
                    if (!ct.IsCancellationRequested)
                    {
                        conn.Config.IsWarmingUp = false;
                        _log.Success($"[{conn.Name}] 机械臂预热完成，已就绪可执行动作！");
                    }
                }
                catch (OperationCanceledException) { }
                finally
                {
                    conn.Config.IsWarmingUp = false;
                }
            });
        }

        private void CancelWarmUp(string armId)
        {
            if (_warmUpCts.TryGetValue(armId, out var cts))
            {
                try { cts.Cancel(); } catch { }
                try { cts.Dispose(); } catch { }
                _warmUpCts.Remove(armId);
            }
        }

        public ArmConnection? GetById(string id)
        {
            return _connections.TryGetValue(id, out var c) ? c : null;
        }

        public void StartAll()
        {
            foreach (var c in _connections.Values)
            {
                if (c.Config.AutoConnect)
                {
                    c.Start();
                }
            }
        }

        public void StopAll()
        {
            foreach (var hb in _heartbeats.Values) hb.Stop();
            foreach (var c in _connections.Values)
            {
                c.StopAsync().GetAwaiter().GetResult();
            }
        }

        public void Dispose()
        {
            foreach (var cts in _warmUpCts.Values)
            {
                try { cts.Cancel(); cts.Dispose(); } catch { }
            }
            _warmUpCts.Clear();
            foreach (var hb in _heartbeats.Values) hb.Dispose();
            _heartbeats.Clear();
            foreach (var c in _connections.Values)
            {
                DetachConnection(c);
                c.Dispose();
            }
            _connections.Clear();
        }
    }
}