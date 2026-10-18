using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ArmGateway.Models;

namespace ArmGateway.Services
{
    /// <summary>
    /// 联动指令发送器：
    ///   - UDP：每次用一次性 UdpClient（避免端口耗尽）
    ///   - TCP：默认短连即用即关，可选保持连接
    /// </summary>
    public class CommandDispatcher
    {
        private readonly LogService _log;

        public CommandDispatcher(LogService log)
        {
            _log = log;
        }

        /// <summary>
        /// 发送一条联动指令
        /// </summary>
        public async Task<bool> SendAsync(SyncedCommand cmd, CancellationToken ct = default)
        {
            if (cmd == null) return false;
            try
            {
                var bytes = EncodePayload(cmd);
                if (bytes == null || bytes.Length == 0)
                {
                    _log.Warn($"[联动] {cmd.Name} 负载为空，跳过");
                    return false;
                }

                string preview = Encoding.UTF8.GetString(bytes);

                if (cmd.Transport == SyncedTransport.Udp)
                {
                    using var udp = new UdpClient();
                    udp.Client.SendTimeout = cmd.TcpConnectTimeoutMs;
                    var ep = new IPEndPoint(IPAddress.Parse(cmd.TargetIp), cmd.TargetPort);
                    await udp.SendAsync(bytes, bytes.Length, ep).ConfigureAwait(false);
                    _log.Success($"[UDP→{cmd.TargetIp}:{cmd.TargetPort}] {cmd.Name} ({bytes.Length}B)：{preview}");
                    return true;
                }
                else // Tcp
                {
                    using var tcp = new TcpClient { NoDelay = true };
                    using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    connectCts.CancelAfter(cmd.TcpConnectTimeoutMs);

                    await tcp.ConnectAsync(cmd.TargetIp, cmd.TargetPort).WaitAsync(connectCts.Token).ConfigureAwait(false);
                    var stream = tcp.GetStream();
                    await stream.WriteAsync(bytes, ct).ConfigureAwait(false);
                    await stream.FlushAsync(ct).ConfigureAwait(false);
                    _log.Success($"[TCP→{cmd.TargetIp}:{cmd.TargetPort}] {cmd.Name} ({bytes.Length}B)：{preview}");

                    if (!cmd.CloseAfterSend)
                    {
                        // 不关：仅停留一会等对方处理
                        await Task.Delay(100, ct).ConfigureAwait(false);
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                _log.Error($"[联动] {cmd.Name} 发送失败：{ex.Message}");
                return false;
            }
        }

        private static byte[]? EncodePayload(SyncedCommand cmd)
        {
            var payload = cmd.Payload ?? string.Empty;
            if (payload.Length == 0) return Array.Empty<byte>();

            return cmd.DataFormat switch
            {
                SyncedDataFormat.Hex => ModbusCodec.ParseHex(payload),
                SyncedDataFormat.Json => Encoding.UTF8.GetBytes(payload),
                SyncedDataFormat.Utf8String => Encoding.UTF8.GetBytes(payload),
                SyncedDataFormat.Ascii => Encoding.ASCII.GetBytes(payload),
                _ => Encoding.UTF8.GetBytes(payload)
            };
        }
    }
}