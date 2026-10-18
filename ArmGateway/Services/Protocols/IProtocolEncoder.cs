using ArmGateway.Models.ArmLibrary;

namespace ArmGateway.Services.Protocols
{
    /// <summary>
    /// 协议编码器：把渲染后的模板字符串转为发到 TCP 的字节。
    /// </summary>
    public interface IProtocolEncoder
    {
        ProtocolKind Kind { get; }
        /// <summary>将渲染后的字符串编码为字节</summary>
        byte[] Encode(string rendered);
    }

    /// <summary>
    /// Modbus TCP：HEX 字符串 → PDU → 加 MBAP 头 → 字节
    /// </summary>
    public class ModbusTcpEncoder : IProtocolEncoder
    {
        public ProtocolKind Kind => ProtocolKind.ModbusTcp;
        public byte[] Encode(string rendered)
        {
            var pdu = ModbusCodec.ParseHex(rendered ?? string.Empty);
            return ModbusCodec.WrapModbusTcp(pdu);
        }
    }

    /// <summary>
    /// Modbus RTU：HEX 字符串 → PDU → 加 CRC-16 → 字节
    /// </summary>
    public class ModbusRtuEncoder : IProtocolEncoder
    {
        public ProtocolKind Kind => ProtocolKind.ModbusRtu;
        public byte[] Encode(string rendered)
        {
            var pdu = ModbusCodec.ParseHex(rendered ?? string.Empty);
            return ModbusCodec.WrapModbusRtu(pdu);
        }
    }

    /// <summary>
    /// JSON 远程通讯：字符串原样 UTF-8 编码
    /// </summary>
    public class JsonRemoteEncoder : IProtocolEncoder
    {
        public ProtocolKind Kind => ProtocolKind.JsonRemote;
        public byte[] Encode(string rendered)
        {
            return System.Text.Encoding.UTF8.GetBytes(rendered ?? string.Empty);
        }
    }

    /// <summary>
    /// 编码器工厂
    /// </summary>
    public static class ProtocolEncoderFactory
    {
        public static IProtocolEncoder Create(ProtocolKind kind) => kind switch
        {
            ProtocolKind.ModbusTcp => new ModbusTcpEncoder(),
            ProtocolKind.ModbusRtu => new ModbusRtuEncoder(),
            ProtocolKind.JsonRemote => new JsonRemoteEncoder(),
            _ => new JsonRemoteEncoder()
        };
    }
}
