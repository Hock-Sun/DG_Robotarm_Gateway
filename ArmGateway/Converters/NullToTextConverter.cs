using System;
using System.Globalization;
using System.Windows.Data;

namespace ArmGateway.Converters
{
    /// <summary>
    /// object? → "启用"/"未启用"（用于列表项副标题）
    /// ConverterParameter 留空时使用默认文本；可自定义。
    /// </summary>
    public class NullToTextConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (parameter is string s && s.Contains("|"))
            {
                var parts = s.Split('|', 2);
                return value != null ? parts[0] : parts[1];
            }
            return value != null ? "启用" : "未启用";
        }

        public object? ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => System.Windows.Data.Binding.DoNothing;
    }
}
