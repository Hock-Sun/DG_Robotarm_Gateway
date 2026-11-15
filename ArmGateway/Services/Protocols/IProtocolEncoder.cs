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
    /// Modbus TCP：HEX 字符串 → 智能包装 MBAP 头（若已是完整 MBAP 帧则不重复封装） → 字节
    /// </summary>
    public class ModbusTcpEncoder : IProtocolEncoder
    {
        public ProtocolKind Kind => ProtocolKind.ModbusTcp;
        public byte[] Encode(string rendered)
        {
            var bytes = ModbusCodec.ParseHex(rendered ?? string.Empty);
            // 智能识别：若已经是标准的 Modbus TCP MBAP 完整帧（TransactionId+ProtocolId=0+Length+PDU），直接使用
            if (bytes.Length >= 8 && bytes[2] == 0 && bytes[3] == 0)
            {
                int len = (bytes[4] << 8) | bytes[5];
                if (len + 6 == bytes.Length)
                {
                    return bytes;
                }
            }
            return ModbusCodec.WrapModbusTcp(bytes);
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
