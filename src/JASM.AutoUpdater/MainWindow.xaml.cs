using WinUIEx;

namespace JASM.AutoUpdater;

/// <summary>
/// 自动更新器的主窗口，基于 WinUIEx 的 WindowEx 提供窗口扩展能力。
/// </summary>
public sealed partial class MainWindow : WindowEx
{
    /// <summary>
    /// 初始化窗口及其 XAML 组件。
    /// </summary>
    public MainWindow()
    {
        InitializeComponent();
    }
}