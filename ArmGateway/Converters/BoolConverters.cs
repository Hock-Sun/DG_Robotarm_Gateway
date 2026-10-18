using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace ArmGateway.Converters
{
    /// <summary>
    /// bool → Visibility（true=Visible, false=Collapsed）
    /// </summary>
    public class BoolToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is bool b) return b ? Visibility.Visible : Visibility.Collapsed;
            return Visibility.Collapsed;
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => value is Visibility v && v == Visibility.Visible;
    }

    /// <summary>
    /// bool → 颜色（true=绿色，false=灰色）
    /// </summary>
    public class BoolToBrushConverter : IValueConverter
    {
        public System.Windows.Media.Color TrueColor { get; set; } = System.Windows.Media.Color.FromRgb(0x7E, 0xE7, 0x87);
        public System.Windows.Media.Color FalseColor { get; set; } = System.Windows.Media.Color.FromRgb(0x8B, 0x94, 0x9E);

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is bool b) return new SolidColorBrush(b ? TrueColor : FalseColor);
            return new SolidColorBrush(FalseColor);
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }

    /// <summary>
    /// 字符串状态 → 颜色（已连接=绿，连接中=黄，未连接=灰，错误=红）
    /// </summary>
    public class StatusToBrushConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var s = value as string ?? "";
            if (s.Contains("已连接")) return new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x7E, 0xE7, 0x87));
            if (s.Contains("连接中") || s.Contains("重连")) return new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xD2, 0x99, 0x22));
            if (s.Contains("失败") || s.Contains("错误") || s.Contains("异常")) return new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF8, 0x51, 0x49));
            if (s.Contains("已停止")) return new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x6E, 0x76, 0x81));
            return new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x8B, 0x94, 0x9E));
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}