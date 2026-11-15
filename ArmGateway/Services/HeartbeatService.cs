using System;
using System.Threading;
using System.Threading.Tasks;
using ArmGateway.Models;

namespace ArmGateway.Services
{
    /// <summary>
    /// 心跳包服务：每条机械臂一个实例，用独立 Timer 周期发送心跳帧。
    /// 关键设计：心跳发送走 ArmConnection 的"只发不等"路径，与控制指令并发，
    /// 互不阻塞。即便机械臂不回包也不影响后续心跳触发。
    /// </summary>
    public class HeartbeatService : IDisposable
    {
        private readonly ArmConnection _arm;
        private readonly LogService _log;
        private readonly ArmConfig _config;
        private System.Threading.Timer? _timer;
        private CancellationTokenSource? _cts;
        private int _running; // 0/1 互斥

        public bool IsRunning => _running == 1;

        public HeartbeatService(ArmConnection arm, LogService log)
        {
            _arm = arm;
            _log = log;
            _config = arm.Config;
        }

        /// <summary>按当前配置启停心跳</summary>
        public void Apply()
        {
            Stop();
            if (_config.Heartbeat.Enabled && _config.Heartbeat.IntervalSeconds > 0
                && !string.IsNullOrWhiteSpace(_config.Heartbeat.Payload))
            {
                Start();
            }
        }

        public void Start()
        {
            if (Interlocked.CompareExchange(ref _running, 1, 0) != 0) return;
            _cts = new CancellationTokenSource();
            var period = TimeSpan.FromSeconds(Math.Max(1, _config.Heartbeat.IntervalSeconds));
            // 立即触发一次，然后按周期
            _timer = new System.Threading.Timer(_ => _ = TickAsync(_cts.Token), null, TimeSpan.Zero, period);
            _log.Info($"[{_arm.Name}] 心跳已启动：每 {_config.Heartbeat.IntervalSeconds} 秒 → {_config.Heartbeat.Payload}");
        }

        public void Stop()
        {
            if (Interlocked.CompareExchange(ref _running, 0, 1) != 1) return;
            try { _cts?.Cancel(); } catch { }
            try { _timer?.Dispose(); } catch { }
            _timer = null;
            _cts = null;
            _log.Info($"[{_arm.Name}] 心跳已停止");
        }

        private async Task TickAsync(CancellationToken ct)
        {
            if (ct.IsCancellationRequested) return;
            // 如果当前未连接，跳过本轮（避免在断线状态下堆积错误）
            if (!_arm.IsConnected)
            {
                return;
            }
            try
            {
                var payload = EncodePayload();
                if (payload == null || payload.Length == 0) return;
                // 关键：不走 SendAndWaitAsync（那会等回复）；用底层 SendAsync 立即发
                await _arm.SendOnlyAsync(payload).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _log.Warn($"[{_arm.Name}] 心跳发送异常：{ex.Message}");
            }
        }

        private byte[]? EncodePayload()
        {
            try
            {
                var hexBytes = ModbusCodec.ParseHex(_config.Heartbeat.Payload);
                return _config.Heartbeat.Format switch
                {
                    ArmCommandFormat.Json => System.Text.Encoding.UTF8.GetBytes(_config.Heartbeat.Payload),
                    ArmCommandFormat.RawHex => hexBytes,
                    ArmCommandFormat.ModbusTcp => hexBytes.Length <= 2 ? hexBytes : ModbusCodec.WrapModbusTcp(hexBytes),
                    ArmCommandFormat.ModbusRtu => ModbusCodec.WrapModbusRtu(hexBytes),
                    _ => hexBytes.Length > 0 ? hexBytes : System.Text.Encoding.UTF8.GetBytes(_config.Heartbeat.Payload),
                };
            }
            catch (Exception ex)
            {
                _log.Error($"[{_arm.Name}] 心跳帧编码失败：{ex.Message}");
                return null;
            }
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
