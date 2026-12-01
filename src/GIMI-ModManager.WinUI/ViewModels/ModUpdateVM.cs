using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.Core.Contracts.Entities;
using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.Entities.Mods.Contract;
using GIMI_ModManager.Core.Entities.Mods.Exceptions;
using GIMI_ModManager.Core.Helpers;
using GIMI_ModManager.Core.Services;
using GIMI_ModManager.Core.Services.GameBanana;
using GIMI_ModManager.Core.Services.GameBanana.Models;
using GIMI_ModManager.WinUI.Models;
using GIMI_ModManager.WinUI.Services.ModHandling;
using GIMI_ModManager.WinUI.Services.Notifications;
using GIMI_ModManager.WinUI.ViewModels.ModPageViewModels;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using System.Collections.ObjectModel;

namespace GIMI_ModManager.WinUI.ViewModels;

public partial class ModUpdateVM : ObservableRecipient
{
    [Inject]
    public partial GameBananaCoreService GameBananaCoreService { get; set; }
    [Inject]
    public partial ISkinManagerService SkinManagerService { get; set; }
    [Inject]
    public partial ModNotificationManager ModNotificationManager { get; set; }
    [Inject]
    public partial NotificationManager NotificationManager { get; set; }
    [Inject]
    public partial ModInstallerService ModInstallerService { get; set; }
    [Inject]
    public partial ArchiveService ArchiveService { get; set; }
    [Inject]
    public partial IAppPathProvider PathProvider { get; set; }

    private readonly DispatcherQueue _dispatcherQueue;
    private readonly Guid _notificationId;
    private ICharacterModList _characterModList = null!;
    private readonly WindowEx _window;
    private ModNotification? _notification;
    private List<ModFileInfo> _modFiles = new();
    private readonly CancellationToken _ct;

    private ModPageInfo? _modPageInfo;

    [ObservableProperty]
    public partial string Initializing { get; set; } = "true";

    [ObservableProperty]
    public partial string ModName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Uri ModPage { get; set; } = new("https://gamebanana.com/");

    [ObservableProperty]
    public partial Uri? ModPath { get; set; } = null;

    [ObservableProperty]
    public partial DateTime LastUpdateCheck { get; set; } = DateTime.Now;

    [ObservableProperty]
    public partial bool IsOpenDownloadButtonEnabled { get; set; } = false;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    [NotifyCanExecuteChangedFor(nameof(IgnoreAndCloseCommand), nameof(StartDownloadCommand),
        nameof(StartInstallCommand))]
    public partial bool IsBusy { get; set; } = false;

    public bool IsNotBusy => !IsBusy;


    public ObservableCollection<ModFileInfoVm> ModFileInfos { get; } = new();
    [Inject]
    public partial ILogger<ModUpdateVM> Logger { get; set; }

    public ModUpdateVM(Guid notificationId, WindowEx window, CancellationToken ctsToken)
    {
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        _notificationId = notificationId;
        _window = window;
        _ct = ctsToken;
        Initialize();
    }

    private async void Initialize()
    {
        try
        {
            await InternalInitialize();
            Initializing = "false";
        }
        catch (OperationCanceledException)
        {
            _window.Close();
        }
        catch (Exception e)
        {
            await LogErrorAndClose(e);
        }
    }


