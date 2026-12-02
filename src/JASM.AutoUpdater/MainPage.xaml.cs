using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml.Controls;

namespace JASM.AutoUpdater;

/// <summary>
/// 自动更新器的主页面，承载更新流程的视图模型。
/// </summary>
public sealed partial class MainPage : Page
{
    /// <summary>
    /// 驱动本页面逻辑的视图模型。
    /// </summary>
    public MainPageVM ViewModel { get; }

    /// <summary>
    /// 创建主页面并初始化视图模型。
    /// </summary>
    /// <param name="currentJasmVersion">当前已安装的 JASM 版本号字符串。</param>
    public MainPage(string currentJasmVersion)
    {
        InitializeComponent();

        ViewModel = new MainPageVM(currentJasmVersion, App.LoggerFactory.CreateLogger<MainPageVM>());
    }
}