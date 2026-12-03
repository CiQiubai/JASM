using CommunityToolkit.WinUI.Animations;
using JASM.ModManager.WinUI.Contracts.Services;
using JASM.ModManager.WinUI.Contracts.ViewModels;
using JASM.ModManager.WinUI.Helpers;
using JASM.ModManager.WinUI.Models.Settings;
using JASM.ModManager.WinUI.Services.AppManagement;
using JASM.ModManager.WinUI.ViewModels.CharacterDetailsViewModels;
using JASM.ModManager.WinUI.ViewModels.CharacterGalleryViewModels;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.Extensions.Logging;
using System.Diagnostics.CodeAnalysis;

namespace JASM.ModManager.WinUI.Services;

// 有关页面之间导航的更多信息，请参见
// https://github.com/microsoft/TemplateStudio/blob/main/docs/WinUI/navigation.md
/// <summary>
/// 页面导航服务：封装 <see cref="Frame"/> 的前进/后退与页面跳转，并维护自定义导航历史。
/// </summary>
public class NavigationService : INavigationService
{
    private readonly ILocalSettingsService _localSettingsService;
    private readonly IPageService _pageService;
    private readonly IWindowManagerService _windowManagerService;
    private readonly ILogger<NavigationService> _logger;
    private object? _lastParameterUsed;
    private Frame? _frame;
    private readonly List<NavigationHistoryItem> _navigationHistory = new();

    /// <summary>页面导航完成后触发。</summary>
    public event NavigatedEventHandler? Navigated;

    /// <summary>当前用于导航的 <see cref="Frame"/>；首次访问时从主窗口内容中获取。</summary>
    public Frame? Frame
    {
        get
        {
            if (_frame == null)
            {
                _frame = _windowManagerService.MainWindow.Content as Frame;
                RegisterFrameEvents();
            }

            return _frame;
        }

        set
        {
            UnregisterFrameEvents();
            _frame = value;
            RegisterFrameEvents();
        }
    }

    /// <summary>当前是否可以后退。</summary>
    [MemberNotNullWhen(true, nameof(Frame), nameof(_frame))]
    public bool CanGoBack => Frame != null && Frame.CanGoBack;

    /// <summary>当前是否可以前进。</summary>
    [MemberNotNullWhen(true, nameof(Frame), nameof(_frame))]
    public bool CanGoForward => Frame != null && Frame.CanGoForward;

    /// <summary>创建导航服务。</summary>
    /// <param name="pageService">用于将页面键解析为页面类型的服务。</param>
    /// <param name="localSettingsService">本地设置服务，用于读取导航相关配置。</param>
    /// <param name="windowManagerService">窗口管理服务，首次访问时从中获取主窗口内容里的 <see cref="Frame"/>。</param>
    public NavigationService(IPageService pageService, ILocalSettingsService localSettingsService,
        IWindowManagerService windowManagerService, ILogger<NavigationService> logger)
    {
        _pageService = pageService;
        _localSettingsService = localSettingsService;
        _windowManagerService = windowManagerService;
        _logger = logger;
    }

    // 以 fire-and-forget 方式启动 ViewModel 的异步导航初始化，并保证异常不会丢失。
    private void StartNavigatedTo(INavigationAware navigationAware, object? parameter) =>
        _ = AwaitNavigatedToAsync(navigationAware, parameter);

