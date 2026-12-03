using Microsoft.UI.Xaml.Data;

namespace JASM.ModManager.WinUI.Helpers.Xaml;

/// <summary>
/// 把"值是否为 <see langword="null"/>"转换为布尔值的 XAML 值转换器。
/// </summary>
public class ValueToBoolConverter : IValueConverter
{
    /// <summary>
    /// 判断输入值是否为非 <see langword="null"/>。
    /// </summary>
    /// <param name="value">要判断的值。</param>
    /// <param name="targetType">目标类型（未使用）。</param>
    /// <param name="parameter">转换器参数（未使用）。</param>
    /// <param name="language">语言标识（未使用）。</param>
    /// <returns>值非 <see langword="null"/> 时返回 <see langword="true"/>。</returns>
    public object Convert(object? value, Type targetType, object parameter, string language)
    {
        return value is not null;
    }

    /// <summary>
    /// 反向转换：原样返回输入值。
    /// </summary>
    /// <param name="value">输入值。</param>
    /// <param name="targetType">目标类型（未使用）。</param>
    /// <param name="parameter">转换器参数（未使用）。</param>
    /// <param name="language">语言标识（未使用）。</param>
    /// <returns>传入的值本身。</returns>
    public object? ConvertBack(object? value, Type targetType, object parameter, string language)
    {
        return value;
    }
}