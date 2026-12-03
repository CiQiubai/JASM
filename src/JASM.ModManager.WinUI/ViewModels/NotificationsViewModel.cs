using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.WinUI.Services.Notifications;
using Windows.Storage;
using Windows.System;

namespace JASM.ModManager.WinUI.ViewModels;

/// <summary>
/// 通知页面使用的视图模型，提供日志文件路径信息与打开日志文件的功能。
/// </summary>
public partial class NotificationsViewModel : ObservableRecipient
{
    [Inject]
    public partial ILanguageLocalizer Localizer { get; set; }

    /// <summary>
    /// 获取或设置通知管理器（依赖注入）。
    /// </summary>
    [Inject]
    public partial NotificationManager NotificationManager { get; set; }

    /// <summary>
    /// 获取或设置应用路径提供程序（依赖注入）。
    /// </summary>
    [Inject]
    public partial IAppPathProvider PathProvider { get; set; }

    /// <summary>
    /// 获取当前日志文件的完整路径。
    /// </summary>
    public string LogFilePath => PathProvider.LogFilePath;

    /// <summary>
    /// 使用系统默认程序打开日志文件；文件不存在或打开失败时显示通知提示。
    /// </summary>
    [RelayCommand]
    private async Task CopyLogFilePathAsync()
    {
        if (!File.Exists(LogFilePath))
        {
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/LogFileNotFound", "Log file not found"), "", null);
            return;
        }

        var openResult = await Launcher.LaunchFileAsync(await StorageFile.GetFileFromPathAsync(LogFilePath));
        if (!openResult)
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/LogFileCouldNotBeOpened", "Log file could not be opened"), "", null);
    }
}