using System;
using System.Globalization;
using System.Windows.Data;

namespace ArmGateway.Converters
{
    /// <summary>
    /// bool ↔ object? 双向转换器：true → new object()（非空占位），false → null
    /// 用于 CheckBox.IsChecked 双向绑定到可空对象属性（如 ActionConfig.VideoCommand）
    /// </summary>
    public class NullableObjectConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value != null;

        public object? ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => (value is bool b && b) ? new object() : null;
    }
}
