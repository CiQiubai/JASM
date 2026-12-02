using GIMI_ModManager.WinUI.ViewModels;
using GIMI_ModManager.WinUI.ViewModels.SubVms;
using GIMI_ModManager.WinUI.Views.Controls;
using Microsoft.UI.Xaml.Controls;

namespace GIMI_ModManager.WinUI.Views;

/// <summary>
/// 首次启动/配置页面，用于选择 GIMI 目录、模组目录以及游戏类型。
/// </summary>
public sealed partial class StartupPage : Page
{
    /// <summary>
    /// 由依赖注入容器提供的启动页视图模型。
    /// </summary>
    [Inject]
    public partial StartupViewModel ViewModel { get; }

    /// <summary>
    /// 初始化页面组件。
    /// </summary>
    public StartupPage()
    {
        InitializeComponent();
    }

    /// <summary>
    /// GIMI 目录路径变化时校验新路径。
    /// </summary>
    private void GimiFolder_OnPathChangedEvent(object? sender, FolderSelector.StringEventArgs e)
        => ViewModel.PathToGIMIFolderPicker.Validate(e.Value);


    /// <summary>
    /// 模组目录路径变化时校验新路径。
    /// </summary>
    private void ModsFolder_OnPathChangedEvent(object? sender, FolderSelector.StringEventArgs e)
        => ViewModel.PathToModsFolderPicker.Validate(e.Value);

    /// <summary>
    /// 游戏选择变化时切换到对应的游戏命令。
    /// </summary>
    private async void GameSelector_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // 无新增选中项时（例如清空选择）直接返回，避免访问空索引
        if (e.AddedItems.Count == 0)
            return;
        await ViewModel.SetGameCommand.ExecuteAsync(((GameComboBoxEntryVM)e.AddedItems[0]!).Value.ToString()).ConfigureAwait(false);
    }
}