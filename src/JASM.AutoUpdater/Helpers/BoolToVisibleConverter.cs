using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;
using System;

namespace JASM.AutoUpdater.Helpers;

/// <summary>
/// 将布尔值转换为 XAML 的 <see cref="Visibility"/> 值的转换器。
/// </summary>
internal class BoolToVisibleConverter : IValueConverter
{
    // 参考：https://stackoverflow.com/questions/51542728/uwp-boolean-to-visibility-converter-doesnt-work
    /// <summary>
    /// 将 <see langword="true"/> 转换为可见，其余情况转换为折叠。
    /// </summary>
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is bool && (bool)value)
            return Visibility.Visible;

        return Visibility.Collapsed;
    }

    /// <summary>
    /// 将可见性反向转换为布尔值（仅可见时为 <see langword="true"/>）。
    /// </summary>
    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        var visibility = value as Visibility?;
        return visibility != null && visibility == Visibility.Visible;
    }
}