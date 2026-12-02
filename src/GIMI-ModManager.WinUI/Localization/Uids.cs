using Microsoft.UI.Xaml;

namespace GIMI_ModManager.WinUI.Localization;

/// <summary>
/// 附加属性，用于在 XAML 中声明元素的本地化资源键，
/// 例如 <c>l:Uids.Uid="/Settings/LanguageSelectorTitle.Text"</c>。
/// </summary>
public static class Uids
{
    /// <summary>声明本地化资源键的附加属性。</summary>
    public static readonly DependencyProperty UidProperty = DependencyProperty.RegisterAttached(
        "Uid",
        typeof(string),
        typeof(Uids),
        new PropertyMetadata(default(string)));

    /// <summary>
    /// 每当 XAML 为元素赋值 <see cref="UidProperty"/> 时触发，
    /// 使 <see cref="UidLocalizer"/> 能够跟踪该元素并立即完成本地化。
    /// </summary>
    internal static event EventHandler<DependencyObject>? DependencyObjectUidSet;

    /// <summary>读取元素的本地化资源键。</summary>
    /// <param name="dependencyObject">目标依赖对象。</param>
    /// <returns>资源键字符串。</returns>
    public static string GetUid(DependencyObject dependencyObject)
    {
        return (string)dependencyObject.GetValue(UidProperty);
    }

    /// <summary>设置元素的本地化资源键，并通知 <see cref="UidLocalizer"/> 立即处理。</summary>
    /// <param name="dependencyObject">目标依赖对象。</param>
    /// <param name="uid">资源键字符串。</param>
    public static void SetUid(DependencyObject dependencyObject, string uid)
    {
        dependencyObject.SetValue(UidProperty, uid);
        DependencyObjectUidSet?.Invoke(null, dependencyObject);
    }
}
