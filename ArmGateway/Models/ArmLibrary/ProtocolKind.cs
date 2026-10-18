namespace ArmGateway.Models.ArmLibrary
{
    /// <summary>
    /// 协议类型
    /// </summary>
    public enum ProtocolKind
    {
        /// <summary>Modbus TCP 帧（加 MBAP 头，不加 CRC）</summary>
        ModbusTcp,
        /// <summary>Modbus RTU 帧（末尾加 CRC-16）</summary>
        ModbusRtu,
        /// <summary>JSON ASCII 远程通讯（UTF-8 文本行）</summary>
        JsonRemote
    }
}
