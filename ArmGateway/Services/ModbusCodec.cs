using System;
using System.Collections.Generic;

namespace ArmGateway.Services
{
    /// <summary>
    /// Modbus 编解码工具：
    ///   - HEX 字符串 ↔ 字节数组
    ///   - Modbus TCP 帧封装（自动加 MBAP 头）
    ///   - Modbus RTU 帧封装（自动加 CRC-16）
    /// </summary>
    public static class ModbusCodec
    {
        /// <summary>
        /// "01 06 4E 23 00 01" → byte[] { 0x01, 0x06, 0x4E, 0x23, 0x00, 0x01 }
        /// 支持空格/无分隔符/中英文逗号分隔
        /// </summary>
        public static byte[] ParseHex(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex))
                return Array.Empty<byte>();

            // 去掉所有分隔符（空格、tab、-, ,、|、0x、前后缀）
            var cleaned = hex
                .Replace(" ", "")
                .Replace("\t", "")
                .Replace(",", "")
                .Replace("，", "")
                .Replace("-", "")
                .Replace("|", "")
                .Replace("0x", "", StringComparison.OrdinalIgnoreCase)
                .Replace("\r", "")
                .Replace("\n", "");

            if (cleaned.Length % 2 != 0)
                throw new ArgumentException($"HEX 字符串长度必须为偶数，实际：{cleaned.Length}");

            var bytes = new byte[cleaned.Length / 2];
            for (int i = 0; i < bytes.Length; i++)
            {
                if (!byte.TryParse(cleaned.Substring(i * 2, 2),
                        System.Globalization.NumberStyles.HexNumber,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out bytes[i]))
                {
                    throw new ArgumentException($"HEX 字符串包含非法字符：{cleaned.Substring(i * 2, 2)}");
                }
            }
            return bytes;
        }

        public static string ToHex(byte[] data, string separator = " ")
        {
            if (data == null || data.Length == 0)
                return string.Empty;
            return BitConverter.ToString(data).Replace("-", separator).ToLowerInvariant();
        }

        /// <summary>
        /// 封装 Modbus TCP 帧（PDU + MBAP 头）
        /// 输入 PDU 视为 MBAP 之后的 PDU（含从站地址），如 01 06 4E 23 00 01
        /// 输出完整 MBAP+PDU 帧：00 00 00 00 00 06 01 06 4E 23 00 01
        /// Length 字段 = PDU 字节数（即从站地址 + 功能码 + 数据）
        /// </summary>
        public static byte[] WrapModbusTcp(byte[] pdu, ushort transactionId = 0)
        {
            if (pdu == null || pdu.Length < 1)
                throw new ArgumentException("Modbus PDU 不能为空");

            // MBAP: TransactionId(2) + ProtocolId(2=0) + Length(2) + PDU(...)
            var frame = new byte[6 + pdu.Length];
            frame[0] = (byte)(transactionId >> 8);
            frame[1] = (byte)(transactionId & 0xFF);
            frame[2] = 0x00;
            frame[3] = 0x00;
            frame[4] = (byte)(pdu.Length >> 8);
            frame[5] = (byte)(pdu.Length & 0xFF);
            Buffer.BlockCopy(pdu, 0, frame, 6, pdu.Length);
            return frame;
        }

        /// <summary>
        /// 封装 Modbus RTU 帧（PDU + CRC-16）
        /// </summary>
        public static byte[] WrapModbusRtu(byte[] pdu)
        {
            if (pdu == null || pdu.Length < 1)
                throw new ArgumentException("Modbus RTU PDU 不能为空");

            var frame = new byte[pdu.Length + 2];
            Buffer.BlockCopy(pdu, 0, frame, 0, pdu.Length);
            var crc = Crc16(pdu, 0, pdu.Length);
            frame[pdu.Length] = (byte)(crc & 0xFF);
            frame[pdu.Length + 1] = (byte)(crc >> 8);
            return frame;
        }

        /// <summary>
        /// Modbus CRC-16 (poly 0xA001，低位在前)
        /// </summary>
        public static ushort Crc16(byte[] data, int offset, int count)
        {
            ushort crc = 0xFFFF;
            for (int i = 0; i < count; i++)
            {
                crc ^= data[offset + i];
                for (int j = 0; j < 8; j++)
                {
                    if ((crc & 0x0001) != 0)
                        crc = (ushort)((crc >> 1) ^ 0xA001);
                    else
                        crc = (ushort)(crc >> 1);
                }
            }
            return crc;
        }
    }
}