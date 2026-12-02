using CommunityToolkit.WinUI;
using GIMI_ModManager.WinUI.Contracts.Services;
using GIMI_ModManager.WinUI.Models.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Graphics.Display;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace GIMI_ModManager.WinUI.Services.AppManagement;

/// <summary>
/// 窗口管理服务：跟踪应用创建的所有窗口，统一提供显示、缩放、关闭与对话框展示能力。
/// </summary>
public class WindowManagerService : IWindowManagerService
{
    private readonly ILanguageLocalizer _localizer;
    private readonly ILogger<WindowManagerService> _logger;
    private readonly IThemeSelectorService _themeSelectorService;
    private readonly List<Tuple<WindowEx, object>> _windows = new();
    // 记录当前已打开对话框的窗口，用于阻止同一窗口重复弹出对话框
    private readonly List<WindowEx> _windowDialogOpen = new();

    private Lock _windowLock = new();

    /// <summary>当前所有已托管的窗口。</summary>
    public IReadOnlyCollection<WindowEx> Windows => _windows.Select(x => x.Item1).ToArray().AsReadOnly();

    /// <summary>应用主窗口。</summary>
    public WindowEx MainWindow { get; }

    private void AddWindow(WindowEx window, object? identifier = null)
    {
        lock (_windowLock)
        {
            window.Closed += (_, _) => { RemoveWindow(window); };
            _windows.Add(new Tuple<WindowEx, object>(window, identifier ?? window));
        }
    }

    private void RemoveWindow(WindowEx window)
    {
        lock (_windowLock)
        {
            _windows.RemoveAll(x =>
            {
                if (!x.Item1.Equals(window))
                    return false;

                DisposeWindow(window);
                return true;
            });
        }
    }

    /// <summary>创建窗口管理服务。</summary>
    /// <param name="themeSelectorService">用于为新对话框应用当前主题的服务。</param>
    /// <param name="mainWindow">由组合根创建并注册的应用主窗口。</param>
    /// <param name="localizer">语言本地化器。</param>
    /// <param name="logger">日志记录器。</param>
    public WindowManagerService(IThemeSelectorService themeSelectorService, MainWindow mainWindow,
        ILanguageLocalizer localizer, ILogger<WindowManagerService> logger)
    {
        _themeSelectorService = themeSelectorService;
        MainWindow = mainWindow;
        _localizer = localizer;
        _logger = logger;
    }

    /// <summary>显示已托管的窗口。</summary>
    public void ShowWindow(WindowEx window)
    {
        GetWindow(window).Show();
    }


    /// <summary>将窗口调整为指定像素尺寸。</summary>
    public void ResizeWindow(WindowEx window, int width, int height)
    {
        var windowToResize = window;
        windowToResize.Width = width;
        windowToResize.Height = height;
    }

    /// <summary>使用保存的尺寸设置调整窗口大小。</summary>
    public void ResizeWindow(WindowEx window, ScreenSizeSettings newSize)
    {
        ResizeWindow(window, newSize.Width, newSize.Height);
    }


    /// <summary>按主显示器分辨率的百分比调整窗口大小。</summary>
    /// <param name="window">目标窗口。</param>
    /// <param name="widthPercent">宽度百分比。</param>
    /// <param name="heightPercent">高度百分比。</param>
    public void ResizeWindowPercent(WindowEx window, int widthPercent, int heightPercent)
    {
        var windowId =
            Win32Interop.GetWindowIdFromWindow(WinRT.Interop.WindowNative.GetWindowHandle(window));
        var info = DisplayInformation.CreateForWindowId(windowId);
        var display = WindowsDisplayAPI.Display.GetDisplays().FirstOrDefault(d => d.IsGDIPrimary)?.CurrentSetting;
        if (display is null)
        {
            _logger.LogError("Could not get display information.");
            return;
        }

        var rawHeight = display.Resolution.Height;
        var rawWidth = display.Resolution.Width;
        var height = rawHeight * heightPercent / 100;
        var width = rawWidth * widthPercent / 100;
        ResizeWindow(window, width, height);
    }

