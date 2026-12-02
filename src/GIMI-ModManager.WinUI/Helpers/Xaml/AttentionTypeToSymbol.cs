using GIMI_ModManager.WinUI.Services.Notifications;
using Microsoft.UI.Xaml.Data;

namespace GIMI_ModManager.WinUI.Helpers.Xaml;

/// <summary>
/// 把 <see cref="AttentionType"/> 转换为 Segoe MDL2 字体图标字符的 XAML 值转换器。
/// </summary>
public class AttentionTypeToSymbolConverter : IValueConverter
{
    /// <summary>
    /// 将 <see cref="AttentionType"/> 值或枚举名称字符串转换为图标字符。
    /// </summary>
    /// <param name="value">绑定的值，通常为 <see cref="AttentionType"/>。</param>
    /// <param name="targetType">目标类型（未使用）。</param>
    /// <param name="parameter">转换器参数，可为 <see cref="AttentionType"/> 或枚举名称字符串。</param>
    /// <param name="language">语言标识（未使用）。</param>
    /// <returns>对应的图标字符；输入为 <see langword="null"/> 时返回空字符串。</returns>
    /// <exception cref="ArgumentException">值无法识别为 <see cref="AttentionType"/> 时抛出。</exception>
    public object Convert(object? value, Type targetType, object parameter, string language)
    {
        // 优先使用转换器参数中指定的关注类型。
        if (parameter is AttentionType attentionType)
        {
            return GetSymbol(attentionType);
        }

        if (value is not null && value.GetType().IsEnum)
        {
            return GetSymbol((AttentionType)value);
        }

        // 参数也可能是枚举名称字符串。
        if (parameter is string enumString)
        {
            if (Enum.TryParse(typeof(AttentionType), enumString, out var result))
            {
                return GetSymbol((AttentionType)result);
            }
        }

        if (value is null)
        {
            return "";
        }

        throw new ArgumentException("Value is not of type AttentionType");
    }


    // 将关注类型映射为 Segoe MDL2 Assets 字体中的字形码位。
    private static string GetSymbol(AttentionType attentionType)
    {
        return attentionType switch
        {
            AttentionType.Added => "\uEA3B",
            AttentionType.Modified => "\uE8F1",
            AttentionType.UpdateAvailable => "\uE8F1",
            AttentionType.Error => "\uE783",
            AttentionType.None => "",
            _ => throw new ArgumentOutOfRangeException(nameof(attentionType), attentionType, null)
        };
    }

    /// <summary>
    /// 反向转换：根据参数中的枚举名称或 <see cref="AttentionType"/> 值还原为枚举值。
    /// </summary>
    /// <param name="value">目标值（未使用）。</param>
    /// <param name="targetType">目标类型（未使用）。</param>
    /// <param name="parameter">转换器参数，可为枚举名称字符串或 <see cref="AttentionType"/>。</param>
    /// <param name="language">语言标识（未使用）。</param>
    /// <returns>还原后的 <see cref="AttentionType"/> 值。</returns>
    /// <exception cref="ArgumentException">参数无法转换为 <see cref="AttentionType"/> 时抛出。</exception>
    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        if (parameter is string enumString)
        {
            return Enum.Parse(typeof(AttentionType), enumString);
        }

        if (parameter is AttentionType attentionType)
        {
            return attentionType;
        }

        throw new ArgumentException("Value could not be converted AttentionType");
    }
}