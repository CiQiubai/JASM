using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace JASM.ModManager.WinUI.Helpers;

// 用于为 NavigationViewItem 设置导航目标的辅助类。
//
// XAML 中的用法：
// &lt;NavigationViewItem x:Uid="Shell_Main" Icon="Document" helpers:NavigationHelper.NavigateTo="AppName.ViewModels.MainViewModel" /&gt;
//
// 代码中的用法：
// NavigationHelper.SetNavigateTo(navigationViewItem, typeof(MainViewModel).FullName);

/// <summary>
/// 通过附加属性为 <see cref="NavigationViewItem"/> 指定导航目标页面与导航参数。
/// </summary>
public class NavigationHelper
{
    /// <summary>
    /// 获取附加属性 <c>NavigateTo</c> 的值（导航目标页面的完整类型名）。
    /// </summary>
    /// <param name="item">目标导航项。</param>
    /// <returns>导航目标页面的完整类型名。</returns>
    public static string GetNavigateTo(NavigationViewItem item) => (string)item.GetValue(NavigateToProperty);

    /// <summary>
    /// 获取附加属性 <c>NavigateToParameter</c> 的值（传递给目标页面的导航参数）。
    /// </summary>
    /// <param name="item">目标导航项。</param>
    /// <returns>导航参数对象。</returns>
    public static object GetNavigateToParameter(NavigationViewItem item) => item.GetValue(NavigateToParameterProperty);

    /// <summary>
    /// 设置附加属性 <c>NavigateTo</c> 的值（导航目标页面的完整类型名）。
    /// </summary>
    /// <param name="item">目标导航项。</param>
    /// <param name="value">导航目标页面的完整类型名。</param>
    public static void SetNavigateTo(NavigationViewItem item, string value) => item.SetValue(NavigateToProperty, value);

    /// <summary>
    /// 设置附加属性 <c>NavigateToParameter</c> 的值（传递给目标页面的导航参数）。
    /// </summary>
    /// <param name="item">目标导航项。</param>
    /// <param name="value">导航参数对象。</param>
    public static void SetNavigateToParameter(NavigationViewItem item, object value) =>
        item.SetValue(NavigateToParameterProperty, value);

    /// <summary>
    /// 附加依赖属性：导航目标页面的完整类型名。
    /// </summary>
    public static readonly DependencyProperty NavigateToProperty =
        DependencyProperty.RegisterAttached("NavigateTo", typeof(string), typeof(NavigationHelper),
            new PropertyMetadata(null));

    /// <summary>
    /// 附加依赖属性：导航时传递给目标页面的参数。
    /// </summary>
    public static readonly DependencyProperty NavigateToParameterProperty =
        DependencyProperty.RegisterAttached("NavigateToParameter", typeof(object), typeof(NavigationHelper),
            new PropertyMetadata(null));
}