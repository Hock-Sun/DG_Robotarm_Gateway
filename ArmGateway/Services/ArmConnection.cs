using System;
using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ArmGateway.Models;

namespace ArmGateway.Services
{
    /// <summary>
    /// 单条机械臂 TCP 长连接
    /// 功能：
    ///   - TcpClient 长连接，断线自动重连
    ///   - 后台读循环接收数据并按行/对象边界拆分
    ///   - SendAndWaitAsync 支持发送后等待回复并按模式匹配
    /// </summary>
    public class ArmConnection : IDisposable
    {
        private readonly ArmConfig _config;
        private readonly LogService _log;
        private readonly SemaphoreSlim _sendLock = new(1, 1);

        private TcpClient? _client;
        private NetworkStream? _stream;
        private CancellationTokenSource? _cts;
        private Task? _reconnectTask;
        private volatile bool _disposed;

        /// <summary>接收到的原始数据片段（按到达顺序）</summary>
        private readonly ConcurrentQueue<ReadFrame> _incomingFrames = new();

        /// <summary>连接状态变更事件</summary>
        public event Action<ArmConnection, ConnectionState, string>? StateChanged;

        public string Id => _config.Id;
        public string Name => _config.Name;
        public ArmConfig Config => _config;
        public bool IsConnected => _state == ConnectionState.Connected && _stream != null;

        public enum ConnectionState
        {
            Disconnected,
            Connecting,
            Connected,
            Reconnecting,
            Stopped
        }

        private ConnectionState _state = ConnectionState.Disconnected;
        public ConnectionState State => _state;

        private void SetState(ConnectionState s, string? msg = null)
        {
            _state = s;
            _config.IsConnected = s == ConnectionState.Connected;
            _config.Status = s switch
            {
                ConnectionState.Connected => "已连接",
                ConnectionState.Connecting => "连接中...",
                ConnectionState.Reconnecting => $"重连中... ({msg})",
                ConnectionState.Stopped => "已停止",
                _ => "未连接"
            };
            StateChanged?.Invoke(this, s, msg ?? string.Empty);
        }

        public ArmConnection(ArmConfig config, LogService log)
        {
            _config = config;
            _log = log;
        }

        /// <summary>启动连接（后台自动重连循环）</summary>
        public void Start()
        {
            if (_disposed) return;
            if (_cts != null) return;

            _cts = new CancellationTokenSource();
            _reconnectTask = Task.Run(() => ReconnectLoopAsync(_cts.Token));
        }

        /// <summary>主动停止连接</summary>
        public async Task StopAsync()
        {
            if (_cts == null) return;
            _cts.Cancel();

            try
            {
                CloseSocket();
                if (_reconnectTask != null)
                {
                    await _reconnectTask.ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                _log.Warn($"[{_config.Name}] 停止时异常：{ex.Message}");
            }
            finally
            {
                _cts.Dispose();
                _cts = null;
                _reconnectTask = null;
                SetState(ConnectionState.Stopped);
            }
        }

        private async Task ReconnectLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    SetState(ConnectionState.Connecting);
                    _log.Info($"[{_config.Name}] 正在连接 {_config.Ip}:{_config.Port} ...");

                    _client = new TcpClient();
                    _client.NoDelay = true;
                    await _client.ConnectAsync(_config.Ip, _config.Port, ct).ConfigureAwait(false);
                    _stream = _client.GetStream();

                    SetState(ConnectionState.Connected);
                    _log.Success($"[{_config.Name}] 已连接 {_config.Ip}:{_config.Port}");

                    // 进入读循环，读循环退出（流关闭/异常）后回到重连
                    await ReadLoopAsync(ct).ConfigureAwait(false);

                    if (ct.IsCancellationRequested) return;
                    _log.Warn($"[{_config.Name}] 连接已断开，准备重连...");
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    if (ct.IsCancellationRequested) return;
                    _log.Error($"[{_config.Name}] 连接失败：{ex.Message}");
                }
                finally
                {
                    CloseSocket();
                    if (!ct.IsCancellationRequested)
                        SetState(ConnectionState.Disconnected);
                }

