using System;

namespace ArmGateway.Models
{
    /// <summary>
    /// 日志条目级别
    /// </summary>
    public enum LogLevel
    {
        Info,
        Request,
        Response,
        Success,
        Warn,
        Error
    }

    /// <summary>
    /// 单条日志
    /// </summary>
    public class LogEntry
    {
        public int SeqNo { get; set; }
        public DateTime Timestamp { get; set; } = DateTime.Now;
        public LogLevel Level { get; set; } = LogLevel.Info;
        public string Message { get; set; } = string.Empty;

        /// <summary>
        /// UI 显示用的级别字符串（与用户既有项目风格一致）
        /// </summary>
        public string LevelText => Level switch
        {
            LogLevel.Info => "INFO",
            LogLevel.Request => "REQUEST",
            LogLevel.Response => "RESPONSE",
            LogLevel.Success => "SUCCESS",
            LogLevel.Warn => "WARN",
            LogLevel.Error => "ERROR",
            _ => Level.ToString().ToUpper()
        };
    }
}