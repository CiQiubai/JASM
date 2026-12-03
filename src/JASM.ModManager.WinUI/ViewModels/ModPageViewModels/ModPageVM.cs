using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JASM.ModManager.Core.Contracts.Entities;
using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.Helpers;
using JASM.ModManager.Core.Services;
using JASM.ModManager.Core.Services.GameBanana;
using JASM.ModManager.Core.Services.GameBanana.Models;
using JASM.ModManager.WinUI.Contracts.Services;
using JASM.ModManager.WinUI.Models;
using JASM.ModManager.WinUI.Services.ModHandling;
using JASM.ModManager.WinUI.Services.Notifications;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using System.Collections.ObjectModel;

namespace JASM.ModManager.WinUI.ViewModels.ModPageViewModels;

/// <summary>
/// GameBanana 模组下载窗口的视图模型：解析模组页面 URL，拉取模组信息与文件列表，
/// 并支持逐个下载文件、把下载的压缩包安装到对应角色的模组目录。
/// </summary>
public partial class ModPageVM : ObservableRecipient
{
    [Inject]
    public partial ILanguageLocalizer Localizer { get; set; }

    /// <summary>GameBanana 核心服务，负责查询模组信息、检查 API 可用性以及下载文件。</summary>
    [Inject]
    public partial GameBananaCoreService GameBananaCoreService { get; set; }
    /// <summary>皮肤（模组）管理服务，用于获取角色对应的模组列表。</summary>
    [Inject]
    public partial ISkinManagerService SkinManagerService { get; set; }
    /// <summary>模组通知管理器。</summary>
    [Inject]
    public partial ModNotificationManager ModNotificationManager { get; set; }
    /// <summary>通用通知管理器，用于向用户展示错误提示。</summary>
    [Inject]
    public partial NotificationManager NotificationManager { get; set; }
    /// <summary>模组安装服务，负责把解压后的模组安装到目标位置。</summary>
    [Inject]
    public partial ModInstallerService ModInstallerService { get; set; }
    /// <summary>压缩包服务，负责解压下载得到的归档文件。</summary>
    [Inject]
    public partial ArchiveService ArchiveService { get; set; }
    /// <summary>应用路径提供者，用于创建解压用的临时目录。</summary>
    [Inject]
    public partial IAppPathProvider PathProvider { get; set; }

    /// <summary>UI 线程调度接缝。</summary>
    [Inject]
    public partial IUiDispatcher UiDispatcher { get; set; }

    // 捕获 UI 线程的调度队列，用于在后台任务完成后回到 UI 线程更新集合/属性
    private readonly DispatcherQueue _dispatcherQueue;
    // 目标角色（或可修改对象）对应的模组列表，在初始化时获取
    private ICharacterModList _characterModList = null!;
    // 要安装到的目标可修改对象（角色或皮肤）
    private readonly IModdableObject _moddableObject;
    private readonly WindowEx _window;
    // 模组页面中可下载的文件列表
    private List<ModFileInfo> _modFiles = new();
    // 从模组页面 URL 解析出的 GameBanana 模组 ID
    private GbModId _gbModId = null!;
    // 窗口级取消令牌，用于中止下载/安装
    private readonly CancellationToken _ct;

    private ModPageInfo? _modPageInfo;

    /// <summary>初始化中标志（字符串形式），供界面绑定显示加载状态。</summary>
    [ObservableProperty]
    public partial string Initializing { get; set; } = "true";

    /// <summary>模组名称，从 GameBanana 模组信息中获取。</summary>
    [ObservableProperty]
    public partial string ModName { get; set; } = string.Empty;

    /// <summary>当前模组在 GameBanana 上的页面地址。</summary>
    [ObservableProperty]
    public partial Uri ModPage { get; set; } = new("https://gamebanana.com/");

    /// <summary>目标角色的模组文件夹路径，用于在界面上打开该目录。</summary>
    [ObservableProperty]
    public partial Uri? CharacterModListPath { get; set; } = null;

    /// <summary>是否启用「打开下载目录」按钮。</summary>
    [ObservableProperty]
    public partial bool IsOpenDownloadButtonEnabled { get; set; } = false;

