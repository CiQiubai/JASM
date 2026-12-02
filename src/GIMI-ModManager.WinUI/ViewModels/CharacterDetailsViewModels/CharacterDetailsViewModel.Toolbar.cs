using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI.UI.Controls;
using GIMI_ModManager.WinUI.Models;
using GIMI_ModManager.WinUI.Models.Options;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.System;

namespace GIMI_ModManager.WinUI.ViewModels.CharacterDetailsViewModels;

public partial class CharacterDetailsViewModel
{
    /// <summary>
    /// 获取或设置是否启用单选模式。
    /// </summary>
    [ObservableProperty]
    public partial bool IsSingleSelectEnabled { get; set; }

    /// <summary>
    /// 获取或设置模组文件夹名称列是否可见。
    /// </summary>
    [ObservableProperty]
    public partial bool IsModFolderNameColumnVisible { get; set; }

    /// <summary>
    /// 获取或设置当前是否仅选中单个模组。
    /// </summary>
    [ObservableProperty]
    public partial bool IsSingleModSelected { get; set; }

    /// <summary>
    /// 获取或设置当前是否正在添加模组文件夹（用于禁用相关命令）。
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddModArchiveCommand), nameof(AddModFolderCommand))]
    public partial bool IsAddingModFolder { get; set; }

    private async Task InitToolbarAsync()
    {
        var settings = await ReadSettingsAsync();
        IsSingleSelectEnabled = settings.SingleSelect;
        ModGridVM.GridSelectionMode = IsSingleSelectEnabled ? DataGridSelectionMode.Single : DataGridSelectionMode.Extended;
        IsModFolderNameColumnVisible = settings.ModFolderNameColumnVisible;
    }

    /// <summary>
    /// 使用资源管理器打开 GIMI 根目录；未配置路径时不做任何操作。
    /// </summary>
    [RelayCommand]
    private async Task OpenGIMIRootFolderAsync()
    {
        var options = await LocalSettingsService.ReadSettingAsync<ModManagerOptions>(ModManagerOptions.Section) ??
                      new ModManagerOptions();
        if (string.IsNullOrWhiteSpace(options.GimiRootFolderPath))
            return;
        await Launcher.LaunchFolderAsync(
            await StorageFolder.GetFolderFromPathAsync(options.GimiRootFolderPath));
    }

    /// <summary>
    /// 打开当前角色的模组文件夹；文件夹不存在时先尝试创建，仍失败则退回到父目录。
    /// </summary>
    [RelayCommand]
    private async Task OpenCharacterFolderAsync()
    {
        var directoryToOpen = new DirectoryInfo(_modList.AbsModsFolderPath);
        if (!directoryToOpen.Exists)
        {
            _modList.InstantiateCharacterFolder();
            directoryToOpen.Refresh();

            if (!directoryToOpen.Exists)
            {
                var parentDir = directoryToOpen.Parent;

                if (parentDir is null)
                {
                    Logger.LogError("Could not find parent directory of {Directory}", directoryToOpen.FullName);
                    return;
                }

                directoryToOpen = parentDir;
            }
        }

        await Launcher.LaunchFolderAsync(
            await StorageFolder.GetFolderFromPathAsync(directoryToOpen.FullName));
    }


    /// <summary>
    /// 打开当前唯一选中模组的文件夹。
    /// </summary>
    [RelayCommand]
    private async Task OpenModFolderAsync()
    {
        if (ModGridVM.SelectedMods.Count != 1)
            return;

        var mod = ModGridVM.SelectedMods.First();
        var directoryToOpen = new DirectoryInfo(mod.AbsFolderPath);
        if (!directoryToOpen.Exists)
        {
            Logger.LogError("Could not find directory {Directory}", directoryToOpen.FullName);
            return;
        }

        await Launcher.LaunchFolderAsync(
            await StorageFolder.GetFolderFromPathAsync(directoryToOpen.FullName));
    }

    /// <summary>
    /// 重新加载全部模组，并保证至少显示 300 毫秒的加载状态。
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsNotHardBusy))]
    private async Task RefreshAllModsAsync()
    {
        await CommandWrapperAsync(true,
            () => ModGridVM.ReloadAllModsAsync(minimumWaitTime: TimeSpan.FromMilliseconds(300))).ConfigureAwait(false);
    }


    /// <summary>
    /// 切换单选模式并持久化设置，同时保留第一个已选中模组的选中状态。
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsNotHardBusy))]
    private async Task ToggleSingleSelectAsync()
    {
        await CommandWrapperAsync(false, async () =>
        {
            var settings = await ReadSettingsAsync();
            settings.SingleSelect = !IsSingleSelectEnabled;
            await SaveSettingsAsync(settings);

            IsSingleSelectEnabled = settings.SingleSelect;

            var firstModSelected = ModGridVM.SelectedMods.FirstOrDefault();
            ModGridVM.GridSelectionMode = IsSingleSelectEnabled ? DataGridSelectionMode.Single : DataGridSelectionMode.Extended;
            if (firstModSelected is not null)
                ModGridVM.SetSelectedMod(firstModSelected.Id);
        }).ConfigureAwait(false);
    }


    /// <summary>
    /// 切换模组文件夹名称列的显示状态并持久化设置。
    /// </summary>
    [RelayCommand]
    private async Task ToggleHideModFolderColumnAsync()
    {
        await CommandWrapperAsync(false, async () =>
        {
            var settings = await ReadSettingsAsync();
            settings.ModFolderNameColumnVisible = !IsModFolderNameColumnVisible;
            await SaveSettingsAsync(settings);

            IsModFolderNameColumnVisible = settings.ModFolderNameColumnVisible;
            ModGridVM.IsModFolderNameColumnVisible = settings.ModFolderNameColumnVisible;
        }).ConfigureAwait(false);
    }


    private bool CanAddModFolder() => !IsAddingModFolder && IsNotHardBusy;

    /// <summary>
    /// 通过文件夹选择器添加模组文件夹，安装成功时重新加载模组列表。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanAddModFolder))]
    private async Task AddModFolder()
    {
        await CommandWrapperAsync(true, async () =>
        {
            var folderPicker = new FolderPicker();
            folderPicker.FileTypeFilter.Add("*");
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(WindowManagerService.MainWindow);
            WinRT.Interop.InitializeWithWindow.Initialize(folderPicker, hwnd);

            var folder = await folderPicker.PickSingleFolderAsync();
            if (folder is null)
            {
                Logger.LogDebug("User cancelled folder picker.");
                return;
            }

            try
            {
                IsAddingModFolder = true;
                var result = await Task.Run(async () =>
                {
                    var installMonitor = await ModDragAndDropService.AddStorageItemFoldersAsync(_modList,
                        new ReadOnlyCollection<IStorageItem>([folder])).ConfigureAwait(false);

                    if (installMonitor is not null)
                        return await installMonitor.WaitForCloseAsync().ConfigureAwait(false);
                    return null;
                }, CancellationToken.None);


                if (result?.CloseReason == CloseRequestedArgs.CloseReasons.Success)
                    await ModGridVM.ReloadAllModsAsync();
            }
            finally
            {
                IsAddingModFolder = false;
            }
        }).ConfigureAwait(false);
    }

    private bool CanAddModArchive() => !IsAddingModFolder && IsNotHardBusy;

    /// <summary>
    /// 通过文件选择器添加压缩包形式的模组（zip/rar/7z），安装成功时重新加载模组列表。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanAddModArchive))]
    private async Task AddModArchiveAsync()
    {
        await CommandWrapperAsync(true, async () =>
        {
            var filePicker = new FileOpenPicker();
            filePicker.FileTypeFilter.Add(".zip");
            filePicker.FileTypeFilter.Add(".rar");
            filePicker.FileTypeFilter.Add(".7z");
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(WindowManagerService.MainWindow);
            WinRT.Interop.InitializeWithWindow.Initialize(filePicker, hwnd);
            var file = await filePicker.PickSingleFileAsync();
            if (file is null)
            {
                Logger.LogDebug("User cancelled file picker.");
                return;
            }

            try
            {
                IsAddingModFolder = true;
                var result = await Task.Run(async () =>
                    {
                        var installMonitor = await ModDragAndDropService.AddStorageItemFoldersAsync(_modList, [file]).ConfigureAwait(false);

                        if (installMonitor is not null)
                            return await installMonitor.WaitForCloseAsync().ConfigureAwait(false);
                        return null;
                    },
                    CancellationToken.None);

                if (result?.CloseReason == CloseRequestedArgs.CloseReasons.Success)
                    await ModGridVM.ReloadAllModsAsync();
            }
            catch (Exception e)
            {
                Logger.LogError(e, "Error while adding archive.");
                NotificationService.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ErrorWhileAddingStorageItems", "Error while adding storage items."),
                    $"An error occurred while adding the storage items.\n{e.Message}",
                    TimeSpan.FromSeconds(5));
            }
            finally
            {
                IsAddingModFolder = false;
            }
        }).ConfigureAwait(false);
    }
}