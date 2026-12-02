using Microsoft.UI.Xaml.Data;

namespace GIMI_ModManager.WinUI.Helpers.Xaml;

/// <summary>
/// 把字符串转换为绝对 <see cref="Uri"/> 的 XAML 值转换器。
/// </summary>
public class StringToUri : IValueConverter
{
    /// <summary>
    /// 将绝对 URI 或字符串转换为 <see cref="Uri"/>。
    /// </summary>
    /// <param name="value">绑定的值，可为 <see cref="Uri"/> 或字符串。</param>
    /// <param name="targetType">目标类型（未使用）。</param>
    /// <param name="parameter">转换器参数（未使用）。</param>
    /// <param name="language">语言标识（未使用）。</param>
    /// <returns>绝对 URI；转换失败时返回空字符串或 <see langword="null"/>。</returns>
    public object? Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is Uri { IsAbsoluteUri: true } uri)
            return uri;

        if (value is not string str)
            return "";
        // 仅接受绝对 URI，相对路径会被视为无效。
        Uri.TryCreate(str, UriKind.Absolute, out uri!);
        return uri;
    }

    /// <summary>
    /// 反向转换：把值转换为其字符串表示。
    /// </summary>
    /// <param name="value">要转换的值。</param>
    /// <param name="targetType">目标类型（未使用）。</param>
    /// <param name="parameter">转换器参数（未使用）。</param>
    /// <param name="language">语言标识（未使用）。</param>
    /// <returns>值的字符串表示；值为 <see langword="null"/> 时返回 <see langword="null"/>。</returns>
    public object? ConvertBack(object value, Type targetType, object parameter, string language)
    {
        return value?.ToString();
    }
}