                if (ct.IsCancellationRequested) return;

                // 按配置间隔重连
                SetState(ConnectionState.Reconnecting, $"等待 {_config.ReconnectIntervalMs}ms");
                try
                {
                    await Task.Delay(_config.ReconnectIntervalMs, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { return; }
            }
        }

        private void CloseSocket()
        {
            try { _stream?.Dispose(); } catch { /* ignore */ }
            try { _client?.Close(); } catch { /* ignore */ }
            _stream = null;
            _client = null;
        }

        private async Task ReadLoopAsync(CancellationToken ct)
        {
            var buffer = new byte[4096];
            // 拆帧缓冲（按 \n / 长度前缀识别）
            var pending = new System.Collections.Generic.List<byte>(8192);

            while (!ct.IsCancellationRequested && _stream != null)
            {
                int n;
                try
                {
                    n = await _stream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { return; }
                catch (Exception ex)
                {
                    if (!ct.IsCancellationRequested)
                        _log.Warn($"[{_config.Name}] 读循环异常退出：{ex.Message}");
                    return;
                }

                if (n == 0)
                {
                    // 服务端主动关闭
                    _log.Warn($"[{_config.Name}] 服务端关闭了连接");
                    return;
                }

                // 优先按 \n 拆帧（适合 JSON 文本协议）
                for (int i = 0; i < n; i++) pending.Add(buffer[i]);
                ExtractFramesByDelimiter(pending);

                // 同时按 Modbus TCP MBAP 头长度拆帧（适合二进制协议）
                ExtractFramesByMbap(pending);
            }
        }

        private void ExtractFramesByDelimiter(System.Collections.Generic.List<byte> pending)
        {
            // 按 \n (0x0A) 切分
            while (true)
            {
                int idx = -1;
                for (int i = 0; i < pending.Count; i++)
                {
                    if (pending[i] == 0x0A) { idx = i; break; }
                }
                if (idx < 0) return;

                if (idx == 0)
                {
                    pending.RemoveAt(0);
                    continue;
                }

                var frameBytes = pending.GetRange(0, idx);
                pending.RemoveRange(0, idx + 1);

                // 去掉末尾 \r
                if (frameBytes.Count > 0 && frameBytes[^1] == 0x0D)
                    frameBytes.RemoveAt(frameBytes.Count - 1);

                _incomingFrames.Enqueue(new ReadFrame(frameBytes.ToArray(), IsText: true));
            }
        }

        private void ExtractFramesByMbap(System.Collections.Generic.List<byte> pending)
        {
            // MBAP: TransactionId(2) ProtocolId(2) Length(2) UnitId(1) + PDU(Length-1)
            // 为避免残留字节误判，需要校验：
            //   - ProtocolId == 0
            //   - Length > 0 且 <= 253 (Modbus 规定 PDU 最大 253 字节)
            //   - UnitId 在 1..247 之间
            //   - FunctionCode 是合法的 Modbus 功能码 (1..127 中部分有效)
            while (pending.Count >= 8)
            {
                // ProtocolId 必须为 0
                if (pending[2] != 0 || pending[3] != 0) { pending.RemoveAt(0); continue; }

                int pduTotalLen = (pending[4] << 8) | pending[5];
                // 长度合法性
                if (pduTotalLen < 2 || pduTotalLen > 253) { pending.RemoveAt(0); continue; }
                int totalLen = 6 + pduTotalLen;
                if (pending.Count < totalLen) return; // 等更多数据

                byte unitId = pending[6];
                byte funcCode = pending[7];
                // UnitId 应在 1..247；FunctionCode 应在 1..127（高 128 位为异常响应单独判断）
                if (unitId < 1 || unitId > 247) { pending.RemoveAt(0); continue; }
                if (funcCode < 1 || funcCode > 127) { pending.RemoveAt(0); continue; }

                var frameBytes = pending.GetRange(0, totalLen);
                pending.RemoveRange(0, totalLen);

                _incomingFrames.Enqueue(new ReadFrame(frameBytes.ToArray(), IsText: false));
            }
        }

        /// <summary>
        /// 发送命令并等待回复
        /// </summary>
        /// <param name="payload">已编码的字节</param>
        /// <param name="waitMs">等待回复毫秒数</param>
        /// <param name="expectPattern">期望回复匹配模式（子串，不区分大小写）；null/空表示任意回复即成功</param>
        /// <returns>(是否成功, 接收到的原始字节)</returns>
        public async Task<(bool ok, byte[]? reply)> SendAndWaitAsync(
            byte[] payload,
            int waitMs,
            string? expectPattern,
            CancellationToken externalCt = default)
        {
            if (_state != ConnectionState.Connected || _stream == null)
            {
                _log.Error($"[{_config.Name}] 未连接，发送失败");
                return (false, null);
            }

            await _sendLock.WaitAsync().ConfigureAwait(false);
            try
            {
                _log.Request($"[{_config.Name}] 发送 {payload.Length} 字节：{BitConverter.ToString(payload).Replace("-", " ").ToLowerInvariant()}");
                await _stream.WriteAsync(payload, externalCt).ConfigureAwait(false);
                await _stream.FlushAsync(externalCt).ConfigureAwait(false);

                if (waitMs <= 0)
                    return (true, null);

                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < waitMs)
                {
                    var ctTimeout = CancellationTokenSource.CreateLinkedTokenSource(externalCt);
                    ctTimeout.CancelAfter(Math.Max(1, waitMs - (int)sw.ElapsedMilliseconds));

                    try
                    {
                        var poll = await Task.Run(async () =>
                        {
                            while (sw.ElapsedMilliseconds < waitMs)
                            {
                                if (_incomingFrames.TryDequeue(out var frame))
                                    return frame;
                                await Task.Delay(20).ConfigureAwait(false);
                            }
                            return null;
                        }, ctTimeout.Token).ConfigureAwait(false);

                        if (poll == null) break;

                        string preview = MakePreview(poll);
                        _log.Response($"[{_config.Name}] 收到 {poll.Data.Length} 字节：{preview}");

                        if (string.IsNullOrEmpty(expectPattern))
                        {
                            return (true, poll.Data);
                        }
                        else if (preview.IndexOf(expectPattern, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            return (true, poll.Data);
                        }
                        else
                        {
                            _log.Warn($"[{_config.Name}] 回复不匹配期望模式 \"{expectPattern}\"，继续等待...");
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }

                _log.Warn($"[{_config.Name}] 等待回复超时（{waitMs}ms）");
                return (false, null);
            }
            catch (Exception ex)
            {
                _log.Error($"[{_config.Name}] 发送异常：{ex.Message}");
                return (false, null);
            }
            finally
            {
                _sendLock.Release();
            }
        }

        private static string MakePreview(ReadFrame frame)
        {
            if (frame.IsText)
            {
                try
                {
                    var s = Encoding.UTF8.GetString(frame.Data);
                    return s.Length > 200 ? s.Substring(0, 200) + "..." : s;
                }
                catch { /* fall through */ }
            }
            return BitConverter.ToString(frame.Data).Replace("-", " ").ToLowerInvariant();
        }

        /// <summary>
        /// 只发送不等待回复（用于心跳等场景，不阻塞也不占 send 锁太久）
        /// </summary>
        public async Task<bool> SendOnlyAsync(byte[] payload, CancellationToken externalCt = default)
        {
            if (_state != ConnectionState.Connected || _stream == null)
                return false;
            await _sendLock.WaitAsync().ConfigureAwait(false);
            try
            {
                await _stream.WriteAsync(payload, externalCt).ConfigureAwait(false);
                await _stream.FlushAsync(externalCt).ConfigureAwait(false);
                return true;
            }
            catch (Exception ex)
            {
                _log.Warn($"[{_config.Name}] 心跳发送失败：{ex.Message}");
                return false;
            }
            finally
            {
                _sendLock.Release();
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { StopAsync().GetAwaiter().GetResult(); } catch { /* ignore */ }
            _sendLock.Dispose();
        }

        private record ReadFrame(byte[] Data, bool IsText);
    }
}