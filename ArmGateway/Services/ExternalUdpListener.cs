using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ArmGateway.Models;

namespace ArmGateway.Services
{
    /// <summary>
    /// 外部三方 UDP 触发监听器
    /// 收到 UDP 数据包 → 按编码转字符串 → trim 匹配触发码 → 调用 ActionExecutor
    /// </summary>
    public class ExternalUdpListener : IDisposable
    {
        private readonly LogService _log;
        private readonly ExternalTriggerConfig _config;
        private readonly Func<string, Task>? _onTrigger;
        private readonly Func<string, bool>? _onSystemSignal;

        private UdpClient? _udp;
        private CancellationTokenSource? _cts;
        private Task? _receiveTask;

        public bool IsListening => _cts != null && !_cts.IsCancellationRequested;

        public event Action? StateChanged;

        public ExternalUdpListener(
            ExternalTriggerConfig config,
            LogService log,
            Func<string, Task>? onTrigger = null,
            Func<string, bool>? onSystemSignal = null)
        {
            _config = config;
            _log = log;
            _onTrigger = onTrigger;
            _onSystemSignal = onSystemSignal;
        }

        public void Start()
        {
            if (IsListening) return;

            try
            {
                _udp = new UdpClient(new IPEndPoint(IPAddress.Parse(_config.BindIp), _config.Port));
                _cts = new CancellationTokenSource();
                _receiveTask = Task.Run(() => ReceiveLoopAsync(_cts.Token));
                _log.Success($"[UDP监听] 已启动 {_config.BindIp}:{_config.Port}");
                StateChanged?.Invoke();
            }
            catch (Exception ex)
            {
                _log.Error($"[UDP监听] 启动失败：{ex.Message}");
                Stop();
            }
        }

        public void Stop()
        {
            try
            {
                _cts?.Cancel();
                _udp?.Close();
            }
            catch { /* ignore */ }
            finally
            {
                _cts?.Dispose();
                _cts = null;
                _receiveTask = null;
                _udp = null;
                _log.Info("[UDP监听] 已停止");
                StateChanged?.Invoke();
            }
        }

        private async Task ReceiveLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested && _udp != null)
            {
                try
                {
                    var result = await _udp.ReceiveAsync().WaitAsync(ct).ConfigureAwait(false);
                    var remote = result.RemoteEndPoint;
                    var bytes = result.Buffer;

                    var text = DecodeText(bytes, _config.Encoding);
                    if (text == null)
                    {
                        _log.Warn($"[UDP监听] 来自 {remote} 的 {bytes.Length} 字节无法按 {_config.Encoding} 解码");
                        continue;
                    }

                    var key = text.Trim();
                    _log.Request($"[UDP监听] 来自 {remote}：{key}");

                    if (string.IsNullOrEmpty(key))
                    {
                        _log.Warn("[UDP监听] 触发码为空，跳过");
                        continue;
                    }

                    // 内部系统信号（如 ArmPlayer 回发的 MOTION_DONE 解锁信号）
                    if (_onSystemSignal != null && _onSystemSignal(key))
                    {
                        continue;
                    }

                    // 查找映射
                    ExternalTriggerMapping? hit = null;
                    foreach (var m in _config.Mappings)
                    {
                        if (string.Equals(m.TriggerKey?.Trim(), key, StringComparison.OrdinalIgnoreCase))
                        {
                            hit = m;
                            break;
                        }
                    }

                    if (hit == null)
                    {
                        _log.Warn($"[UDP监听] 未找到触发码 \"{key}\" 对应的动作");
                        continue;
                    }

                    if (_onTrigger != null)
                    {
                        // 不阻塞接收循环，单独异步执行
                        _ = _onTrigger(hit.ActionId);
                    }
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    _log.Error($"[UDP监听] 接收异常：{ex.Message}");
                    await Task.Delay(500, ct).ConfigureAwait(false);
                }
            }
        }

        private static string? DecodeText(byte[] bytes, string encoding)
        {
            try
            {
                var enc = encoding.ToLowerInvariant() switch
                {
                    "ascii" => Encoding.ASCII,
                    "gb2312" => Encoding.GetEncoding("GB2312"),
                    _ => Encoding.UTF8
                };
                return enc.GetString(bytes);
            }
            catch
            {
                return null;
            }
        }

        public void Dispose() => Stop();
    }
}