using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.Core.Helpers;
using GIMI_ModManager.WinUI.Models.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml.Controls;
using Windows.System;

namespace GIMI_ModManager.WinUI.ViewModels.CharacterGalleryViewModels;

public partial class CharacterGalleryViewModel
{
    [Inject]
    public partial ILanguageLocalizer Localizer { get; set; }

    /// <summary>
    /// 判断是否可以打开模组文件夹：文件夹路径存在且未在导航或忙碌中。
    /// </summary>
    private bool CanOpenModFolder(ModGridItemVm? vm) =>
        vm is not null && !IsNavigating && !IsBusy && !vm.FolderPath.IsNullOrEmpty() && Directory.Exists(vm.FolderPath);

    /// <summary>
    /// 使用资源管理器打开指定模组的文件夹。
    /// </summary>
    /// <param name="vm">目标模组网格项。</param>
    [RelayCommand(CanExecute = nameof(CanOpenModFolder))]
    private async Task OpenModFolder(ModGridItemVm vm)
    {
        await Launcher.LaunchFolderPathAsync(vm.FolderPath);
    }

    /// <summary>
    /// 判断是否可以打开模组链接：存在模组 URL 且未在导航或忙碌中。
    /// </summary>
    private bool CanOpenModUrl(ModGridItemVm? vm) => vm is not null && !IsNavigating && !IsBusy && vm.HasModUrl;

    /// <summary>
    /// 使用默认浏览器打开指定模组的来源链接。
    /// </summary>
    /// <param name="vm">目标模组网格项。</param>
    [RelayCommand(CanExecute = nameof(CanOpenModUrl))]
    private async Task OpenModUrl(ModGridItemVm vm)
    {
        await Launcher.LaunchUriAsync(vm.ModUrl);
    }

    /// <summary>
    /// 显示删除确认对话框，并返回对话框结果以及用户是否勾选了“不再询问”。
    /// </summary>
    /// <param name="vm">待删除的模组网格项。</param>
    /// <returns>对话框结果与“不再询问”勾选状态的元组。</returns>
    private async Task<(ContentDialogResult, bool)> PromptDeleteDialog(ModGridItemVm vm)
    {
        var windowManager = WindowManagerService;

        var doNotAskAgainCheckBox = new CheckBox()
        {
            Content = Localizer.GetLocalizedStringOrDefault("/Dialogs/DoNotAskAgain", "Do not ask again"),
            IsChecked = false,
        };
        var stackPanel = new StackPanel()
        {
            Children =
            {
                new TextBlock()
                {
                    Text = Localizer.GetFormattedStringOrDefault("/Dialogs/ConfirmDeleteItem",
                        "Are you sure you want to delete {0}?", vm.Name),
                    TextWrapping = Microsoft.UI.Xaml.TextWrapping.WrapWholeWords,
                },
                doNotAskAgainCheckBox
            }
        };

        var dialog = new ContentDialog()
        {
            Title = Localizer.GetLocalizedStringOrDefault("/Dialogs/DeleteMod", "Delete mod"),
            Content = stackPanel,
            PrimaryButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Delete", "Delete"),
            CloseButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Cancel", "Cancel"),
            DefaultButton = ContentDialogButton.Primary,
        };

        // 读取对话框结果，并检查“不再询问”是否被勾选
        var result = await windowManager.ShowDialogAsync(dialog);
        var doNotAskAgain = doNotAskAgainCheckBox.IsChecked == true;

        return (result, doNotAskAgain);
    }

    /// <summary>
    /// 删除指定模组。若设置允许提示，则先显示确认对话框；删除失败时显示错误通知。
    /// </summary>
    /// <param name="vm">待删除的模组网格项。</param>
    [RelayCommand(CanExecute = nameof(CanOpenModFolder))]
    private async Task DeleteMod(ModGridItemVm vm)
    {
        if (_modList is null)
        { return; }

        var notificationManager = NotificationManager;
        var settings =
            await LocalSettingsService
                .ReadOrCreateSettingAsync<CharacterGallerySettings>(CharacterGallerySettings.Key);

        // 仅在用户未勾选“不再询问”时显示确认对话框
        if (settings.CanDeleteDialogPrompt)
        {
            var (result, doNotAskAgainChecked) = await PromptDeleteDialog(vm);
            if (doNotAskAgainChecked)
            {
                settings.CanDeleteDialogPrompt = false;
                await LocalSettingsService.SaveSettingAsync(CharacterGallerySettings.Key, settings);
            }

            if (result != ContentDialogResult.Primary)
            {
                return;
            }
        }

        try
        {
            _modList.DeleteModBySkinEntryId(vm.Id);
            await ReloadModsAsync();
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Failed to delete mod");
            notificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToDeleteMod", "Failed to delete mod"), e.Message, TimeSpan.FromSeconds(10));
            return;
        }

        notificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ModDeleted", "Mod deleted"), $"{vm.Name} has been deleted", TimeSpan.FromSeconds(5));
    }
}