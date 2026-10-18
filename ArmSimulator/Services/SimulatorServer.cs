using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ArmSimulator.Models;

namespace ArmSimulator.Services
{
    /// <summary>
    /// 模拟机械臂 TCP 服务端
    /// 功能：
    ///   - 监听指定端口，接受任意数量的客户端连接
    ///   - 每条连接后台读循环，按 \n / Modbus MBAP 拆帧
    ///   - 通过事件把每一帧抛给上层（UI 展示 + 自动应答引擎匹配）
    ///   - 支持把字节回写到指定客户端
    /// </summary>
    public class SimulatorServer : IDisposable
    {
        private TcpListener? _listener;
        private CancellationTokenSource? _cts;
        private Task? _acceptTask;

        private readonly ConcurrentDictionary<string, ClientConnection> _clients = new();
        public IReadOnlyDictionary<string, ClientConnection> Clients => _clients;

        /// <summary>状态变更事件（启动/停止/异常）</summary>
        public event Action<string>? StatusChanged;
        /// <summary>客户端连接事件</summary>
        public event Action<ClientConnection>? ClientConnected;
        /// <summary>客户端断开事件</summary>
        public event Action<ClientConnection>? ClientDisconnected;
        /// <summary>收到一帧（已切分好）</summary>
        public event Action<ClientConnection, ReadFrame>? FrameReceived;

        public bool IsRunning { get; private set; }
        public int ListenPort { get; private set; }
        public string BindIp { get; private set; } = "0.0.0.0";

        public void Start(string bindIp, int port)
        {
            if (IsRunning) return;
            try
            {
                var ip = IPAddress.Parse(bindIp);
                _listener = new TcpListener(ip, port);
                _listener.Start();
                BindIp = bindIp;
                ListenPort = port;
                IsRunning = true;
                StatusChanged?.Invoke($"已监听 {bindIp}:{port}");
            }
            catch (Exception ex)
            {
                StatusChanged?.Invoke($"启动失败：{ex.Message}");
                IsRunning = false;
                return;
            }

            _cts = new CancellationTokenSource();
            _acceptTask = Task.Run(() => AcceptLoopAsync(_cts.Token));
        }

        public async Task StopAsync()
        {
            if (!IsRunning) return;
            IsRunning = false;
            try
            {
                _cts?.Cancel();
                _listener?.Stop();

                // 关闭所有客户端
                foreach (var c in _clients.Values.ToList())
                {
                    try { c.Tcp.Close(); } catch { }
                }
                _clients.Clear();

                if (_acceptTask != null)
                {
                    try { await _acceptTask.ConfigureAwait(false); } catch { }
                }
            }
            finally
            {
                _cts?.Dispose();
                _cts = null;
                _acceptTask = null;
                _listener = null;
                StatusChanged?.Invoke("已停止");
            }
        }

        private async Task AcceptLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested && _listener != null)
            {
                TcpClient? tcp = null;
                try
                {
                    tcp = await _listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                    tcp.NoDelay = true;
                    var conn = new ClientConnection(tcp);
                    _clients[conn.Id] = conn;
                    ClientConnected?.Invoke(conn);
                    _ = Task.Run(() => ClientReadLoopAsync(conn, ct), ct);
                }
                catch (OperationCanceledException) { return; }
                catch (ObjectDisposedException) { return; }
                catch (Exception ex)
                {
                    StatusChanged?.Invoke($"接受连接异常：{ex.Message}");
                }
            }
        }

        private async Task ClientReadLoopAsync(ClientConnection conn, CancellationToken ct)
        {
            var stream = conn.Tcp.GetStream();
            var buffer = new byte[4096];
            var pending = new List<byte>(8192);

            try
            {
                while (!ct.IsCancellationRequested && conn.Tcp.Connected)
                {
                    int n;
                    try
                    {
                        n = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) { return; }
                    catch
                    {
                        // 连接被对方关闭或其他 IO 异常
                        return;
                    }
                    if (n == 0) return;

                    conn.BytesReceived += n;
                    for (int i = 0; i < n; i++) pending.Add(buffer[i]);

                    // 先按 \n 切（适合 JSON 文本协议）
                    ExtractByDelimiter(pending, conn);
                    // 再按 Modbus TCP MBAP 切（适合二进制协议）
                    ExtractByMbap(pending, conn);
                }
            }
            finally
            {
                _clients.TryRemove(conn.Id, out _);
                ClientDisconnected?.Invoke(conn);
            }
        }

        private void ExtractByDelimiter(List<byte> pending, ClientConnection conn)
        {
            while (true)
            {
                int idx = -1;
                for (int i = 0; i < pending.Count; i++)
                {
                    if (pending[i] == 0x0A) { idx = i; break; }
                }
                if (idx < 0) return;

                if (idx == 0) { pending.RemoveAt(0); continue; }

                var frameBytes = pending.GetRange(0, idx);
                pending.RemoveRange(0, idx + 1);

                if (frameBytes.Count > 0 && frameBytes[^1] == 0x0D)
                    frameBytes.RemoveAt(frameBytes.Count - 1);

                var data = frameBytes.ToArray();
                conn.FramesReceived++;
                FrameReceived?.Invoke(conn, new ReadFrame(data, IsText: true));
            }
        }

        private void ExtractByMbap(List<byte> pending, ClientConnection conn)
        {
            while (pending.Count >= 8)
            {
                if (pending[2] != 0 || pending[3] != 0) { pending.RemoveAt(0); continue; }
                int pduTotalLen = (pending[4] << 8) | pending[5];
                if (pduTotalLen < 2 || pduTotalLen > 253) { pending.RemoveAt(0); continue; }
                int totalLen = 6 + pduTotalLen;
                if (pending.Count < totalLen) return;

                byte unitId = pending[6];
                byte funcCode = pending[7];
                if (unitId < 1 || unitId > 247) { pending.RemoveAt(0); continue; }
                if (funcCode < 1 || funcCode > 127) { pending.RemoveAt(0); continue; }

                var data = pending.GetRange(0, totalLen).ToArray();
                pending.RemoveRange(0, totalLen);

                conn.FramesReceived++;
                FrameReceived?.Invoke(conn, new ReadFrame(data, IsText: false));
            }
        }

        /// <summary>向指定客户端发送字节</summary>
        public async Task<bool> SendAsync(ClientConnection conn, byte[] data, int delayMs = 0)
        {
            if (conn == null || !conn.Tcp.Connected) return false;
            try
            {
                if (delayMs > 0) await Task.Delay(delayMs).ConfigureAwait(false);
                var stream = conn.Tcp.GetStream();
                await stream.WriteAsync(data).ConfigureAwait(false);
                await stream.FlushAsync().ConfigureAwait(false);
                conn.BytesSent += data.Length;
                conn.FramesSent++;
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>广播到所有客户端</summary>
        public async Task<int> BroadcastAsync(byte[] data, int delayMs = 0)
        {
            int n = 0;
            foreach (var c in _clients.Values.ToList())
            {
                if (await SendAsync(c, data, delayMs).ConfigureAwait(false)) n++;
            }
            return n;
        }

        public void Dispose()
        {
            try { StopAsync().GetAwaiter().GetResult(); } catch { }
        }

        public record ReadFrame(byte[] Data, bool IsText);
    }
}