    /// <summary>关闭指定窗口；失败时仅记录日志。</summary>
    public void CloseWindow(WindowEx window)
    {
        try
        {
            GetWindow(window).Close();
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Could not close window.");
        }
    }


    /// <summary>创建并托管一个新窗口，内容为指定 UI 元素。</summary>
    /// <param name="windowContent">窗口内容。</param>
    /// <param name="activate">是否在创建后激活窗口。</param>
    /// <returns>创建的窗口。</returns>
    public WindowEx CreateWindow(UIElement windowContent, bool activate = true)
    {
        var window = new WindowEx();
        AddWindow(window);
        window.Content = windowContent;
        if (activate)
            window.Activate();
        return window;
    }

    /// <summary>托管并显示一个已存在的窗口。</summary>
    /// <param name="window">要显示的窗口。</param>
    /// <param name="identifier">窗口标识，用于后续查找。</param>
    /// <param name="activate">是否在显示后置于最前。</param>
    public void CreateWindow(WindowEx window, object? identifier, bool activate = true)
    {
        AddWindow(window, identifier);
        window.Show();
        if (activate)
        {
            window.BringToFront();
        }
    }

    /// <summary>根据标识查找已托管的窗口。</summary>
    /// <returns>匹配的窗口；未找到时返回 <see langword="null"/>。</returns>
    public WindowEx? GetWindow(object identifier)
    {
        return _windows.Find(x => x.Item2.Equals(identifier))?.Item1;
    }


    /// <summary>在指定窗口（默认为主窗口）中异步展示对话框。</summary>
    /// <param name="dialog">要展示的对话框。</param>
    /// <param name="window">宿主窗口；为空时使用主窗口。</param>
    /// <returns>对话框的关闭结果。</returns>
    public async Task<ContentDialogResult> ShowDialogAsync(ContentDialog dialog, WindowEx? window = null)
    {
        var currentWindow = window is not null ? GetWindow(window) : MainWindow;

        if (_windowDialogOpen.Contains(currentWindow))
            throw new InvalidOperationException("Window already has a dialog open.");


        _windowDialogOpen.Add(currentWindow);
        var result = ContentDialogResult.None;
        try
        {
            dialog.XamlRoot = currentWindow.Content.XamlRoot;
            dialog.RequestedTheme = _themeSelectorService.Theme;
            result = await dialog.ShowAsync();
        }
        finally
        {
            _windowDialogOpen.Remove(currentWindow);
        }

        return result;
    }


    /// <summary>以接近全屏的对话框形式展示内容，并自动适配窗口尺寸。</summary>
    /// <param name="content">对话框内容。</param>
    /// <param name="xamlRoot">内容所属的 XamlRoot。</param>
    /// <param name="window">宿主窗口。</param>
    /// <returns>对话框的关闭结果。</returns>
    public async Task<ContentDialogResult> ShowFullScreenDialogAsync(FrameworkElement content, XamlRoot xamlRoot,
        WindowEx window)
    {
        if (_windowDialogOpen.Contains(window))
            throw new InvalidOperationException("Window already has a dialog open.");


        _windowDialogOpen.Add(window);

        // 灵感来源：https://github.com/marticliment/UniGetUI/blob/f32c264600f2f105867b7117c142c493557ba436/src/UniGetUI/Interface/MainView.xaml.cs#L490

        var dialog = new ContentDialog
        {
            Content = content,
            XamlRoot = xamlRoot,
            RequestedTheme = _themeSelectorService.Theme,
            Resources =
            {
                ["ContentDialogMaxWidth"] = 8000,
                ["ContentDialogMaxHeight"] = 4000
            },
            CloseButtonText = _localizer.GetLocalizedStringOrDefault("/Dialogs/Close", "Close")
        };

        // 对话框尺寸变化时，按窗口尺寸减去边距重新计算内容的最小/最大尺寸
        dialog.SizeChanged += (s, e) =>
        {
            const int margin = 300;
            content.MinWidth = window.Width - margin;
            content.MinHeight = window.Height - margin;
            content.MaxWidth = window.Width - margin;
            content.MaxHeight = window.Height - margin;
        };

        if (content is IDisposable element)
        {
            dialog.Closed += (_, _) => window.DispatcherQueue.TryEnqueue(() => element.Dispose());
        }

        if (content is IClosableElement closable)
        {
            closable.CloseRequested += (_, _) => window.DispatcherQueue.TryEnqueue(() => dialog.Hide());
        }

        return await window.DispatcherQueue.EnqueueAsync(async () =>
        {
            try
            {
                var result = await dialog.ShowAsync();
                dialog.Content = null;
                return result;
            }
            finally
            {
                _windowDialogOpen.Remove(window);
            }
        }).ConfigureAwait(false);
    }


