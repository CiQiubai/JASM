using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.WinUI.Services.Notifications;
using Windows.Storage;
using Windows.System;

namespace GIMI_ModManager.WinUI.ViewModels;

public partial class NotificationsViewModel : ObservableRecipient
{
    [Inject]
    public partial NotificationManager NotificationManager { get; set; }

    [Inject]
    public partial IAppPathProvider PathProvider { get; set; }

    public string LogFilePath => PathProvider.LogFilePath;

    [RelayCommand]
    private async Task CopyLogFilePathAsync()
    {
        if (!File.Exists(LogFilePath))
        {
            NotificationManager.ShowNotification("Log file not found", "", null);
            return;
        }

        var openResult = await Launcher.LaunchFileAsync(await StorageFile.GetFileFromPathAsync(LogFilePath));
        if (!openResult)
            NotificationManager.ShowNotification("Log file could not be opened", "", null);
    }
}