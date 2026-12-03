// 要详细了解 WinUI、WinUI 项目结构以及我们的项目模板，
// 请参见：http://aka.ms/winui-project-info.

using JASM.ModManager.WinUI.Contracts.Services;
using JASM.ModManager.WinUI.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.Web.WebView2.Core;

namespace JASM.ModManager.WinUI.Views;

/// <summary>
/// 模组更新提示窗口，内嵌 WebView2 展示模组的 GameBanana 更新页面。
/// </summary>
public sealed partial class ModUpdateAvailableWindow : WindowEx
{
    /// <summary>
    /// 模组更新视图模型。
    /// </summary>
    public ModUpdateVM ViewModel { get; }

    /// <summary>
    /// 由依赖注入容器提供的主题选择服务。
    /// </summary>
    [Inject]
    public partial IThemeSelectorService ThemeSelectorService { get; }

    /// <summary>
    /// 当前系统是否具备可用的 WebView2 运行时。
    /// </summary>
    public bool WebViewIsAvailable { get; set; } = false;


    // 窗口关闭时用于取消正在进行的异步操作
    private CancellationTokenSource? _cts;

    /// <summary>
    /// 初始化窗口，创建视图模型、应用当前主题并尝试初始化 WebView。
    /// </summary>
    /// <param name="notificationId">对应的通知标识，用于定位要展示的更新。</param>
    public ModUpdateAvailableWindow(Guid notificationId)
    {
        _cts = new CancellationTokenSource();

        ViewModel = new ModUpdateVM(notificationId, this, _cts.Token);
        InitializeComponent();

        if (Content is FrameworkElement rootElement)
        {
            rootElement.RequestedTheme = ThemeSelectorService.Theme;
        }

        // 关闭窗口时取消并释放取消令牌，避免后台任务继续运行
        Closed += (_, _) =>
        {
            if (_cts is null)
                return;
            var cts = _cts;
            _cts = null;
            cts?.Cancel();
            cts?.Dispose();
        };

        InitWebView();
    }

    /// <summary>
    /// 检测 WebView2 运行时并在可用时初始化浏览器控件、同步主题。
    /// </summary>
    private void InitWebView()
    {
        // 缺少 WebView2 运行时会抛出异常，此时直接返回并保持控件隐藏
        try
        {
            CoreWebView2Environment.GetAvailableBrowserVersionString();
        }
        catch (Exception)
        {
            return;
        }

        WebViewIsAvailable = true;
        ModPageBrowser.Visibility = Visibility.Visible;

        ModPageBrowser.Loading += async (_, _) =>
        {
            await ModPageBrowser.EnsureCoreWebView2Async();
            ModPageBrowser.CoreWebView2.NavigationCompleted += async (_, _) =>
            {
                ModPageLoadingRing.IsActive = false;
                ViewModel.IsOpenDownloadButtonEnabled = true;

                // 以下脚本会自动展开作者信息侧栏，但它会遮挡更新日期，故已禁用。
                // TODO: 调整 CSS，使其不再遮挡更新日期后再启用。
                //if (!_isFirstTimeNavigation) return;

                //_isFirstTimeNavigation = false;
                //await Task.Delay(1000);
                //var script = "document.getElementById('HiddenColumnToggleButton').click();";
                //await ModPageBrowser.CoreWebView2.ExecuteScriptAsync(script);
            };
            ModPageBrowser.CoreWebView2.NavigationStarting += (_, _) => ModPageLoadingRing.IsActive = true;
            // 将应用主题同步到网页配色方案
            var theme = ThemeSelectorService.Theme;
            var webTheme = CoreWebView2PreferredColorScheme.Auto;
            switch (theme)
            {
                case ElementTheme.Light:
                    webTheme = CoreWebView2PreferredColorScheme.Light;
                    break;
                case ElementTheme.Dark:
                    webTheme = CoreWebView2PreferredColorScheme.Dark;
                    break;
                case ElementTheme.Default:
                    break;
            }

            ModPageBrowser.CoreWebView2.Profile.PreferredColorScheme = webTheme;
        };
    }

    /// <summary>
    /// 切换 WebView2 内置下载面板的打开/关闭状态。
    /// </summary>
    private async void ButtonBase_OnClick(object sender, RoutedEventArgs e)
    {
        if (!WebViewIsAvailable)
            return;
        await ModPageBrowser.EnsureCoreWebView2Async();

        if (ModPageBrowser.CoreWebView2.IsDefaultDownloadDialogOpen)
            ModPageBrowser.CoreWebView2.CloseDefaultDownloadDialog();
        else
            ModPageBrowser.CoreWebView2.OpenDefaultDownloadDialog();
    }
}