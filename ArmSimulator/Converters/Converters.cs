using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace ArmSimulator.Converters
{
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

    public class InverseBoolConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is bool b && !b;
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => value is bool b && !b;
    }

    /// <summary>
    /// 枚举 ↔ bool：ConverterParameter 写要匹配的枚举值名（字符串）
    /// 用于 RadioButton / 单选场景
    /// </summary>
    public class EnumToBoolConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null || parameter == null) return false;
            string paramStr = parameter.ToString() ?? "";
            if (string.IsNullOrEmpty(paramStr)) return false;
            // 支持 "Hex" / "Json" / "Text" 简写（去掉命名空间）
            string valueName = value.ToString() ?? "";
            return string.Equals(valueName, paramStr, StringComparison.OrdinalIgnoreCase);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is bool b && b && parameter != null)
            {
                string paramStr = parameter.ToString() ?? "";
                if (Enum.TryParse(targetType, paramStr, ignoreCase: true, out var result))
                    return result;
            }
            return Binding.DoNothing;
        }
    }

    /// <summary>
    /// 把枚举值列表提供给 ItemsControl（每项带 Value/Name 字段）
    /// XAML: ItemsSource="{Binding Source={x:Static models:ResponseFormat.Hex}, Converter={StaticResource EnumValues}, ConverterParameter=ResponseFormat}"
    /// </summary>
    public class EnumValuesConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            Type? enumType = null;
            if (parameter is Type t) enumType = t;
            else if (parameter is string s) enumType = Type.GetType(s) ?? ResolveByName(s);
            else if (value is Type vt) enumType = vt;

            if (enumType == null || !enumType.IsEnum) return new List<EnumItem>();

            var items = new List<EnumItem>();
            foreach (var v in Enum.GetValues(enumType))
            {
                items.Add(new EnumItem { Value = v, Name = v?.ToString() ?? "" });
            }
            return items;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => Binding.DoNothing;

        private static Type? ResolveByName(string name)
        {
            // 直接尝试常见命名空间
            var candidates = new[]
            {
                $"ArmSimulator.Models.{name}",
                $"ArmGateway.Models.{name}",
            };
            foreach (var c in candidates)
            {
                var t = Type.GetType(c);
                if (t != null) return t;
            }
            return null;
        }
    }

    public class EnumItem
    {
        public object? Value { get; set; }
        public string Name { get; set; } = "";
    }
}
