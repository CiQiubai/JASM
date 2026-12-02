using CommunityToolkit.WinUI;
using GIMI_ModManager.WinUI.Helpers.Xaml;
using GIMI_ModManager.WinUI.Models;
using GIMI_ModManager.WinUI.ViewModels;
using GIMI_ModManager.WinUI.ViewModels.SubVms;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using System.Diagnostics;
using Windows.ApplicationModel.DataTransfer;

namespace GIMI_ModManager.WinUI.Views;

/// <summary>
/// 角色列表页面，展示全部角色并支持搜索、排序、右键菜单以及拖放安装模组。
/// </summary>
public sealed partial class CharactersPage : Page
{
    /// <summary>
    /// 由依赖注入容器提供的日志记录器。
    /// </summary>
    [Inject]
    public partial ILogger<CharactersPage> Logger { get; set; }

    /// <summary>
    /// 由依赖注入容器提供的角色列表视图模型。
    /// </summary>
    [Inject]
    public partial CharactersViewModel ViewModel { get; }

    /// <summary>
    /// 初始化页面组件，并在页面加载后将焦点移到搜索框、绑定进程选择对话框。
    /// </summary>
    public CharactersPage()
    {
        InitializeComponent();
        Loaded += (sender, args) =>
        {
            SearchBox.Focus(FocusState.Keyboard);
            ViewModel.SimpleSelectProcessDialogVM.Dialog = SelectProcessDialog;
        };
        ViewModel.OnScrollToCharacter += ViewModel_OnScrollToCharacter;
    }

    /// <summary>
    /// 响应视图模型的请求，将指定角色的网格项平滑滚动到可视区域中央。
    /// </summary>
    private async void ViewModel_OnScrollToCharacter(object? sender, ScrollToCharacterArgs e)
    {
        var character = e?.Character?.Character;
        if (character == null!)
            return;

        // 等待网格元素完成布局，最多 500 毫秒
        await CharactersGridView.AwaitUiElementLoaded(TimeSpan.FromMilliseconds(500));


        var item = CharactersGridView.Items.FirstOrDefault(x =>
            ((CharacterGridItemModel)x).Character.InternalNameEquals(character));

        if (item is null)
        {
            // 理论上不应发生：视图模型已告知要滚动到的角色却不在列表中
            Debugger.Break();
            return;
        }

        await CharactersGridView.SmoothScrollIntoViewWithItemAsync(item, ScrollItemPlacement.Center, disableAnimation: true,
            scrollIfVisible: false);
    }


    /// <summary>
    /// 仅在用户手动输入时更新自动补全建议，避免程序设置文本时重复触发。
    /// </summary>
    private void AutoSuggestBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
            ViewModel.AutoSuggestBox_TextChanged(sender.Text);
    }


    /// <summary>
    /// 搜索快捷键被触发时将焦点移到搜索框。
    /// </summary>
    private void CharacterSearchKeyShortcut(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        SearchBox.Focus(FocusState.Keyboard);
    }

    /// <summary>
    /// 提交搜索时把选中的建议项交给视图模型处理。
    /// </summary>
    private async void SearchBox_OnQuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        await ViewModel.SuggestionBox_Chosen((CharacterGridItemModel?)args.ChosenSuggestion);
    }

    /// <summary>
    /// 右键菜单弹出前，根据被点击的角色通知视图模型更新上下文菜单。
    /// </summary>
    private void ImageCommandsFlyout_OnOpening(object? sender, object e)
    {
        if (sender is not MenuFlyout menuFlyout)
            return;

        if (menuFlyout.Target.DataContext is not CharacterGridItemModel character)
            return;

        ViewModel.OnRightClickContext(character);
    }

    /// <summary>
    /// 切换缩略图上的“拖放到此处”提示的可见性。
    /// </summary>
    private void SetGridDropHereVisibility(Grid characterThumbnail, Visibility visibility)
    {
        var dropHereIcon = ((FontIcon)characterThumbnail.FindName("DropHereIcon"));
        dropHereIcon.Visibility = visibility;
        var dropHereBorder = ((Border)characterThumbnail.FindName("DropHereBorder"));
        dropHereBorder.Visibility = visibility;
    }

    /// <summary>
    /// 拖入缩略图时接受复制操作并显示放置提示。
    /// </summary>
    private void CharacterThumbnail_OnDragEnter(object sender, DragEventArgs e)
    {
        e.AcceptedOperation = DataPackageOperation.Copy;

        var gridItem = ((Grid)sender);
        SetGridDropHereVisibility(gridItem, Visibility.Visible);
    }

    /// <summary>
    /// 拖离缩略图时隐藏放置提示。
    /// </summary>
    private void CharacterThumbnail_OnDragLeave(object sender, DragEventArgs e)
    {
        var gridItem = ((Grid)sender);
        SetGridDropHereVisibility(gridItem, Visibility.Collapsed);
    }

    /// <summary>
    /// 在角色缩略图上放下内容时，区分网页链接与本地文件/文件夹并分别交给视图模型处理。
    /// </summary>
    private async void CharacterThumbnail_OnDrop(object sender, DragEventArgs e)
    {
        if (((Grid)sender).DataContext is CharacterGridItemModel characterGridItem)
        {
            // 只有同时包含文本与 URL 格式时才按网页链接处理
            var urlFormats = new[] { "Text", "UniformResourceLocatorW", "UniformResourceLocator" };
            if (urlFormats.All(format => e.DataView.Contains(format)))
            {
                try
                {
                    var uri = await e.DataView.GetWebLinkAsync();
                    await ViewModel.ModUrlDroppedOnCharacterAsync(characterGridItem, uri);
                }
                catch (Exception)
                {
                    // 数据视图不提供有效链接时忽略，保持拖放操作不中断
                    // ignored
                }
            }
            else
                await ViewModel.ModDroppedOnCharacterAsync(characterGridItem, await e.DataView.GetStorageItemsAsync());
        }

        var gridItem = ((Grid)sender);
        SetGridDropHereVisibility(gridItem, Visibility.Collapsed);
    }

    /// <summary>
    /// 拖入拖放区域时接受复制操作并记录日志。
    /// </summary>
    private void DragAndDropArea_OnDragEnter(object sender, DragEventArgs e)
    {
        e.AcceptedOperation = DataPackageOperation.Copy;
        Logger.LogInformation("DragEnter_DragAndDropArea_OnDragEnter");
    }

    /// <summary>
    /// 在拖放区域放下内容时记录日志（实际处理由子控件完成）。
    /// </summary>
    private void DragAndDropArea_OnDrop(object sender, DragEventArgs e)
    {
        Logger.LogInformation("Drop_DragAndDropArea_OnDrop");
    }

    /// <summary>
    /// 停靠面板元素图标加载失败时记录错误日志。
    /// </summary>
    private void BitmapImage_OnImageFailed(object sender, ExceptionRoutedEventArgs e)
    {
        Logger.LogError("Failed to load dock panel element icon. Reason: {e}", e.ErrorMessage);
    }

    /// <summary>
    /// 元素图标选择变化时，将新增与移除的元素同步给停靠面板视图模型。
    /// </summary>
    private void Selector_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ViewModel.DockPanelVM.ElementSelectionChanged(e.AddedItems.OfType<ElementIcon>(),
            e.RemovedItems.OfType<ElementIcon>());
    }

    /// <summary>
    /// 排序方式下拉框变化时执行排序命令。
    /// </summary>
    private void SortingComboBox_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ViewModel.SortByCommand.Execute(e.AddedItems.OfType<CharactersViewModel.GridItemSortingMethod>());
    }
}