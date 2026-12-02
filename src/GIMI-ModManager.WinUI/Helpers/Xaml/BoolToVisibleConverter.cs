using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;

namespace GIMI_ModManager.WinUI.Helpers.Xaml;

/// <summary>
/// 把布尔值转换为 <see cref="Visibility"/> 的转换器：<see langword="true"/> 表示可见，否则折叠。
/// </summary>
internal class BoolToVisibleConverter : IValueConverter
{
    // 参考实现：https://stackoverflow.com/questions/51542728/uwp-boolean-to-visibility-converter-doesnt-work
    /// <summary>
    /// 将布尔值转换为可见性。
    /// </summary>
    /// <param name="value">布尔值。</param>
    /// <param name="targetType">目标类型（未使用）。</param>
    /// <param name="parameter">转换器参数（未使用）。</param>
    /// <param name="language">语言标识（未使用）。</param>
    /// <returns>值为 <see langword="true"/> 时返回 <see cref="Visibility.Visible"/>，否则返回 <see cref="Visibility.Collapsed"/>。</returns>
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is bool && (bool)value)
            return Visibility.Visible;

        return Visibility.Collapsed;
    }

    /// <summary>
    /// 反向转换：仅当可见性为 <see cref="Visibility.Visible"/> 时返回 <see langword="true"/>。
    /// </summary>
    /// <param name="value">可见性值。</param>
    /// <param name="targetType">目标类型（未使用）。</param>
    /// <param name="parameter">转换器参数（未使用）。</param>
    /// <param name="language">语言标识（未使用）。</param>
    /// <returns>是否为可见状态。</returns>
    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        var visibility = value as Visibility?;
        return visibility != null && visibility == Visibility.Visible;
    }
}