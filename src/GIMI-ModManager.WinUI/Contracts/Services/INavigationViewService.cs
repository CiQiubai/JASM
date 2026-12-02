using Microsoft.UI.Xaml.Controls;

namespace GIMI_ModManager.WinUI.Contracts.Services;

/// <summary>
/// 导航视图服务：管理 <see cref="NavigationView"/> 的菜单项、选中状态与事件订阅。
/// </summary>
public interface INavigationViewService
{
    /// <summary>是否启用导航视图交互。</summary>
    public bool IsEnabled { get; set; }
    /// <summary>导航视图的菜单项集合，未提供时为 <see langword="null"/>。</summary>
    IList<object>? MenuItems { get; }

    /// <summary>导航视图中的设置项。</summary>
    object? SettingsItem { get; }

    /// <summary>绑定并初始化指定导航视图，同时订阅其事件。</summary>
    /// <param name="navigationView">要接管的导航视图。</param>
    void Initialize(NavigationView navigationView);

    /// <summary>取消对导航视图事件的订阅。</summary>
    void UnregisterEvents();

    /// <summary>查找与指定页面（及参数）对应的菜单项。</summary>
    /// <param name="pageType">目标页面类型。</param>
    /// <param name="parameter">可选的导航参数，用于区分同一页面的不同菜单项。</param>
    /// <returns>匹配的菜单项，未找到时为 <see langword="null"/>。</returns>
    NavigationViewItem? GetSelectedItem(Type pageType, object? parameter = null);
}