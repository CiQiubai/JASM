using JASM.ModManager.Core.GamesService;
using JASM.ModManager.WinUI.Contracts.Services;
using JASM.ModManager.WinUI.Helpers;
using JASM.ModManager.WinUI.ViewModels;
using Microsoft.UI.Xaml.Controls;
using System.Diagnostics.CodeAnalysis;

namespace JASM.ModManager.WinUI.Services;

/// <summary>
/// 导航视图服务：将 <see cref="NavigationView"/> 的菜单操作与页面导航服务连接起来。
/// </summary>
public class NavigationViewService : INavigationViewService
{
    private readonly INavigationService _navigationService;

    private readonly IPageService _pageService;

    private NavigationView? _navigationView;


    /// <summary>获取或设置导航视图是否启用。</summary>
    public bool IsEnabled
    {
        get => _navigationView!.IsEnabled;
        set => _navigationView!.IsEnabled = value;
    }

    /// <summary>导航视图的主菜单项集合。</summary>
    public IList<object>? MenuItems => _navigationView?.MenuItems;

    /// <summary>导航视图的底部菜单项集合。</summary>
    public object? SettingsItem => _navigationView?.SettingsItem;

    /// <summary>创建导航视图服务。</summary>
    /// <param name="navigationService">实际执行页面导航的服务。</param>
    /// <param name="pageService">用于将页面键解析为页面类型的服务。</param>
    public NavigationViewService(INavigationService navigationService, IPageService pageService)
    {
        _navigationService = navigationService;
        _pageService = pageService;
    }

    /// <summary>关联导航视图并订阅其后退与菜单项点击事件。</summary>
    /// <param name="navigationView">要托管的导航视图。</param>
    [MemberNotNull(nameof(_navigationView))]
    public void Initialize(NavigationView navigationView)
    {
        _navigationView = navigationView;
        _navigationView.BackRequested += OnBackRequested;
        _navigationView.ItemInvoked += OnItemInvoked;
    }

    /// <summary>取消订阅导航视图事件。</summary>
    public void UnregisterEvents()
    {
        if (_navigationView != null)
        {
            _navigationView.BackRequested -= OnBackRequested;
            _navigationView.ItemInvoked -= OnItemInvoked;
        }
    }

    /// <summary>查找与指定页面类型（及可选参数）对应的菜单项，用于高亮当前页。</summary>
    /// <param name="pageType">当前页面的类型。</param>
    /// <param name="parameter">导航参数，用于区分同一页面类型下的不同分类。</param>
    /// <returns>匹配的菜单项；未找到时返回 <see langword="null"/>。</returns>
    public NavigationViewItem? GetSelectedItem(Type pageType, object? parameter = null)
    {
        if (_navigationView != null)
        {
            return GetSelectedItem(_navigationView.MenuItems, pageType, parameter) ??
                   GetSelectedItem(_navigationView.FooterMenuItems, pageType);
        }

        return null;
    }

    private void OnBackRequested(NavigationView sender, NavigationViewBackRequestedEventArgs args) =>
        _navigationService.GoBack();

    private void OnItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (args.IsSettingsInvoked)
        {
            _navigationService.NavigateTo(typeof(SettingsViewModel).FullName!);
        }
        else
        {
            var selectedItem = args.InvokedItemContainer as NavigationViewItem;

            if (selectedItem?.GetValue(NavigationHelper.NavigateToProperty) is string pageKey)
            {
                var parameter = selectedItem?.GetValue(NavigationHelper.NavigateToParameterProperty);

                _navigationService.NavigateTo(pageKey, parameter);
            }
        }
    }

    private NavigationViewItem? GetSelectedItem(IEnumerable<object> menuItemsObjects, Type pageType,
        object? parameter = null)
    {
        var menuItems = menuItemsObjects.OfType<NavigationViewItem>().ToList();

        // 当导航参数为分类时，优先按分类内部名称匹配（同一页面可能对应多个分类项）
        if (parameter is ICategory category)
        {
            var categoryViewItem =
                menuItems.FirstOrDefault(item => category.InternalName.Equals(item.Tag));

            if (categoryViewItem != null)
            {
                return categoryViewItem;
            }
        }

        foreach (var item in menuItems.OfType<NavigationViewItem>())
        {
            if (IsMenuItemForPageType(item, pageType))
            {
                return item;
            }

            // 递归查找子菜单项
            var selectedChild = GetSelectedItem(item.MenuItems, pageType);
            if (selectedChild != null)
            {
                return selectedChild;
            }
        }

        return null;
    }

    private bool IsMenuItemForPageType(NavigationViewItem menuItem, Type sourcePageType)
    {
        if (menuItem.GetValue(NavigationHelper.NavigateToProperty) is string pageKey)
        {
            return _pageService.GetPageType(pageKey) == sourcePageType;
        }

        return false;
    }
}