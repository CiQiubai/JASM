using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;

namespace JASM.ModManager.WinUI.Contracts.Services;

/// <summary>
/// 导航服务：封装 <see cref="Frame"/> 的页面导航、前进后退与返回栈管理。
/// </summary>
public interface INavigationService
{
    /// <summary>页面导航完成后触发。</summary>
    event NavigatedEventHandler Navigated;
    /// <summary>是否可以前进。</summary>
    bool CanGoForward { get; }
    /// <summary>是否可以后退。</summary>
    bool CanGoBack { get; }

    /// <summary>承载页面的导航框架。</summary>
    Frame? Frame { get; set; }

    /// <summary>
    /// 导航到指定页面键对应的页面。
    /// </summary>
    /// <param name="pageKey">页面键，通常是 ViewModel 的完整类型名。</param>
    /// <param name="parameter">传递给目标页面的导航参数。</param>
    /// <param name="clearNavigation">为 <see langword="true"/> 时先清空返回栈。</param>
    /// <param name="transitionInfo">可选的页面切换动画。</param>
    /// <returns>导航是否成功发起。</returns>
    bool NavigateTo(string pageKey, object? parameter = null, bool clearNavigation = false,
        NavigationTransitionInfo? transitionInfo = null);

    /// <summary>导航到指定内部名称对应的角色详情页；若设置中启用了画廊视图，则改为导航到角色画廊页。</summary>
    /// <param name="internalName">角色的内部名称。</param>
    /// <param name="clearNavigation">为 <see langword="true"/> 时先清空返回栈。</param>
    /// <returns>导航是否成功发起。</returns>
    bool NavigateToCharacterDetails(string internalName, bool clearNavigation = false);

    /// <summary>在导航历史中前进。</summary>
    /// <returns>是否成功前进。</returns>
    bool GoForward();

    /// <summary>在导航历史中后退。</summary>
    /// <returns>是否成功后退。</returns>
    bool GoBack();

    /// <summary>指定下一次连接动画使用的列表数据项。</summary>
    /// <param name="item">参与连接动画的数据项。</param>
    void SetListDataItemForNextConnectedAnimation(object item);

    /// <summary>清空返回栈。</summary>
    /// <param name="amountToClear">要清除的条目数量，-1 表示全部清除。</param>
    /// <param name="clearFromMostRecent">为 <see langword="true"/> 时从最近的历史记录开始清除。</param>
    void ClearBackStack(int amountToClear = -1, bool clearFromMostRecent = true);

    /// <summary>获取当前返回栈中的所有条目。</summary>
    /// <returns>返回栈条目集合。</returns>
    public ICollection<PageStackEntry> GetBackStackItems();

    /// <summary>获取可读的导航历史记录（页面类型与参数）。</summary>
    /// <returns>导航历史项集合。</returns>
    public IReadOnlyCollection<NavigationHistoryItem> GetNavigationHistory();
}

/// <summary>
/// 导航历史中的一项，记录页面类型及其导航参数。
/// </summary>
public record NavigationHistoryItem
{
    /// <summary>使用页面类型与参数创建导航历史项。</summary>
    /// <param name="PageType">页面类型。</param>
    /// <param name="Parameter">导航参数。</param>
    public NavigationHistoryItem(Type PageType, object? Parameter)
    {
        this.PageType = PageType;
        this.Parameter = Parameter;
    }

    /// <summary>从框架的返回栈条目创建导航历史项。</summary>
    /// <param name="pageStackEntry">返回栈条目。</param>
    public NavigationHistoryItem(PageStackEntry pageStackEntry)
    {
        PageType = pageStackEntry.SourcePageType;
        Parameter = pageStackEntry.Parameter;
    }

    /// <summary>页面类型。</summary>
    public Type PageType { get; init; }
    /// <summary>导航参数。</summary>
    public object? Parameter { get; init; }

    /// <summary>解构为页面类型与参数，便于以元组方式使用。</summary>
    /// <param name="PageType">页面类型。</param>
    /// <param name="Parameter">导航参数。</param>
    public void Deconstruct(out Type PageType, out object? Parameter)
    {
        PageType = this.PageType;
        Parameter = this.Parameter;
    }
}