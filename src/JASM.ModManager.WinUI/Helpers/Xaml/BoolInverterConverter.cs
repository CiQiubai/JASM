using Microsoft.UI.Xaml.Data;

namespace JASM.ModManager.WinUI.Helpers.Xaml;

/// <summary>
/// 布尔取反转换器。
/// </summary>
public class BoolInverterConverter : IValueConverter
{
    /// <summary>
    /// 返回输入布尔值的逻辑非。
    /// </summary>
    /// <param name="value">布尔值。</param>
    /// <param name="targetType">目标类型（未使用）。</param>
    /// <param name="parameter">转换器参数（未使用）。</param>
    /// <param name="language">语言标识（未使用）。</param>
    /// <returns>取反后的布尔值。</returns>
    /// <exception cref="ArgumentException">输入值不是布尔类型时抛出。</exception>
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is bool @bool)
            return !@bool;

        throw new ArgumentException("Value must be a boolean", nameof(value));
    }

    /// <summary>
    /// 反向转换，同样返回输入布尔值的逻辑非。
    /// </summary>
    /// <param name="value">布尔值。</param>
    /// <param name="targetType">目标类型（未使用）。</param>
    /// <param name="parameter">转换器参数（未使用）。</param>
    /// <param name="language">语言标识（未使用）。</param>
    /// <returns>取反后的布尔值。</returns>
    /// <exception cref="ArgumentException">输入值不是布尔类型时抛出。</exception>
    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        if (value is bool @bool)
            return !@bool;

        throw new ArgumentException("Value must be a boolean", nameof(value));
    }
}