using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using ArmGateway.Models.ArmLibrary;

namespace ArmGateway.Services.Protocols
{
    /// <summary>
    /// 模板字符串渲染器。把 {Name}、{Name:X2} 之类的占位符替换为实际值。
    /// 支持 int（按 IntFormat 格式化）和 string（直接替换）参数。
    /// </summary>
    public static class TemplateRenderer
    {
        // 匹配 {Name} 或 {Name:format}
        private static readonly Regex PlaceholderRegex = new(@"\{(?<name>[A-Za-z_][A-Za-z0-9_]*)(?::(?<fmt>[^}]+))?\}", RegexOptions.Compiled);

        /// <summary>
        /// 用参数值渲染模板。
        /// 返回 (渲染结果, 错误列表)；未提供的参数会替换为空字符串并记入错误列表。
        /// </summary>
        public static (string Rendered, List<string> Errors) Render(string template, IEnumerable<ArmCommandParameter> paramDefs, IEnumerable<ParameterValue>? values)
        {
            var errors = new List<string>();
            if (string.IsNullOrEmpty(template)) return (string.Empty, errors);

            // 建立 Name -> Value 字典
            var valueMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (values != null)
            {
                foreach (var v in values)
                {
                    if (!string.IsNullOrEmpty(v.Name))
                        valueMap[v.Name] = v.Value ?? string.Empty;
                }
            }

            // 建立 Name -> Default 字典
            var defMap = new Dictionary<string, ArmCommandParameter>(StringComparer.OrdinalIgnoreCase);
            if (paramDefs != null)
            {
                foreach (var p in paramDefs)
                {
                    if (!string.IsNullOrEmpty(p.Name))
                        defMap[p.Name] = p;
                }
            }

            var rendered = PlaceholderRegex.Replace(template, m =>
            {
                var name = m.Groups["name"].Value;
                var fmt = m.Groups["fmt"].Success ? m.Groups["fmt"].Value : null;

                string raw;
                if (valueMap.TryGetValue(name, out var v))
                {
                    raw = v;
                }
                else if (defMap.TryGetValue(name, out var def))
                {
                    raw = def.DefaultValue;
                }
                else
                {
                    errors.Add($"模板中引用了未定义的参数：{name}");
                    return string.Empty;
                }

                if (fmt == null) return raw;

                // 按 format 格式化（int 走十六进制/十进制等；string 不应用此格式）
                ArmCommandParameter dp;
                if (defMap.TryGetValue(name, out dp) && dp.Type.Equals("int", StringComparison.OrdinalIgnoreCase))
                {
                    if (int.TryParse(raw, out var iVal))
                    {
                        try { return iVal.ToString(fmt, System.Globalization.CultureInfo.InvariantCulture); }
                        catch (FormatException) { return iVal.ToString(); }
                    }
                }
                // 字符串/其他格式：原样输出
                return raw;
            });
            return (rendered, errors);
        }
    }
}
