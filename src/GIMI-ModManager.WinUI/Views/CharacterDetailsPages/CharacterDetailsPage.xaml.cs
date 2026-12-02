using CommunityToolkit.WinUI.Animations;
using GIMI_ModManager.WinUI.Contracts.Services;
using GIMI_ModManager.WinUI.Helpers.Xaml;
using GIMI_ModManager.WinUI.ViewModels.CharacterDetailsViewModels;
using GIMI_ModManager.WinUI.ViewModels.CharacterDetailsViewModels.SubViewModels;
using Microsoft.Extensions.Logging;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using System.Runtime.InteropServices;
using Windows.ApplicationModel.DataTransfer;

namespace GIMI_ModManager.WinUI.Views.CharacterDetailsPages;

/// <summary>
/// 角色详情页面，展示单个角色的信息、皮肤以及其模组列表，并支持拖放安装模组。
/// </summary>
public sealed partial class CharacterDetailsPage : Page
{
    [Inject]
    public partial ILanguageLocalizer Localizer { get; set; }

    /// <summary>
    /// 由依赖注入容器提供的日志记录器。
    /// </summary>
    [Inject]
    public partial ILogger<CharacterDetailsPage> Logger { get; }

    /// <summary>
    /// 由依赖注入容器提供的角色详情视图模型。
    /// </summary>
    [Inject]
    public partial CharacterDetailsViewModel ViewModel { get; }

    /// <summary>
    /// 由依赖注入容器提供的导航服务。
    /// </summary>
    [Inject]
    public partial INavigationService NavigationService { get; }

    /// <summary>
    /// 初始化页面组件，把各子控件与对应视图模型关联并订阅加载事件。
    /// </summary>
    public CharacterDetailsPage()
    {
        InitializeComponent();
        CharacterCard.ViewModel = ViewModel;
        ModPane.ViewModel = ViewModel.ModPaneVM;
        ModGrid.ViewModel = ViewModel.ModGridVM;
        ModGrid.ViewModel.OnModsReloaded += OnModsReloaded;

        ViewModel.OnModObjectLoaded += OnModObjectLoaded;
        ViewModel.OnModsLoaded += OnModsLoaded;
        ViewModel.OnInitializingFinished += OnInitializingFinished;

        ViewModel.ContextMenuVM.CloseFlyout += ContextMenuVM_CloseFlyout;
    }


    /// <summary>
    /// 模组对象加载后设置表格加载等待器，并在无可用皮肤时给皮肤选择区域添加提示。
    /// </summary>
    private void OnModObjectLoaded(object? sender, EventArgs e)
    {
        ViewModel.OnModObjectLoaded -= OnModObjectLoaded;
        ViewModel.GridLoadedAwaiter = () => ModGrid.DataGrid.AwaitItemsSourceLoaded(ViewModel.CancellationToken);
        var button = CharacterCard.SelectSkinBox;

        if (!ViewModel.IsCharacter || ViewModel.Character.Skins.Count == 0)
            return;

        // 已有提示时不再重复添加
        var tooltip = ToolTipService.GetToolTip(button);
        if (tooltip is ToolTip)
            return;
        var toolTip = new ToolTip
        {
            Content = Localizer.GetLocalizedStringOrDefault("/Dialogs/ThisCharacterOnlyHasOneDefaultInGameSkinSoYouCanTChangeIt", "This character only has one default in-game skin, so you can't change it."),
            Placement = PlacementMode.Bottom
        };

        ToolTipService.SetToolTip(button, toolTip);
    }


    /// <summary>
    /// 模组加载完成后隐藏加载指示器，并在无模组时展示空状态提示。
    /// </summary>
    private void OnModsLoaded(object? sender, EventArgs e)
    {
        ViewModel.OnModsLoaded -= OnModsLoaded;
        PageInitLoader.Visibility = Visibility.Collapsed;
        RightWorkingArea.Visibility = Visibility.Visible;

        if (ModGrid.ViewModel.ModdableObjectHasAnyMods)
            return;
        ShowNoModsElement();
    }

    /// <summary>
    /// 模组重新加载后，根据是否还有模组切换空状态提示的显隐。
    /// </summary>
    private void OnModsReloaded(object? sender, EventArgs eventArgs)
    {
        if (ViewModel.ModGridVM.ModdableObjectHasAnyMods)
            HideNoModsElement();
        else
            ShowNoModsElement();
    }

    /// <summary>
    /// 初始化完成后为模组表格绑定右键菜单并设置焦点。
    /// </summary>
    private void OnInitializingFinished(object? sender, EventArgs e)
    {
        ViewModel.OnInitializingFinished -= OnInitializingFinished;
        ModGrid.DataGrid.ContextFlyout = ModRowFlyout;
        ModGrid.DataGrid.Focus(FocusState.Programmatic);
    }

