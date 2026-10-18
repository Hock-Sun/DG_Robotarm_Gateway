using System;
using System.Collections.ObjectModel;
using System.Threading;
using ArmGateway.Models;

namespace ArmGateway.Services
{
    /// <summary>
    /// 日志收集：线程安全，所有写日志方法都可以从任意线程调用
    /// UI 通过绑定 Entries 实时显示
    /// </summary>
    public class LogService
    {
        private readonly SynchronizationContext? _uiContext;
        private int _seq;

        /// <summary>日志条目集合（最多保留 5000 条，避免内存无限增长）</summary>
        public ObservableCollection<LogEntry> Entries { get; } = new();

        public int MaxEntries { get; set; } = 5000;

        public LogService()
        {
            // 记录创建时的同步上下文，跨线程写入时 marshal 到 UI 线程
            _uiContext = SynchronizationContext.Current;
        }

        public void Info(string msg) => Write(LogLevel.Info, msg);
        public void Request(string msg) => Write(LogLevel.Request, msg);
        public void Response(string msg) => Write(LogLevel.Response, msg);
        public void Success(string msg) => Write(LogLevel.Success, msg);
        public void Warn(string msg) => Write(LogLevel.Warn, msg);
        public void Error(string msg) => Write(LogLevel.Error, msg);

        public void Write(LogLevel level, string msg)
        {
            var entry = new LogEntry
            {
                SeqNo = Interlocked.Increment(ref _seq),
                Timestamp = DateTime.Now,
                Level = level,
                Message = msg
            };

            if (_uiContext != null)
            {
                _uiContext.Post(_ => AddEntry(entry), null);
            }
            else
            {
                AddEntry(entry);
            }
        }

        private void AddEntry(LogEntry entry)
        {
            Entries.Add(entry);
            // 超出上限时丢弃最旧的
            while (Entries.Count > MaxEntries)
            {
                Entries.RemoveAt(0);
            }
        }

        public void Clear()
        {
            if (_uiContext != null)
            {
                _uiContext.Post(_ => Entries.Clear(), null);
            }
            else
            {
                Entries.Clear();
            }
        }
    }
}