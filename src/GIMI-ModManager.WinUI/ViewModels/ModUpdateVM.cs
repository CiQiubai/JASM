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
using GIMI_ModManager.WinUI.Contracts.Services;
using GIMI_ModManager.WinUI.Models;
using GIMI_ModManager.WinUI.Services.ModHandling;
using GIMI_ModManager.WinUI.Services.Notifications;
using GIMI_ModManager.WinUI.ViewModels.ModPageViewModels;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using System.Collections.ObjectModel;

namespace GIMI_ModManager.WinUI.ViewModels;

/// <summary>
/// Mod 更新窗口的视图模型：展示 GameBanana 上该 Mod 的所有文件，支持下载并安装为现有 Mod 的更新。
/// </summary>
public partial class ModUpdateVM : ObservableRecipient
{
    [Inject]
    public partial ILanguageLocalizer Localizer { get; set; }

    /// <summary>GameBanana 核心服务，用于查询 Mod 信息与下载文件。</summary>
    [Inject]
    public partial GameBananaCoreService GameBananaCoreService { get; set; }
    /// <summary>Mod 管理服务，用于根据 Id 查找 Mod。</summary>
    [Inject]
    public partial ISkinManagerService SkinManagerService { get; set; }
    /// <summary>Mod 通知管理器，用于查询与清除更新通知。</summary>
    [Inject]
    public partial ModNotificationManager ModNotificationManager { get; set; }
    /// <summary>通用通知管理器。</summary>
    [Inject]
    public partial NotificationManager NotificationManager { get; set; }
    /// <summary>Mod 安装服务。</summary>
    [Inject]
    public partial ModInstallerService ModInstallerService { get; set; }
    /// <summary>压缩包处理服务，用于解压下载的归档。</summary>
    [Inject]
    public partial ArchiveService ArchiveService { get; set; }
    /// <summary>应用路径提供器，用于创建临时目录。</summary>
    [Inject]
    public partial IAppPathProvider PathProvider { get; set; }

    /// <summary>UI 线程调度接缝。</summary>
    [Inject]
    public partial IUiDispatcher UiDispatcher { get; set; }

    private readonly DispatcherQueue _dispatcherQueue;
    private readonly Guid _notificationId;
    private ICharacterModList _characterModList = null!;
    private readonly WindowEx _window;
    private ModNotification? _notification;
    private List<ModFileInfo> _modFiles = new();
    private readonly CancellationToken _ct;

    private ModPageInfo? _modPageInfo;

    /// <summary>初始化状态标志（字符串形式供 UI 绑定，"true" 表示仍在初始化）。</summary>
    [ObservableProperty]
    public partial string Initializing { get; set; } = "true";

    /// <summary>Mod 显示名称（优先使用自定义名称）。</summary>
    [ObservableProperty]
    public partial string ModName { get; set; } = string.Empty;

    /// <summary>Mod 在 GameBanana 上的页面地址。</summary>
    [ObservableProperty]
    public partial Uri ModPage { get; set; } = new("https://gamebanana.com/");

    /// <summary>本地 Mod 文件夹路径。</summary>
    [ObservableProperty]
    public partial Uri? ModPath { get; set; } = null;

    /// <summary>上次检查更新的时间，用于标记之后新增的文件。</summary>
    [ObservableProperty]
    public partial DateTime LastUpdateCheck { get; set; } = DateTime.Now;

    /// <summary>是否启用“在浏览器中打开下载页”按钮。</summary>
    [ObservableProperty]
    public partial bool IsOpenDownloadButtonEnabled { get; set; } = false;

    /// <summary>是否正在处理中；变化时同步刷新相关命令的可执行状态。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    [NotifyCanExecuteChangedFor(nameof(IgnoreAndCloseCommand), nameof(StartDownloadCommand),
        nameof(StartInstallCommand))]
    public partial bool IsBusy { get; set; } = false;

    /// <summary>是否空闲，供命令的 CanExecute 使用。</summary>
    public bool IsNotBusy => !IsBusy;


    /// <summary>该 Mod 在 GameBanana 上所有可下载文件的视图模型集合。</summary>
    public ObservableCollection<ModFileInfoVm> ModFileInfos { get; } = new();
    /// <summary>日志记录器。</summary>
    [Inject]
    public partial ILogger<ModUpdateVM> Logger { get; set; }

    /// <summary>
    /// 创建更新窗口视图模型，并立即开始异步初始化。
    /// </summary>
    /// <param name="notificationId">对应的 Mod 更新通知 Id。</param>
    /// <param name="window">所属窗口，出错或取消时会被关闭。</param>
    /// <param name="ctsToken">用于取消异步操作的令牌。</param>
    public ModUpdateVM(Guid notificationId, WindowEx window, CancellationToken ctsToken)
    {
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        _notificationId = notificationId;
        _window = window;
        _ct = ctsToken;
        Initialize();
    }

    // 异步初始化的入口；async void 由构造函数发起，异常必须在此全部捕获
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


    // 加载通知、Mod 条目、Mod 设置与 GameBanana Mod 信息，并构建文件列表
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

        // GameBanana API 不可用时保留通知，下次仍可重试
        if (!await GameBananaCoreService.HealthCheckAsync(_ct))
        {
            await LogErrorAndClose(
                new InvalidOperationException("Failed to get mod page info, GameBanana Api is not available"),
                removeNotification: false);
            return;
        }

        // 临时跳过 Polly 限流，立即获取 Mod 信息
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
            // 上次检查之后新增的文件标记为 IsNew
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

    // 记录错误、提示用户并关闭窗口；removeNotification 为 false 时保留通知供下次重试
    private async Task LogErrorAndClose(Exception e, bool removeNotification = true)
    {
        Logger.LogError(e, "Failed to get mod update info");
        UiDispatcher.TryEnqueue(() =>
        {
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToGetModUpdateInfo", "Failed to get mod update info"),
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

    /// <summary>忽略该更新：删除对应的更新通知并关闭窗口。</summary>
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


    // 通过 MD5 检查本地是否已存在该文件，存在则直接标记为已下载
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

    // 同一时间只允许一个文件处于下载中，且需满足状态与标识符条件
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

    /// <summary>下载选中的 Mod 文件并保存到本地归档目录。</summary>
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

            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToDownloadModFile", "Failed to download mod file"),
                e.Message, TimeSpan.FromSeconds(10));

            Reset();
        }
        finally
        {
            fileInfoVm.IsBusy = false;
        }

        // 失败或取消时将文件状态回退为未开始
        void Reset()
        {
            fileInfoVm.Status = ModFileInfoVm.InstallStatus.NotStarted;
            fileInfoVm.ArchiveFile = null;
            fileInfoVm.DownloadProgress = 0;
        }
    }

    // 同一时间只允许一个文件处于安装中，且必须先完成下载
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


    /// <summary>
    /// 解压并安装已下载的文件，安装时指定 <c>ExistingModIdToUpdate</c> 以覆盖现有 Mod。
    /// </summary>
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

                // 归档名需为 “ModId_..._..._...” 四段格式，否则无法确定 Mod 文件夹名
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

            // 用户取消安装时保留已下载状态，允许重新尝试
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

            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToInstallModFile", "Failed to install mod file"),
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