    /// <summary>
    /// 导航到本页时，将角色主视觉元素注册为共享元素动画的目标。
    /// </summary>
    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        // 元素可能尚未创建，判空以避免空引用异常
        if (CharacterCard?.ItemHero != null)
            this.RegisterElementForConnectedAnimation("animationKeyContentGrid", CharacterCard.ItemHero);
    }

    /// <summary>
    /// 后退离开本页时，把当前角色设置为下一页共享元素动画的起点。
    /// </summary>
    protected override void OnNavigatingFrom(NavigatingCancelEventArgs e)
    {
        base.OnNavigatingFrom(e);
        if (e.NavigationMode == NavigationMode.Back)
        {
            if (ViewModel.ShownModObject != null!)
                NavigationService.SetListDataItemForNextConnectedAnimation(ViewModel.ShownModObject);
        }
    }


    /// <summary>
    /// 显示“无模组”空状态，隐藏表格与侧边面板，并将拖放目标切换到整个内容区域。
    /// </summary>
    private void ShowNoModsElement()
    {
        var noModsElement = EnsureNoModsUIElementAdded();
        noModsElement.Visibility = Visibility.Visible;
        ModGrid.Visibility = Visibility.Collapsed;
        ModPane.Visibility = Visibility.Collapsed;
        ModPaneSplitter.Visibility = Visibility.Collapsed;
        SearchModsTextBox.Visibility = Visibility.Collapsed;

        ModListArea.AllowDrop = false;
        MainContentArea.AllowDrop = true;
    }

    /// <summary>
    /// 隐藏“无模组”空状态，恢复表格、侧边面板与搜索框，并将拖放目标切回模组列表区域。
    /// </summary>
    private void HideNoModsElement()
    {
        var noModsElement = FindNoModsUIElement();
        if (noModsElement is not null)
            noModsElement.Visibility = Visibility.Collapsed;


        ModGrid.Visibility = Visibility.Visible;
        ModPane.Visibility = Visibility.Visible;
        ModPaneSplitter.Visibility = Visibility.Visible;
        SearchModsTextBox.Visibility = Visibility.Visible;

        ModListArea.AllowDrop = true;
        MainContentArea.AllowDrop = false;
    }

    /// <summary>
    /// 在内容区域中查找已创建的空状态面板。
    /// </summary>
    private StackPanel? FindNoModsUIElement()
    {
        if (MainContentArea.FindName("NoModsStackPanel") is StackPanel existingStackPanel)
            return existingStackPanel;

        return null;
    }

    /// <summary>
    /// 获取空状态面板，若尚未创建则在内容区域中动态创建。
    /// </summary>
    private StackPanel EnsureNoModsUIElementAdded()
    {
        var existingStackPanel = FindNoModsUIElement();
        if (existingStackPanel is not null)
            return existingStackPanel;

        var stackPanel = new StackPanel()
        {
            Name = "NoModsStackPanel",
            Visibility = Visibility.Collapsed,
            Orientation = Orientation.Vertical,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            AllowDrop = false
        };

        var title = new TextBlock()
        {
            Text = Localizer.GetLocalizedStringOrDefault("/Dialogs/NoModsFoundForCharacterText",
                "No mods found for this character 😖"),
            FontSize = 28,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            AllowDrop = false
        };
        stackPanel.Children.Add(title);


        var backgroundGrid = new Grid()
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            AllowDrop = false,
            Background = new SolidColorBrush(Colors.Transparent)
        };

        stackPanel.Children.Add(backgroundGrid);

        var dottedLineBox = new Border
        {
            BorderBrush = Resources["SystemControlForegroundBaseMediumHighBrush"] as SolidColorBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),

            Width = 300,
            Height = 250,
            Margin = new Thickness(10),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(5),
            AllowDrop = false
        };

        // “拖放到此处”提示文本
        var dropText = new TextBlock
        {
            Text = Localizer.GetLocalizedStringOrDefault("/Dialogs/DropModsHereText", "Drop Mods Here"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = 20,
            AllowDrop = false
        };


        backgroundGrid.Children.Add(dottedLineBox);
        dottedLineBox.Child = dropText;

        MainContentArea.Children.Add(stackPanel);

        return stackPanel;
    }


    /// <summary>
    /// 搜索快捷键被触发时将焦点移到模组搜索框。
    /// </summary>
    private void KeyboardAccelerator_OnInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        SearchModsTextBox.Focus(FocusState.Keyboard);
    }

    /// <summary>
    /// 模组搜索框文本变化时过滤模组列表。
    /// </summary>
    private void SearchModsTextBox_OnTextChanged(object sender, TextChangedEventArgs e)
    {
        ViewModel.SearchMods(SearchModsTextBox.Text);
    }

    /// <summary>
    /// 拖入模组列表区域时校验拖放内容（网页链接或本地文件）并决定是否接受复制。
    /// </summary>
    private async void ModListArea_OnDragEnter(object sender, DragEventArgs e)
    {
        var deferral = e.GetDeferral();
        try
        {
            if (e.DataView.Contains(StandardDataFormats.WebLink))
            {
                var uri = await e.DataView.GetWebLinkAsync();
                if (ViewModel.CanDragDropModUrl(uri))
                    e.AcceptedOperation = DataPackageOperation.Copy;
            }
            else if (e.DataView.Contains(StandardDataFormats.StorageItems))
            {
                try
                {
                    var storageItems = await e.DataView.GetStorageItemsAsync();
                    if (ViewModel.CanDragDropMod(storageItems))
                        e.AcceptedOperation = DataPackageOperation.Copy;
                }
                catch (COMException exception)
                {
                    // 从 WinRAR 压缩包内部拖出文件夹时，GetStorageItemsAsync 会抛出 COMException。
                    // 此时仍假定拖放有效，因为后续命令自身也会校验项目是否合法。
                    // -2147221404 是 WinRAR 场景特有的 HResult。

                    e.AcceptedOperation = DataPackageOperation.Copy;

                    if (exception.HResult != -2147221404)
                    {
                        Logger.LogError(exception, "Error while checking if the dragged items are valid.");
                    }
                }
            }
        }
        finally
        {
            deferral.Complete();
        }
    }

    /// <summary>
    /// 放下时根据内容类型，把模组链接或本地文件/文件夹交给视图模型处理。
    /// </summary>
    private async void ModListArea_OnDrop(object sender, DragEventArgs e)
    {
        var deferral = e.GetDeferral();
        try
        {
            if (e.DataView.Contains(StandardDataFormats.WebLink))
            {
                await ViewModel.DragDropModUrlAsync(await e.DataView.GetWebLinkAsync());
            }
            else if (e.DataView.Contains(StandardDataFormats.StorageItems))
            {
                await ViewModel.DragDropModAsync(await e.DataView.GetStorageItemsAsync());
            }
        }
        finally
        {
            deferral.Complete();
        }
    }

    /// <summary>
    /// 视图切换开关切换时导航回角色图库页面。
    /// </summary>
    private void ViewToggleSwitch_OnToggled(object sender, RoutedEventArgs e)
    {
        if (ViewModel.GoToGalleryScreenCommand.CanExecute(null))
            ViewModel.GoToGalleryScreenCommand.ExecuteAsync(null);
    }

    #region ModRowFlyout

    /// <summary>
    /// 视图模型请求关闭右键菜单时隐藏弹出层。
    /// </summary>
    private void ContextMenuVM_CloseFlyout(object? sender, EventArgs e) => ModRowFlyout.Hide();

    /// <summary>
    /// 右键菜单打开前检查是否允许打开，不允许时直接隐藏。
    /// </summary>
    private void ModRowFlyout_OnOpening(object? sender, object e)
    {
        if (!ViewModel.ContextMenuVM.CanOpenContextMenu)
        {
            ModRowFlyout.Hide();
            return;
        }
    }

    /// <summary>
    /// 右键菜单打开后把焦点移到“移动模组”搜索框。
    /// </summary>
    private void ModRowFlyout_OnOpened(object? sender, object e) => MoveModSearchBox.Focus(FocusState.Programmatic);


    /// <summary>
    /// 右键菜单关闭时通知视图模型重置上下文菜单状态。
    /// </summary>
    private void ModRowFlyout_OnClosing(FlyoutBase sender, FlyoutBaseClosingEventArgs args) => ViewModel.ContextMenuVM.OnFlyoutClosing();

    /// <summary>
    /// 仅在用户手动输入时更新移动目标的搜索建议。
    /// </summary>
    private void MoveModSearch_OnTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
            ViewModel.ContextMenuVM.SearchTextChanged(sender.Text);
    }

    /// <summary>
    /// 提交搜索时选择目标角色/模组，并将焦点移到移动按钮。
    /// </summary>
    private void MoveModSearch_OnQuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        ViewModel.ContextMenuVM.OnSuggestionChosen((SuggestedModObject)args.ChosenSuggestion);
        MoveModsButton.Focus(FocusState.Programmatic);
    }

    #endregion
}