    /// <summary>是否正在执行下载/安装等长时间操作；变化时同步刷新相关命令的可用状态。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    [NotifyCanExecuteChangedFor(nameof(CloseCommand), nameof(StartDownloadCommand),
        nameof(StartInstallCommand))]
    public partial bool IsBusy { get; set; } = false;

    /// <summary>是否空闲，供界面绑定取反使用。</summary>
    public bool IsNotBusy => !IsBusy;


    /// <summary>模组页面中的各个文件及其下载/安装状态。</summary>
    public ObservableCollection<ModFileInfoVm> ModFileInfos { get; } = new();
    /// <summary>日志记录器。</summary>
    [Inject]
    public partial ILogger<ModPageVM> Logger { get; set; }

    /// <summary>
    /// 创建下载窗口的视图模型，并在构造时立即开始异步初始化模组信息。
    /// </summary>
    /// <param name="modPage">GameBanana 模组页面地址。</param>
    /// <param name="moddableObject">模组要安装到的角色或皮肤。</param>
    /// <param name="window">承载本视图模型的窗口，用于设置标题和关闭窗口。</param>
    /// <param name="ctsToken">窗口级取消令牌，用户关闭窗口时用于中止操作。</param>
    public ModPageVM(Uri modPage, IModdableObject moddableObject, WindowEx window, CancellationToken ctsToken)
    {
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        _moddableObject = moddableObject;
        ModPage = modPage;
        _window = window;
        _window.Title = Localizer.GetLocalizedStringOrDefault("/Dialogs/DownloadModFiles", "Download Mod files");
        _ct = ctsToken;
        Initialize();
    }

    /// <summary>
    /// 异步初始化入口（async void，由构造函数触发）：
    /// 初始化失败或用户取消时关闭窗口，异常统一记录并提示。
    /// </summary>
    private async void Initialize()
    {
        try
        {
            await InternalInitialize();
            Initializing = "false";
        }
        catch (OperationCanceledException)
        {
            // 用户取消（通常是关闭窗口），无需额外提示
            _window.Close();
        }
        catch (Exception e)
        {
            await LogErrorAndClose(e);
        }
    }


    /// <summary>解析模组 ID、检查 API 可用性、拉取模组信息并为每个文件创建视图模型。</summary>
    private async Task InternalInitialize()
    {
        IsBusy = true;

        if (GameBananaUrlHelper.TryGetModIdFromUrl(ModPage, out var modId))
            _gbModId = modId;
        else
            await LogErrorAndClose(new InvalidGameBananaUrlException($"Invalid GameBanana url: {ModPage}"));


        _characterModList = SkinManagerService.GetCharacterModList(_moddableObject);

        // API 不可用时无法继续，直接提示并关闭窗口
        if (!await GameBananaCoreService.HealthCheckAsync(_ct))
        {
            await LogErrorAndClose(
                new InvalidOperationException("Failed to get mod page info, GameBanana Api is not available"));
            return;
        }

        // 本次请求临时跳过 Polly 限流策略，避免打开窗口时被限流阻塞
        using (var _ = IgnorePollyLimiterScope.Ignore())
        {
            _modPageInfo = await GameBananaCoreService.GetModProfileAsync(_gbModId, _ct);
        }

        if (_modPageInfo is null)
        {
            await LogErrorAndClose(new InvalidOperationException("Failed to get mod page info, mod does not exist"));
            return;
        }

        _window.Title = Localizer.GetFormattedStringOrDefault("/Dialogs/DownloadsForTitle", "Downloads for: {0}",
            _modPageInfo.ModName);
        CharacterModListPath = new Uri(_characterModList.AbsModsFolderPath);

        _modFiles = _modPageInfo.Files.ToList();

        // 逐个创建文件项，先置为忙碌，再异步检查本地是否已存在相同哈希的压缩包
        foreach (var modFile in _modFiles)
        {
            var vm = new ModFileInfoVm(modFile, StartDownloadCommand, StartInstallCommand)
            {
                IsBusy = true
            };
            ModFileInfos.Add(vm);
            await InitializeModFileVmAsync(vm);
        }

        IsBusy = false;
    }

    /// <summary>记录错误、在 UI 线程提示用户，然后关闭窗口。</summary>
    private Task LogErrorAndClose(Exception e)
    {
        Logger.LogError(e, "Failed to get mod update info");
        // 通知需要在 UI 线程弹出，因此通过调度接缝排队执行
        UiDispatcher.TryEnqueue(() =>
        {
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToGetModUpdateInfo", "Failed to get mod update info"),
                e.Message, TimeSpan.FromSeconds(10));
        });
        _window.Close();
        return Task.CompletedTask;
    }

    /// <summary>关闭下载窗口（仅在非忙碌时可用）。</summary>
    [RelayCommand(CanExecute = nameof(IsNotBusy))]
    private Task CloseAsync()
    {
        _window.Close();
        return Task.CompletedTask;
    }


    /// <summary>
    /// 检查本地是否已存在相同 MD5 的压缩包；若存在则直接把文件项标记为已下载。
    /// </summary>
    private async Task InitializeModFileVmAsync(ModFileInfoVm fileInfoVm)
    {
        ArgumentNullException.ThrowIfNull(fileInfoVm);

        var existingArchive = await GameBananaCoreService.GetLocalModArchiveByMd5HashAsync(fileInfoVm.Md5Hash, _ct);

        // 该任务在后台线程继续，集合/属性更新需要回到 UI 线程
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

    /// <summary>判断指定文件当前能否开始下载（同一时间只允许一个文件下载）。</summary>
    private bool CanStartDownload(ModFileInfoVm? fileInfoVm)
    {
        if (fileInfoVm is null)
            return false;

        // 已有其他文件正在下载时，禁止并发下载，避免相互干扰
        var anyOtherDownloading = ModFileInfos.Any(x =>
            fileInfoVm.FileId != x.FileId && x.Status == ModFileInfoVm.InstallStatus.Downloading);

        var canDownload = IsNotBusy && !fileInfoVm.IsBusy && fileInfoVm.Status == ModFileInfoVm.InstallStatus.NotStarted
                          && !anyOtherDownloading && fileInfoVm.ArchiveFile is null &&
                          !fileInfoVm.ModId.IsNullOrEmpty() && !fileInfoVm.FileId.IsNullOrEmpty();


        return canDownload;
    }

    /// <summary>下载指定文件到本地，并把文件项状态更新为已下载。</summary>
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
            // 用户取消（如关闭窗口），静默重置状态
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

        // 把文件项恢复到「未开始」状态，丢弃已产生的部分下载信息
        void Reset()
        {
            fileInfoVm.Status = ModFileInfoVm.InstallStatus.NotStarted;
            fileInfoVm.ArchiveFile = null;
            fileInfoVm.DownloadProgress = 0;
        }
    }

    /// <summary>判断指定文件当前能否开始安装（同一时间只允许一个文件安装）。</summary>
    private bool CanInstall(ModFileInfoVm? fileInfoVm)
    {
        if (fileInfoVm is null)
            return false;

        // 已有其他文件正在安装时，禁止并发安装
        var anyOtherInstalling = ModFileInfos.Any(x =>
            fileInfoVm.FileId != x.FileId && x.Status == ModFileInfoVm.InstallStatus.Installing);

        var canInstall = IsNotBusy && !fileInfoVm.IsBusy &&
                         fileInfoVm.Status == ModFileInfoVm.InstallStatus.Downloaded &&
                         !anyOtherInstalling && fileInfoVm.ArchiveFile is not null;

        return canInstall;
    }


    /// <summary>
    /// 解压已下载的压缩包并调用安装器完成安装；安装结果（成功/取消/出错）决定文件项的最终状态。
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
                // 解压到临时目录；离开 using 作用域时会自动删除该临时目录
                using var scratchDirectory = PathProvider.CreateTempDirectory();

                var modFolder = ArchiveService.ExtractArchive(fileInfoVm.ArchiveFile!.FullName,
                    scratchDirectory.FullName);

                // 归档文件夹名按约定由分隔符分为 4 段，段数不符则视为非法命名
                var archiveNameSections = Path.GetFileName(modFolder.Name).Split(ModArchiveRepository.Separator);
                if (archiveNameSections.Length != 4)
                    throw new InvalidArchiveNameFormatException();

                var modFolderName = archiveNameSections[0];
                var modFolderExt = Path.GetExtension(modFolder.Name);

                var modFolderParent = modFolder.Parent!;

                // 将模组文件夹移动到独立的 ArchiveRoot 目录，使安装器只看到唯一的模组根目录
                var zipRoot = Directory.CreateDirectory(Path.Combine(modFolderParent.FullName, "ArchiveRoot"));

                modFolder.MoveTo(Path.Combine(zipRoot.FullName, $"{modFolderName}{modFolderExt}"));

                var modUrl = _modPageInfo?.ModPageUrl;

                // 安装过程交互式（需用户确认选项），任务在窗口关闭后才会完成
                using var task = await ModInstallerService.StartModInstallationAsync(zipRoot, _characterModList,
                    setup: options =>
                    {
                        options.ModUrl = modUrl;
                    }).ConfigureAwait(false);

                return await task.WaitForCloseAsync(_ct).ConfigureAwait(false);
            }, _ct);

            // 安装器报错时，把原始异常包在内部异常中一并抛出，便于日志定位
            if (result.CloseReason == CloseRequestedArgs.CloseReasons.Error)
            {
                if (result.Exception is not null)
                {
                    throw new Exception("An error occured during mod install, see logs and inner exception",
                        result.Exception);
                }

                throw new Exception("An error occured during mod install, see logs");
            }

            // 用户取消安装：保留已下载的压缩包，允许再次安装
            if (result.CloseReason == CloseRequestedArgs.CloseReasons.Canceled)
            {
                fileInfoVm.Status = ModFileInfoVm.InstallStatus.Downloaded;
                return;
            }

            fileInfoVm.Status = ModFileInfoVm.InstallStatus.Installed;
        }
        catch (TaskCanceledException)
        {
            // 窗口级取消：回退到已下载状态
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