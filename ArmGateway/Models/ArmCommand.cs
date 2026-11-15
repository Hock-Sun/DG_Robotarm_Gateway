using System.Collections.ObjectModel;
using ArmGateway.Models.ArmLibrary;
using Newtonsoft.Json;

namespace ArmGateway.Models
{
    /// <summary>
    /// 发送给机械臂的命令格式
    /// </summary>
    public enum ArmCommandFormat
    {
        /// <summary>JSON 字符串，UTF-8 编码发送（远程通讯 TCP 协议）</summary>
        Json,
        /// <summary>Modbus TCP HEX 帧（自动加 00 00 00 00 00 06 01 头）</summary>
        ModbusTcp,
        /// <summary>Modbus RTU HEX 帧（自动加 CRC-16）</summary>
        ModbusRtu,
        /// <summary>原始十六进制字节，直接发送，不添加任何头部或CRC（如单字节心跳 01）</summary>
        RawHex
    }

    /// <summary>
    /// 发送给机械臂的命令
    /// </summary>
    public class ArmCommand
    {
        /// <summary>唯一 ID</summary>
        public string Id { get; set; } = System.Guid.NewGuid().ToString("N");

        /// <summary>命令名（用于显示）</summary>
        public string Name { get; set; } = "新命令";

        /// <summary>
        /// 引用的指令模板 ID（空 = 原始模式，按 Format/Payload 直接发）
        /// </summary>
        public string TemplateId { get; set; } = string.Empty;

        /// <summary>模板参数值（仅当 TemplateId 非空时有效）</summary>
        public ObservableCollection<ParameterValue> ParameterValues { get; set; } = new();

        /// <summary>格式（TemplateId 为空时使用）</summary>
        public ArmCommandFormat Format { get; set; } = ArmCommandFormat.ModbusTcp;

        /// <summary>
        /// 负载数据（TemplateId 为空时使用）：
        ///   Json 格式 → JSON 字符串（如 {"cmdType":"query","dsID":"MCRemoteMonitor","queryAddr":["version"]}）
        ///   ModbusTcp/Rtu → 十六进制字符串，空格分隔（如 01 06 4E 23 00 01）
        /// </summary>
        public string Payload { get; set; } = string.Empty;

        /// <summary>发送后等待回复毫秒数（0 表示不等待）</summary>
        public int WaitReplyMs { get; set; } = 1500;

        /// <summary>
        /// 期望回复匹配模式（可选）：
        ///   - 为空时只要收到任何字节即视为成功
        ///   - 非空时按子串匹配回复内容（不区分大小写）
        /// </summary>
        public string ExpectReplyPattern { get; set; } = string.Empty;

        /// <summary>备注</summary>
        public string Description { get; set; } = string.Empty;
    }
}