    private async Task InternalInitialize()
    {
        IsBusy = true;
        _notification =
            await ModNotificationManager.GetNotificationById(_notificationId);

        if (_notification?.ModsRetrievedResult is null)
        {
            await LogErrorAndClose(new InvalidOperationException("Failed to get mod page info, mod info is missing"));
            return;
        }

        var characterSkinEntry = SkinManagerService.GetModEntryById(_notification.ModId);

        if (characterSkinEntry is null)
        {
            await LogErrorAndClose(new InvalidOperationException($"Mod with id {_notification.ModId} not found"));
            return;
        }

        _characterModList = characterSkinEntry.ModList;
        var mod = characterSkinEntry.Mod;

        var modSettings = mod.Settings.GetSettingsLegacy() is ModSettings settings ? settings : null;

        if (modSettings is null)
        {
            await LogErrorAndClose(new ModSettingsNotFoundException($"Mod settings not found for mod {mod.FullPath}"));
            return;
        }

        if (!await GameBananaCoreService.HealthCheckAsync(_ct))
        {
            await LogErrorAndClose(
                new InvalidOperationException("Failed to get mod page info, GameBanana Api is not available"),
                removeNotification: false);
            return;
        }

        using (var _ = IgnorePollyLimiterScope.Ignore())
        {
            _modPageInfo = await GameBananaCoreService.GetModProfileAsync(new GbModId(_notification.ModsRetrievedResult.ModId), _ct);
        }

        if (_modPageInfo is null)
        {
            await LogErrorAndClose(new InvalidOperationException("Failed to get mod page info, mod does not exist"), removeNotification: false);
            return;
        }

        ModName = modSettings.CustomName ?? mod.Name;
        if (_modPageInfo.ModPageUrl is not null)
            ModPage = _modPageInfo.ModPageUrl;

        ModPath = new Uri(mod.FullPath);
        LastUpdateCheck = _notification.ModsRetrievedResult.LastCheck;


        _modFiles = _modPageInfo.Files.ToList();

        foreach (var modFile in _modFiles)
        {
            var vm = new ModFileInfoVm(modFile, StartDownloadCommand, StartInstallCommand)
            {
                IsNew = modFile.DateAdded > LastUpdateCheck,
                IsBusy = true
            };
            ModFileInfos.Add(vm);
            await InitializeModFileVmAsync(vm);
        }

        IsBusy = false;
    }

    private async Task LogErrorAndClose(Exception e, bool removeNotification = true)
    {
        Logger.LogError(e, "Failed to get mod update info");
        App.MainWindow.DispatcherQueue.TryEnqueue(() =>
        {
            NotificationManager.ShowNotification("Failed to get mod update info",
                e.Message, TimeSpan.FromSeconds(10));
        });
        _window.Close();

        if (!removeNotification)
            return;

        var notification = await ModNotificationManager.GetNotificationById(_notificationId);
        if (notification is null)
        {
            return;
        }

        await ModNotificationManager.RemoveModNotificationAsync(notification.Id);
    }

    [RelayCommand(CanExecute = nameof(IsNotBusy))]
    private async Task IgnoreAndCloseAsync()
    {
        var notification = await ModNotificationManager.GetNotificationById(_notificationId);
        if (notification is null)
        {
            return;
        }

        await ModNotificationManager.RemoveModNotificationAsync(notification.Id);
        _window.Close();
    }


    private async Task InitializeModFileVmAsync(ModFileInfoVm fileInfoVm)
    {
        ArgumentNullException.ThrowIfNull(fileInfoVm);

        var existingArchive = await GameBananaCoreService.GetLocalModArchiveByMd5HashAsync(fileInfoVm.Md5Hash, _ct);

        _dispatcherQueue.TryEnqueue(() =>
        {
            if (existingArchive is not null)
            {
                fileInfoVm.Status = ModFileInfoVm.InstallStatus.Downloaded;
                fileInfoVm.DownloadProgress = 100;
                fileInfoVm.ArchiveFile = new FileInfo(existingArchive.FullName);
            }

            fileInfoVm.IsBusy = false;
        });
    }

    private bool CanStartDownload(ModFileInfoVm? fileInfoVm)
    {
        if (fileInfoVm is null)
            return false;

        var anyOtherDownloading = ModFileInfos.Any(x =>
            fileInfoVm.FileId != x.FileId && x.Status == ModFileInfoVm.InstallStatus.Downloading);

        var canDownload = IsNotBusy && !fileInfoVm.IsBusy && fileInfoVm.Status == ModFileInfoVm.InstallStatus.NotStarted
                          && !anyOtherDownloading && fileInfoVm.ArchiveFile is null &&
                          !fileInfoVm.ModId.IsNullOrEmpty() && !fileInfoVm.FileId.IsNullOrEmpty();


        return canDownload;
    }

