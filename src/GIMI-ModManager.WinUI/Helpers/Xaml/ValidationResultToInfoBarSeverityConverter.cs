using GIMI_ModManager.WinUI.ViewModels.CharacterManagerViewModels;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;

namespace GIMI_ModManager.WinUI.Helpers.Xaml;

/// <summary>
/// 把 <see cref="ValidationType"/> 转换为 <see cref="InfoBarSeverity"/> 的 XAML 值转换器，用于控制信息栏的显示样式。
/// </summary>
public class ValidationResultToInfoBarSeverityConverter : IValueConverter
{
    /// <summary>
    /// 将校验类型转换为信息栏严重级别。
    /// </summary>
    /// <param name="value">校验类型。</param>
    /// <param name="targetType">目标类型（未使用）。</param>
    /// <param name="parameter">转换器参数（未使用）。</param>
    /// <param name="language">语言标识（未使用）。</param>
    /// <returns>对应的严重级别；输入不是 <see cref="ValidationType"/> 时返回 <see langword="null"/>。</returns>
    /// <exception cref="ArgumentOutOfRangeException">校验类型不在预期范围内时抛出。</exception>
    public object? Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is not ValidationType type)
            return null;

        return type switch
        {
            ValidationType.Information => InfoBarSeverity.Informational,
            ValidationType.Warning => InfoBarSeverity.Warning,
            ValidationType.Error => InfoBarSeverity.Error,
            _ => throw new ArgumentOutOfRangeException()
        };
    }

    /// <summary>
    /// 反向转换：将信息栏严重级别还原为校验类型。
    /// </summary>
    /// <param name="value">信息栏严重级别。</param>
    /// <param name="targetType">目标类型（未使用）。</param>
    /// <param name="parameter">转换器参数（未使用）。</param>
    /// <param name="language">语言标识（未使用）。</param>
    /// <returns>对应的校验类型；输入不是 <see cref="InfoBarSeverity"/> 时返回 <see langword="null"/>。</returns>
    /// <exception cref="ArgumentOutOfRangeException">严重级别不在预期范围内时抛出。</exception>
    public object? ConvertBack(object value, Type targetType, object parameter, string language)
    {
        if (value is not InfoBarSeverity severity)
            return null;

        return severity switch
        {
            InfoBarSeverity.Informational => ValidationType.Information,
            InfoBarSeverity.Warning => ValidationType.Warning,
            InfoBarSeverity.Error => ValidationType.Error,
            _ => throw new ArgumentOutOfRangeException()
        };
    }
}