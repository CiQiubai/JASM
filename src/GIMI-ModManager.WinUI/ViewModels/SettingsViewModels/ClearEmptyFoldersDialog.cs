using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.WinUI.Services.AppManagement;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Text;
using NotificationManager = GIMI_ModManager.WinUI.Services.Notifications.NotificationManager;

namespace GIMI_ModManager.WinUI.ViewModels.SettingsViewModels;

/// <summary>
/// “清理空文件夹”确认对话框，确认后删除角色模组目录及 Mods 根目录下的空文件夹。
/// </summary>
internal partial class ClearEmptyFoldersDialog
{
    [Inject]
    public partial ILanguageLocalizer Localizer { get; set; }

    /// <summary>
    /// 获取或设置皮肤管理服务（依赖注入）。
    /// </summary>
    [Inject]
    public partial ISkinManagerService SkinManagerService { get; set; }

    /// <summary>
    /// 获取或设置通知管理器（依赖注入）。
    /// </summary>
    [Inject]
    public partial NotificationManager NotificationManager { get; set; }

    /// <summary>
    /// 获取或设置窗口管理服务（依赖注入）。
    /// </summary>
    [Inject]
    public partial IWindowManagerService WindowManagerService { get; set; }

    /// <summary>
    /// 显示确认对话框；用户确认后执行空文件夹清理并显示删除结果通知。
    /// </summary>
    public async Task ShowDialogAsync()
    {
        var dialog = new ContentDialog()
        {
            Title = Localizer.GetLocalizedStringOrDefault("/Dialogs/ClearEmptyFolders", "Clear Empty Folders"),
            Content = new TextBlock()
            {
                Text = Localizer.GetLocalizedStringOrDefault("/Dialogs/ClearEmptyFoldersText",
                    "This will delete all empty folders in a character's modList if the folder is empty or only contains .JASM_ files/folders\n" +
                    "If a character folder is empty then it will be deleted as well.\n" +
                    "Empty folders in the root of the Mods folder will also be deleted"),
                TextWrapping = TextWrapping.WrapWholeWords,
                IsTextSelectionEnabled = true
            },
            DefaultButton = ContentDialogButton.Primary,
            PrimaryButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Delete", "Delete"),
            CloseButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Cancel", "Cancel")
        };


        var result = await WindowManagerService.ShowDialogAsync(dialog);

        if (result == ContentDialogResult.Primary)
        {
            // 清理操作涉及文件系统，放到线程池执行避免阻塞 UI 线程
            var deletedFolders = await Task.Run(() => SkinManagerService.CleanCharacterFolders());
            var sb = new StringBuilder();
            sb.AppendLine("Deleted folders:");
            foreach (var folder in deletedFolders)
            {
                sb.AppendLine(folder.FullName);
            }

            var message = sb.ToString();

            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/EmptyFoldersDeleted", "Empty folders deleted"), message, TimeSpan.FromSeconds(5));
        }
    }
}