    [RelayCommand(CanExecute = nameof(CanStartDownload))]
    private async Task StartDownload(ModFileInfoVm fileInfoVm)
    {
        try
        {
            fileInfoVm.Status = ModFileInfoVm.InstallStatus.Downloading;
            fileInfoVm.IsBusy = true;

            var identifier = new GbModFileIdentifier(new GbModId(fileInfoVm.ModId), new GbModFileId(fileInfoVm.FileId));

            var archivePath =
                await Task.Run(() => GameBananaCoreService.DownloadModAsync(identifier, fileInfoVm.Progress, _ct),
                    _ct);

            fileInfoVm.ArchiveFile = new FileInfo(archivePath);
            fileInfoVm.Status = ModFileInfoVm.InstallStatus.Downloaded;
        }
        catch (Exception) when (_ct.IsCancellationRequested)
        {
            Reset();
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Failed to download mod file");

            NotificationManager.ShowNotification("Failed to download mod file",
                e.Message, TimeSpan.FromSeconds(10));

            Reset();
        }
        finally
        {
            fileInfoVm.IsBusy = false;
        }

        void Reset()
        {
            fileInfoVm.Status = ModFileInfoVm.InstallStatus.NotStarted;
            fileInfoVm.ArchiveFile = null;
            fileInfoVm.DownloadProgress = 0;
        }
    }

    private bool CanInstall(ModFileInfoVm? fileInfoVm)
    {
        if (fileInfoVm is null)
            return false;

        var anyOtherInstalling = ModFileInfos.Any(x =>
            fileInfoVm.FileId != x.FileId && x.Status == ModFileInfoVm.InstallStatus.Installing);

        var canInstall = IsNotBusy && !fileInfoVm.IsBusy &&
                         fileInfoVm.Status == ModFileInfoVm.InstallStatus.Downloaded &&
                         !anyOtherInstalling && fileInfoVm.ArchiveFile is not null;

        return canInstall;
    }


    [RelayCommand(CanExecute = nameof(CanInstall))]
    private async Task StartInstall(ModFileInfoVm fileInfoVm)
    {
        IsBusy = true;
        fileInfoVm.IsBusy = true;

        fileInfoVm.Status = ModFileInfoVm.InstallStatus.Installing;

        try
        {
            var result = await Task.Run(async () =>
            {
                using var scratchDirectory = PathProvider.CreateTempDirectory();

                var modFolder = ArchiveService.ExtractArchive(fileInfoVm.ArchiveFile!.FullName,
                    scratchDirectory.FullName);

                var archiveNameSections = Path.GetFileName(modFolder.Name).Split(ModArchiveRepository.Separator);
                if (archiveNameSections.Length != 4)
                    throw new InvalidArchiveNameFormatException();

                var modFolderName = archiveNameSections[0];
                var modFolderExt = Path.GetExtension(modFolder.Name);

                var modFolderParent = modFolder.Parent!;

                var zipRoot = Directory.CreateDirectory(Path.Combine(modFolderParent.FullName, "ArchiveRoot"));

                modFolder.MoveTo(Path.Combine(zipRoot.FullName, $"{modFolderName}{modFolderExt}"));

                var modUrl = _modPageInfo?.ModPageUrl;

                using var task = await ModInstallerService.StartModInstallationAsync(zipRoot, _characterModList,
                    setup: options =>
                    {
                        options.ModUrl = modUrl;
                        options.ExistingModIdToUpdate = _notification?.ModId;
                    }).ConfigureAwait(false);

                return await task.WaitForCloseAsync(_ct).ConfigureAwait(false);
            }, _ct);

            if (result.CloseReason == CloseRequestedArgs.CloseReasons.Error)
            {
                if (result.Exception is not null)
                {
                    throw new Exception("An error occured during mod install, see logs and inner exception",
                        result.Exception);
                }

                throw new Exception("An error occured during mod install, see logs");
            }

            if (result.CloseReason == CloseRequestedArgs.CloseReasons.Canceled)
            {
                fileInfoVm.Status = ModFileInfoVm.InstallStatus.Downloaded;
                return;
            }

            fileInfoVm.Status = ModFileInfoVm.InstallStatus.Installed;
        }
        catch (TaskCanceledException)
        {
            fileInfoVm.Status = ModFileInfoVm.InstallStatus.Downloaded;
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Failed to install mod file");

            NotificationManager.ShowNotification("Failed to install mod file",
                e.InnerException?.Message ?? e.Message, TimeSpan.FromSeconds(10));

            fileInfoVm.Status = ModFileInfoVm.InstallStatus.Downloaded;
        }
        finally
        {
            IsBusy = false;
            fileInfoVm.IsBusy = false;
        }
    }
}