    private async Task AwaitNavigatedToAsync(INavigationAware navigationAware, object? parameter)
    {
        try
        {
            await navigationAware.OnNavigatedToAsync(parameter!).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to initialize view model {ViewModel} on navigation",
                navigationAware.GetType().Name);
        }
    }

    private void RegisterFrameEvents()
    {
        if (_frame != null)
        {
            _frame.Navigated += OnNavigated;
        }
    }

    private void UnregisterFrameEvents()
    {
        if (_frame != null)
        {
            _frame.Navigated -= OnNavigated;
        }
    }


    /// <summary>前进到下一页；同时通知离开的页面视图模型。</summary>
    /// <returns>是否成功前进。</returns>
    public bool GoForward()
    {
        if (CanGoForward)
        {
            var vmBeforeNavigation = _frame.GetPageViewModel();
            var pageStackEntry = _frame.ForwardStack.Last();
            _frame.GoForward();
            if (vmBeforeNavigation is INavigationAware navigationAware)
            {
                navigationAware.OnNavigatedFrom();
            }

            _navigationHistory.Add(new NavigationHistoryItem(pageStackEntry));
            return true;
        }

        return false;
    }

    /// <summary>后退到上一页；同时通知离开的页面视图模型。</summary>
    /// <returns>是否成功后退。</returns>
    public bool GoBack()
    {
        if (CanGoBack)
        {
            var vmBeforeNavigation = _frame.GetPageViewModel();
            var pageStackEntry = _frame.BackStack.Last();
            _frame.GoBack();
            if (vmBeforeNavigation is INavigationAware navigationAware)
            {
                navigationAware.OnNavigatedFrom();
            }

            _navigationHistory.Add(new NavigationHistoryItem(pageStackEntry));
            return true;
        }

        return false;
    }

    /// <summary>导航到指定页面。</summary>
    /// <param name="pageKey">页面注册键。</param>
    /// <param name="parameter">传递给页面的导航参数。</param>
    /// <param name="clearNavigation">是否在导航后清空后退栈。</param>
    /// <param name="transitionInfo">页面切换动画；为空时使用默认动画。</param>
    /// <returns>是否实际执行了导航。</returns>
    public bool NavigateTo(string pageKey, object? parameter = null, bool clearNavigation = false,
        NavigationTransitionInfo? transitionInfo = null)
    {
        var pageType = _pageService.GetPageType(pageKey);

        // 目标页与当前页相同且参数未变化时跳过导航，避免无意义的重复刷新
        if (_frame != null && (_frame.Content?.GetType() != pageType ||
                               (parameter != null && !parameter.Equals(_lastParameterUsed))))
        {
            _frame.Tag = clearNavigation;
            var vmBeforeNavigation = _frame.GetPageViewModel();
            var navigated = transitionInfo is null
                ? _frame.Navigate(pageType, parameter)
                : _frame.Navigate(pageType, parameter, transitionInfo);

            if (navigated)
            {
                _lastParameterUsed = parameter;
                if (vmBeforeNavigation is INavigationAware navigationAware)
                {
                    navigationAware.OnNavigatedFrom();
                }
            }

            _navigationHistory.Add(new NavigationHistoryItem(pageType, parameter));

            return navigated;
        }

        return false;
    }


    /// <summary>根据用户设置导航到角色详情页或角色图库页。</summary>
    /// <param name="internalName">角色的内部名称。</param>
    /// <param name="clearNavigation">是否在导航后清空后退栈。</param>
    /// <returns>是否实际执行了导航。</returns>
    public bool NavigateToCharacterDetails(string internalName, bool clearNavigation = false)
    {
        var settings = _localSettingsService.ReadSetting<CharacterDetailsSettings>(CharacterDetailsSettings.Key, SettingScope.App);

        if (settings?.GalleryView == true)
        {
            return NavigateTo(typeof(CharacterGalleryViewModel).FullName!, internalName, clearNavigation: clearNavigation);
        }

        var pageKey = typeof(CharacterDetailsViewModel).FullName;

        return NavigateTo(pageKey!, internalName, clearNavigation);
    }

    private void OnNavigated(object sender, NavigationEventArgs e)
    {
        if (sender is Frame frame)
        {
            var clearNavigation = (bool)frame.Tag;

            if (clearNavigation)
            {
                frame.BackStack.Clear();
            }

            // 限制后退栈与自定义导航历史的长度，避免长时间使用后内存持续增长
            const int maxBackStackEntries = 6;
            if (frame.BackStackDepth > maxBackStackEntries)
            {
                for (int i = 0; i < maxBackStackEntries - 1; i++)
                {
                    frame.BackStack.RemoveAt(0);
                    //GC.Collect();
                }
            }

            if (_navigationHistory.Count > maxBackStackEntries)
            {
                _navigationHistory.RemoveRange(0, maxBackStackEntries - 1);
            }

            if (frame.GetPageViewModel() is INavigationAware navigationAware)
            {
                // Frame.Navigated 是同步事件，无法等待异步初始化；
                // 这里显式丢弃 Task 但把异常收敛到日志，避免 async void 把异常抛到 UI 线程导致进程退出。
                StartNavigatedTo(navigationAware, e.Parameter);
            }

            Navigated?.Invoke(sender, e);
        }
    }

    /// <summary>为下一次连接动画设置列表数据项。</summary>
    /// <param name="item">要关联的数据项。</param>
    public void SetListDataItemForNextConnectedAnimation(object item)
    {
        if (item != null!) // 试图修复参数为 null 的异常
            Frame?.SetListDataItemForNextConnectedAnimation(item);
    }

    /// <summary>从后退栈中移除指定数量的条目。</summary>
    /// <param name="amountToClear">要移除的数量；为 -1 时清空整个后退栈。</param>
    /// <param name="clearFromMostRecent">为 <see langword="true"/> 时从最近的条目开始移除，否则从最旧的条目开始。</param>
    public void ClearBackStack(int amountToClear = -1, bool clearFromMostRecent = true)
    {
        if (Frame == null)
            return;


        if (amountToClear == -1)
        {
            amountToClear = Frame.BackStack.Count;
        }


        if (clearFromMostRecent)
        {
            for (int i = 0; i < amountToClear; i++)
            {
                Frame.BackStack.RemoveAt(Frame.BackStack.Count - 1);
            }
        }
        else
        {
            for (int i = 0; i < amountToClear; i++)
            {
                Frame.BackStack.RemoveAt(0);
            }
        }
    }

    // 从 Frame 获取 BackStackItems

    /// <summary>获取当前 Frame 的后退栈条目。</summary>
    public ICollection<PageStackEntry> GetBackStackItems() => Frame?.BackStack ?? Array.Empty<PageStackEntry>();
    /// <summary>获取本服务记录的自定义导航历史快照。</summary>
    public IReadOnlyCollection<NavigationHistoryItem> GetNavigationHistory() => _navigationHistory.ToArray();
}