using JASM.ModManager.WinUI.ViewModels.SettingsViewModels;
using Microsoft.UI.Xaml.Controls;

// 要详细了解 WinUI、WinUI 项目结构以及我们的项目模板，
// 请参见：http://aka.ms/winui-project-info.

namespace JASM.ModManager.WinUI.Views.Settings;

/// <summary>
/// 命令设置页面，用于管理用户自定义命令。
/// </summary>
public sealed partial class CommandsSettingsPage : Page
{
    /// <summary>
    /// 由依赖注入容器提供的命令设置视图模型。
    /// </summary>
    [Inject]
    public partial CommandsSettingsViewModel ViewModel { get; }

    /// <summary>
    /// 初始化页面组件。
    /// </summary>
    public CommandsSettingsPage()
    {
        this.InitializeComponent();
    }
}