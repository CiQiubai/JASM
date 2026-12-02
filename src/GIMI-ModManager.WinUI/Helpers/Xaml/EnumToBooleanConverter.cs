using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;

namespace GIMI_ModManager.WinUI.Helpers.Xaml;

/// <summary>
/// 把 <see cref="ElementTheme"/> 枚举值与指定枚举名称比较，转换为布尔值的 XAML 值转换器（常用于单选项绑定）。
/// </summary>
public class EnumToBooleanConverter : IValueConverter
{
    public EnumToBooleanConverter()
    {
    }

    /// <summary>
    /// 判断当前枚举值是否与转换器参数中的枚举名称相同。
    /// </summary>
    /// <param name="value">绑定的枚举值。</param>
    /// <param name="targetType">目标类型（未使用）。</param>
    /// <param name="parameter">要比较的枚举名称字符串。</param>
    /// <param name="language">语言标识（未使用）。</param>
    /// <returns>相等时返回 <see langword="true"/>，否则返回 <see langword="false"/>。</returns>
    /// <exception cref="ArgumentException">值不是已定义的枚举，或参数不是枚举名称时抛出。</exception>
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (parameter is string enumString)
        {
            // 注意：这里固定校验 ElementTheme，而不是 value 的运行时类型。
            if (!Enum.IsDefined(typeof(ElementTheme), value))
            {
                throw new ArgumentException("ExceptionEnumToBooleanConverterValueMustBeAnEnum");
            }

            var enumValue = Enum.Parse(typeof(ElementTheme), enumString);

            return enumValue.Equals(value);
        }

        throw new ArgumentException("ExceptionEnumToBooleanConverterParameterMustBeAnEnumName");
    }

    /// <summary>
    /// 反向转换：根据参数中的枚举名称返回对应的 <see cref="ElementTheme"/> 值。
    /// </summary>
    /// <param name="value">目标值（未使用）。</param>
    /// <param name="targetType">目标类型（未使用）。</param>
    /// <param name="parameter">枚举名称字符串。</param>
    /// <param name="language">语言标识（未使用）。</param>
    /// <returns>解析得到的 <see cref="ElementTheme"/> 值。</returns>
    /// <exception cref="ArgumentException">参数不是枚举名称时抛出。</exception>
    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        if (parameter is string enumString)
        {
            return Enum.Parse(typeof(ElementTheme), enumString);
        }

        throw new ArgumentException("ExceptionEnumToBooleanConverterParameterMustBeAnEnumName");
    }
}