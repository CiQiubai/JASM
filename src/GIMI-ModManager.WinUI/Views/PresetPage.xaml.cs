using GIMI_ModManager.WinUI.Services.AppManagement;
using GIMI_ModManager.WinUI.ViewModels;
using GIMI_ModManager.WinUI.Views.Controls;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;

namespace GIMI_ModManager.WinUI.Views;

/// <summary>
/// 预设页面，用于创建、重命名、排序和应用模组预设。
/// </summary>
public sealed partial class PresetPage : Page
{
    [Inject]
    public partial ILanguageLocalizer Localizer { get; set; }

    /// <summary>
    /// 由依赖注入容器提供的预设视图模型。
    /// </summary>
    [Inject]
    public partial PresetViewModel ViewModel { get; }

    /// <summary>
    /// 由依赖注入容器提供的窗口管理服务，用于弹出对话框。
    /// </summary>
    [Inject]
    public partial IWindowManagerService WindowManagerService { get; }

    /// <summary>
    /// 初始化页面组件并订阅预设列表的拖拽完成事件。
    /// </summary>
    public PresetPage()
    {
        InitializeComponent();
        PresetsList.DragItemsCompleted += PresetsList_DragItemsCompleted;
    }

    /// <summary>
    /// 拖拽移动完成后按新顺序保存预设排列。
    /// </summary>
    private async void PresetsList_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        if (args.DropResult == DataPackageOperation.Move && ViewModel.ReorderPresetsCommand.CanExecute(null))
        {
            await ViewModel.ReorderPresetsCommand.ExecuteAsync(null);
        }
    }

    /// <summary>
    /// 在预设名称输入框中按回车时提交重命名。
    /// </summary>
    private async void UIElement_OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var presetVm = (ModPresetVm)((EditableTextBlock)sender).DataContext;

        if (e.Key == VirtualKey.Enter && ViewModel.RenamePresetCommand.CanExecute(presetVm))
        {
            await ViewModel.RenamePresetCommand.ExecuteAsync(presetVm);
        }
    }

    /// <summary>
    /// 创建用于对话框正文的自动换行、可选中文本块。
    /// </summary>
    private TextBlock CreateTextBlock(string text)
    {
        return new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.WrapWholeWords,
            IsTextSelectionEnabled = true
        };
    }

    /// <summary>
    /// 展示说明预设工作原理的帮助对话框。
    /// </summary>
    private async void ButtonBase_OnClick(object sender, RoutedEventArgs e)
    {
        var dialog = new ContentDialog
        {
            Title = Localizer.GetLocalizedStringOrDefault("/Dialogs/HowPresetsWork", "How presets work"),
            CloseButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Close", "Close"),
            DefaultButton = ContentDialogButton.Close,
            Content = new StackPanel
            {
                Spacing = 16,
                Children =
                {
                    CreateTextBlock(
                        "A Preset is a list of Mods to enable and their preferences. JASM reads and stores mod preferences in the mods themselves in the file .JASM_ModConfig.json"),
                    CreateTextBlock(
                        "When you create a new preset JASM creates a list of all enabled mods and the preferences stored in them. So when you apply the preset later it will enable only those mods and apply the preferences stored in the preset"),

                    CreateTextBlock(
                        "You can allow JASM to handle 3Dmigoto reloading by starting the Elevator and checking the Auto Sync checkbox. But you can also do it yourself by checking the Show Manual Controls checkbox and saving/loading preferences manually and refreshing 3Dmigoto with the F10 key."),

                    CreateTextBlock(
                        "It is possible to simply ignore the preset part of this page and only use the manual controls to persist mod preferences."
                    )
                }
            }
        };

        await WindowManagerService.ShowDialogAsync(dialog).ConfigureAwait(false);
    }

    /// <summary>
    /// 指针进入拖拽手柄时显示四向移动光标。
    /// </summary>
    private void DragHandleIcon_OnPointerEntered(object sender, PointerRoutedEventArgs e) =>
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeAll);

    /// <summary>
    /// 指针离开拖拽手柄时恢复箭头光标。
    /// </summary>
    private void DragHandleIcon_OnPointerExited(object sender, PointerRoutedEventArgs e) =>
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.Arrow);
}