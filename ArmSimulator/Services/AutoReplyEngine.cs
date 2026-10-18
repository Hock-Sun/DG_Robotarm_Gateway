using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ArmGateway.Services;
using ArmSimulator.Models;

namespace ArmSimulator.Services
{
    /// <summary>
    /// 自动应答引擎：收到一帧后，按规则集合匹配并发送响应
    /// </summary>
    public class AutoReplyEngine
    {
        private readonly ObservableCollection<AutoReplyRule> _rules;
        private readonly SimulatorServer _server;

        public AutoReplyEngine(ObservableCollection<AutoReplyRule> rules, SimulatorServer server)
        {
            _rules = rules;
            _server = server;
        }

        /// <summary>
        /// 处理一帧：尝试匹配所有启用的规则，按第一条命中规则发回响应
        /// </summary>
        public async Task<AutoReplyHit?> TryReplyAsync(SimulatorServer.ReadFrame frame, ClientConnection conn)
        {
            foreach (var rule in _rules)
            {
                if (!rule.Enabled) continue;
                if (!MatchFrame(frame, rule)) continue;

                // 命中 → 按规则格式编码并发送
                byte[] responseBytes = EncodeResponse(rule);
                if (responseBytes.Length == 0) return null;

                if (rule.DelayMs > 0) await Task.Delay(rule.DelayMs).ConfigureAwait(false);
                var ok = await _server.SendAsync(conn, responseBytes).ConfigureAwait(false);
                if (ok)
                {
                    return new AutoReplyHit(rule, responseBytes);
                }
            }
            return null;
        }

        private static bool MatchFrame(SimulatorServer.ReadFrame frame, AutoReplyRule rule)
        {
            if (string.IsNullOrEmpty(rule.MatchPattern)) return false;
            var pattern = rule.MatchPattern;
            switch (rule.MatchMode)
            {
                case MatchMode.ContainsText:
                    {
                        if (!frame.IsText) return false;
                        var s = Encoding.UTF8.GetString(frame.Data);
                        return s.IndexOf(pattern, StringComparison.OrdinalIgnoreCase) >= 0;
                    }
                case MatchMode.ContainsHex:
                    {
                        byte[] needle;
                        try { needle = ModbusCodec.ParseHex(pattern); }
                        catch { return false; }
                        if (needle.Length == 0) return false;
                        return ContainsSubarray(frame.Data, needle);
                    }
                case MatchMode.ExactHex:
                    {
                        byte[] needle;
                        try { needle = ModbusCodec.ParseHex(pattern); }
                        catch { return false; }
                        if (frame.Data.Length != needle.Length) return false;
                        for (int i = 0; i < needle.Length; i++)
                            if (frame.Data[i] != needle[i]) return false;
                        return true;
                    }
            }
            return false;
        }

        private static bool ContainsSubarray(byte[] haystack, byte[] needle)
        {
            if (needle.Length > haystack.Length) return false;
            for (int i = 0; i <= haystack.Length - needle.Length; i++)
            {
                bool match = true;
                for (int j = 0; j < needle.Length; j++)
                {
                    if (haystack[i + j] != needle[j]) { match = false; break; }
                }
                if (match) return true;
            }
            return false;
        }

        public static byte[] EncodeResponse(AutoReplyRule rule)
        {
            if (string.IsNullOrEmpty(rule.ResponsePayload)) return Array.Empty<byte>();
            switch (rule.ResponseFormat)
            {
                case ResponseFormat.Hex:
                    try { return ModbusCodec.ParseHex(rule.ResponsePayload); }
                    catch { return Array.Empty<byte>(); }
                case ResponseFormat.Json:
                case ResponseFormat.Text:
                default:
                    return Encoding.UTF8.GetBytes(rule.ResponsePayload);
            }
        }
    }

    public record AutoReplyHit(AutoReplyRule Rule, byte[] Response);
}
