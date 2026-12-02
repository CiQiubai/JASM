using GIMI_ModManager.Core.Services;
using GIMI_ModManager.WinUI.Helpers;
using Microsoft.UI.Xaml;
using Windows.UI.ViewManagement;

namespace GIMI_ModManager.WinUI;

/// <summary>
/// 应用主窗口外壳，负责设置窗口图标、标题以及跟随系统主题更新标题栏按钮颜色。
/// </summary>
public sealed partial class MainWindow : WindowEx
{
    private readonly Microsoft.UI.Dispatching.DispatcherQueue _dispatcherQueue;

    private readonly UISettings _settings;

    /// <summary>
    /// 初始化窗口：加载 XAML 组件、设置图标与本地化标题，并订阅系统颜色变化事件。
    /// </summary>
    public MainWindow()
    {
        InitializeComponent();

        AppWindow.SetIcon(Path.Combine(AppPathProvider.Default.AssetsDirectory, "WindowIcon.ico"));
        Content = null;
        Title = "AppDisplayName".GetLocalized();

        // 主题切换相关代码参考 https://github.com/microsoft/WinUI-Gallery/pull/1239
        _dispatcherQueue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        _settings = new UISettings();
        _settings.ColorValuesChanged += Settings_ColorValuesChanged; // 此处无法使用 FrameworkElement.ActualThemeChanged 事件
    }

    // 应用运行期间系统主题变化时，用于正确更新标题栏按钮颜色
    private void Settings_ColorValuesChanged(UISettings sender, object args)
    {
        // 该回调在非 UI 线程触发，因此需要调度回应用线程
        _dispatcherQueue.TryEnqueue(() =>
        {
            // 窗口内容尚未挂载时退回默认主题，由 UpdateTitleBar 按系统背景色推断
            var theme = (Content as FrameworkElement)?.ActualTheme ?? ElementTheme.Default;
            TitleBarHelper.ApplySystemThemeToCaptionButtons(this, theme);
        });
    }
}