    /// <summary>关闭所有已托管的窗口，并在关闭前释放其资源。</summary>
    public Task CloseWindowsAsync()
    {
        var task = new TaskCompletionSource();
        lock (_windowLock)
        {
            var window = new List<WindowEx>(_windows.Select(tup => tup.Item1)).ToArray();

            foreach (var windowEx in window)
                try
                {
                    DisposeWindow(windowEx);
                    windowEx.Close();
                    _windows.RemoveAll(x => x.Item1.Equals(windowEx));
                }
                catch (Exception e)
                {
                    _logger.LogError(e, "Could not close window.");
                }
        }

        task.TrySetResult();
        return task.Task;
    }

    private WindowEx GetWindow(WindowEx window)
    {
        lock (_windowLock)
        {
            return _windows.Find(x => x.Item1.Equals(window))?.Item1 ??
                   throw new ArgumentException("Window not found.", nameof(window));
        }
    }

    private void DisposeWindow(WindowEx window)
    {
        lock (_windowLock)
        {
            if (window.Content is IDisposable disposable)
                disposable.Dispose();
            if (window is IDisposable disposableWindow)
                disposableWindow.Dispose();
        }
    }
}

/// <summary>窗口管理服务接口。</summary>
public interface IWindowManagerService
{
    /// <summary>应用主窗口。</summary>
    public WindowEx MainWindow { get; }
    /// <summary>当前所有已托管的窗口。</summary>
    public IReadOnlyCollection<WindowEx> Windows { get; }
    /// <summary>显示窗口。</summary>
    void ShowWindow(WindowEx window);
    /// <summary>按像素尺寸调整窗口大小。</summary>
    void ResizeWindow(WindowEx window, int width, int height);
    /// <summary>按保存的尺寸设置调整窗口大小。</summary>
    void ResizeWindow(WindowEx window, ScreenSizeSettings newSize);
    /// <summary>按屏幕百分比调整窗口大小。</summary>
    void ResizeWindowPercent(WindowEx window, int widthPercent, int heightPercent);
    /// <summary>关闭窗口。</summary>
    void CloseWindow(WindowEx window);
    /// <summary>创建并托管新窗口。</summary>
    WindowEx CreateWindow(UIElement windowContent, bool activate = true);
    /// <summary>托管并显示已有窗口。</summary>
    void CreateWindow(WindowEx window, object? identifier, bool activate = true);
    /// <summary>根据标识查找窗口。</summary>
    WindowEx? GetWindow(object identifier);
    /// <summary>展示对话框。</summary>
    Task<ContentDialogResult> ShowDialogAsync(ContentDialog dialog, WindowEx? window = null);

    /// <summary>以接近全屏的对话框形式展示内容。</summary>
    Task<ContentDialogResult> ShowFullScreenDialogAsync(FrameworkElement content, XamlRoot xamlRoot,
        WindowEx window);

    /// <summary>关闭所有托管的窗口。</summary>
    Task CloseWindowsAsync();
}

/// <summary>可请求关闭的元素（例如全屏对话框内的页面）。</summary>
public interface IClosableElement
{
    /// <summary>当元素请求关闭时触发。</summary>
    public event EventHandler? CloseRequested;
}