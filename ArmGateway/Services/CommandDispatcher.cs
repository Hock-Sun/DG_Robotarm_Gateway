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
    ///   支持 DeviceLinkCommand 与历史 SyncedCommand
    /// </summary>
    public class CommandDispatcher
    {
        private readonly LogService _log;

        public CommandDispatcher(LogService log)
        {
            _log = log;
        }

        /// <summary>
        /// 发送一条外设联动指令（支持条屏、沙盘PLC、机械臂播放器等）
        /// </summary>
        public async Task<bool> SendAsync(DeviceLinkCommand cmd, CancellationToken ct = default)
        {
            if (cmd == null) return false;
            try
            {
                var bytes = EncodePayload(cmd.Payload, cmd.DataFormat);
                if (bytes == null || bytes.Length == 0)
                {
                    _log.Warn($"[联动] [{cmd.DeviceCategory}] {cmd.Name} 负载为空，跳过");
                    return false;
                }

                string targetIp = cmd.TargetIp?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(targetIp) || cmd.TargetPort < 1 || cmd.TargetPort > 65535)
                {
                    _log.Error($"[联动] [{cmd.DeviceCategory}] {cmd.Name} 目标地址无效：{targetIp}:{cmd.TargetPort}");
                    return false;
                }

                string preview = MakePreview(bytes, cmd.DataFormat);

                if (cmd.Transport == SyncedTransport.Udp)
                {
                    using var udp = new UdpClient();
                    udp.Client.SendTimeout = cmd.TcpConnectTimeoutMs;
                    var ep = new IPEndPoint(IPAddress.Parse(targetIp), cmd.TargetPort);
                    await udp.SendAsync(bytes, bytes.Length, ep).ConfigureAwait(false);
                    _log.Success($"[UDP→{targetIp}:{cmd.TargetPort}] [{cmd.DeviceCategory}] {cmd.Name} ({bytes.Length}B)：{preview}");
                    return true;
                }
                else // Tcp
                {
                    using var tcp = new TcpClient { NoDelay = true };
                    using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    connectCts.CancelAfter(cmd.TcpConnectTimeoutMs);

                    await tcp.ConnectAsync(targetIp, cmd.TargetPort).WaitAsync(connectCts.Token).ConfigureAwait(false);
                    var stream = tcp.GetStream();
                    await stream.WriteAsync(bytes, ct).ConfigureAwait(false);
                    await stream.FlushAsync(ct).ConfigureAwait(false);
                    _log.Success($"[TCP→{targetIp}:{cmd.TargetPort}] [{cmd.DeviceCategory}] {cmd.Name} ({bytes.Length}B)：{preview}");

                    if (!cmd.CloseAfterSend)
                    {
                        await Task.Delay(100, ct).ConfigureAwait(false);
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                _log.Error($"[联动] [{cmd.DeviceCategory}] {cmd.Name} 发送失败：{ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// 兼容发送老 SyncedCommand 指令
        /// </summary>
        public async Task<bool> SendAsync(SyncedCommand cmd, CancellationToken ct = default)
        {
            if (cmd == null) return false;
            var adapter = new DeviceLinkCommand
            {
                Name = cmd.Name,
                DeviceCategory = "外设",
                Transport = cmd.Transport,
                TargetIp = cmd.TargetIp,
                TargetPort = cmd.TargetPort,
                DataFormat = cmd.DataFormat,
                Payload = cmd.Payload,
                CloseAfterSend = cmd.CloseAfterSend,
                TcpConnectTimeoutMs = cmd.TcpConnectTimeoutMs
            };
            return await SendAsync(adapter, ct).ConfigureAwait(false);
        }

        private static byte[]? EncodePayload(string? payload, SyncedDataFormat dataFormat)
        {
            payload ??= string.Empty;
            if (payload.Length == 0) return Array.Empty<byte>();

            return dataFormat switch
            {
                SyncedDataFormat.Hex => ModbusCodec.ParseHex(payload),
                SyncedDataFormat.Json => Encoding.UTF8.GetBytes(payload),
                SyncedDataFormat.Utf8String => Encoding.UTF8.GetBytes(payload),
                SyncedDataFormat.Ascii => Encoding.ASCII.GetBytes(payload),
                _ => Encoding.UTF8.GetBytes(payload)
            };
        }

        private static string MakePreview(byte[] bytes, SyncedDataFormat format)
        {
            if (format == SyncedDataFormat.Hex)
            {
                return BitConverter.ToString(bytes).Replace("-", " ").ToLowerInvariant();
            }
            try
            {
                var s = Encoding.UTF8.GetString(bytes);
                return s.Length > 100 ? s[..100] + "..." : s;
            }
            catch
            {
                return BitConverter.ToString(bytes).Replace("-", " ").ToLowerInvariant();
            }
        }
    }
}
