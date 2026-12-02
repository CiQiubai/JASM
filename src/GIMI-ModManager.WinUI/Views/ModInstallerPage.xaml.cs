using GIMI_ModManager.Core.Contracts.Entities;
using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.WinUI.Models;
using GIMI_ModManager.WinUI.Services.ModHandling;
using GIMI_ModManager.WinUI.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Storage;
using Windows.System;

namespace GIMI_ModManager.WinUI.Views;

/// <summary>
/// 模组安装页面，展示待安装模组的文件结构并提供安装选项。
/// </summary>
public sealed partial class ModInstallerPage : Page, IDisposable
{
    /// <summary>
    /// 视图模型请求关闭安装窗口时触发。
    /// </summary>
    public event EventHandler<CloseRequestedArgs>? CloseRequested;

    /// <summary>
    /// 由依赖注入容器提供的模组安装视图模型。
    /// </summary>
    [Inject]
    public partial ModInstallerVM ViewModel { get; }

    /// <summary>
    /// 初始化页面并订阅视图模型事件，在加载阶段异步开始安装流程。
    /// </summary>
    /// <param name="characterModList">模组要安装到的角色模组列表。</param>
    /// <param name="modToInstall">待安装的模组文件夹。</param>
    /// <param name="inGameSkin">可选，关联的游戏内皮肤。</param>
    /// <param name="options">可选，安装选项。</param>
    public ModInstallerPage(ICharacterModList characterModList, DirectoryInfo modToInstall,
        ICharacterSkin? inGameSkin = null, InstallOptions? options = null)
    {
        InitializeComponent();
        ViewModel.DuplicateModDialog += OnDuplicateModFound;
        // 安装结束后禁用页面，防止重复操作
        ViewModel.InstallerFinished += (_, _) => { DispatcherQueue.TryEnqueue(() => { IsEnabled = false; }); };
        Loading += (_, _) =>
        {
            _ = ViewModel.InitializeAsync(characterModList, modToInstall, DispatcherQueue, inGameSkin, options);
        };

        ViewModel.CloseRequested += (_, e) => { CloseRequested?.Invoke(this, e); };
    }

    /// <summary>
    /// 发现重复模组时弹出确认对话框。
    /// </summary>
    private async void OnDuplicateModFound(object? sender, EventArgs e)
    {
        await DuplicateModDialog.ShowAsync();
    }


    /// <summary>
    /// 双击根文件夹节点时在资源管理器中打开该目录。
    /// </summary>
    private async void RootFolder_DoubleClicked(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (sender is not TreeViewItem treeView)
            return;
        if (treeView.DataContext is not RootFolder rootFolder)
            return;
        // 目录可能已被移动或删除，先确认存在
        if (!Directory.Exists(rootFolder.Path))
            return;

        await Launcher.LaunchFolderAsync(await StorageFolder.GetFolderFromPathAsync(rootFolder.Path));
    }

    /// <summary>
    /// 树节点加载后根据节点类型（文件夹/文件）绑定对应的右键菜单。
    /// </summary>
    private void FrameworkElement_OnLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not TreeViewItem treeView)
            return;
        if (treeView.DataContext is not FileSystemItem fileSystemItem)
            return;

        if (fileSystemItem.IsFolder)
            treeView.ContextFlyout = FolderFlyout;
        else if (fileSystemItem.IsFile)
            treeView.ContextFlyout = FileFlyout;
        else
            treeView.ContextFlyout = null;
    }

    /// <summary>
    /// 双击文件系统项时，仅对文件夹在资源管理器中打开。
    /// </summary>
    private async void FileSystemItem_DoubleClicked(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (sender is not Grid grid)
            return;
        if (grid.DataContext is not FileSystemItem fileSystemItem || fileSystemItem.IsFile)
            return;
        // 目录可能已被移动或删除，先确认存在
        if (!Directory.Exists(fileSystemItem.Path))
            return;

        await Launcher.LaunchFolderAsync(await StorageFolder.GetFolderFromPathAsync(fileSystemItem.Path));
    }

    /// <summary>
    /// 在模组地址输入框中按回车时提交去除首尾空白的地址。
    /// </summary>
    private void UrlTextBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            if (sender is not TextBox textBox)
                return;
            ViewModel.ModUrl = textBox.Text.Trim();
        }
    }

    /// <summary>
    /// 释放页面时一并释放视图模型持有的资源。
    /// </summary>
    public void Dispose()
    {
        ViewModel.Dispose();
    }
}

/// <summary>
/// 为安装页文件树选择数据模板：根文件夹节点使用专用模板，其余节点使用文件系统项模板。
/// </summary>
class ExplorerItemTemplateSelector : DataTemplateSelector
{
    /// <summary>
    /// 根文件夹节点模板。
    /// </summary>
    public DataTemplate RootFolderTemplate { get; set; } = null!;

    /// <summary>
    /// 普通文件/文件夹节点模板。
    /// </summary>
    public DataTemplate FileSystemItem { get; set; } = null!;

    /// <summary>
    /// 根据数据项类型选择模板，未知类型直接抛出异常。
    /// </summary>
    protected override DataTemplate SelectTemplateCore(object item)
    {
        return item switch
        {
            RootFolder => RootFolderTemplate,
            ViewModels.FileSystemItem => FileSystemItem,
            _ => throw new ArgumentOutOfRangeException(nameof(item))
        };
    }
}