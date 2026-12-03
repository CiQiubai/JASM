using JASM.ModManager.Core.Contracts.Entities;
using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.Services;
using JASM.ModManager.WinUI.Contracts.Services;
using JASM.ModManager.WinUI.Services.AppManagement;
using Microsoft.Extensions.Logging;
using Windows.Storage;
using Windows.Win32;
using Windows.Win32.Media.Audio;
using static JASM.ModManager.WinUI.Services.ModHandling.ModDragAndDropService.DragAndDropFinishedArgs;

namespace JASM.ModManager.WinUI.Services.ModHandling;

/// <summary>
/// 拖放服务：处理从资源管理器/7zip 拖入的文件夹与文件，转交给安装服务。
/// </summary>
public class ModDragAndDropService
{
    private readonly ILanguageLocalizer _localizer;
    private readonly ILogger<ModDragAndDropService> _logger;
    private readonly IUiDispatcher _uiDispatcher;
    private readonly ModInstallerService _modInstallerService;
    private readonly IWindowManagerService _windowManagerService;
    private readonly IGbModPageWindowFactory _gbModPageWindowFactory;
    private readonly IAppPathProvider _pathProvider;


    private readonly Notifications.NotificationManager _notificationManager;

    /// <summary>拖放处理完成时触发。</summary>
    public event EventHandler<DragAndDropFinishedArgs>? DragAndDropFinished;

    /// <summary>创建拖放服务。</summary>
    /// <param name="notificationManager">通知管理器。</param>
    /// <param name="modInstallerService">模组安装服务。</param>
    /// <param name="windowManagerService">窗口管理器，用于判断是否已有安装窗口。</param>
    /// <param name="gbModPageWindowFactory">GameBanana 模组页窗口工厂。</param>
    /// <param name="pathProvider">应用路径提供者，用于获取临时目录。</param>
    /// <param name="localizer">语言本地化器。</param>
    /// <param name="logger">日志记录器。</param>
    /// <param name="uiDispatcher">UI 线程调度接缝。</param>
    public ModDragAndDropService(Notifications.NotificationManager notificationManager,
        ModInstallerService modInstallerService, IWindowManagerService windowManagerService,
        IGbModPageWindowFactory gbModPageWindowFactory, IAppPathProvider pathProvider,
        ILanguageLocalizer localizer, ILogger<ModDragAndDropService> logger, IUiDispatcher uiDispatcher)
    {
        _notificationManager = notificationManager;
        _modInstallerService = modInstallerService;
        _windowManagerService = windowManagerService;
        _gbModPageWindowFactory = gbModPageWindowFactory;
        _pathProvider = pathProvider;
        _localizer = localizer;
        _logger = logger;
        _uiDispatcher = uiDispatcher;
    }

    // 从 7zip 直接拖放的行为非常怪异：7zip 通常会在我们复制之前就删除临时文件，
    // 有时只复制了几个文件夹，有时只复制了单个文件，甚至会导致应用崩溃。
    // 因此这里先把源目录“搬走”再复制，代码较乱但可用。
    /// <summary>处理拖放的存储项（文件夹或压缩文件）并开始安装模组。</summary>
    /// <param name="modList">目标角色的模组列表。</param>
    /// <param name="storageItems">拖放的存储项集合。</param>
    /// <returns>安装监视器；无法安装时返回 <see langword="null"/>。</returns>
    public async Task<InstallMonitor?> AddStorageItemFoldersAsync(
        ICharacterModList modList, IReadOnlyList<IStorageItem>? storageItems)
    {
        if (storageItems is null || !storageItems.Any())
        {
            _logger.LogWarning("Drag and drop files called with null/0 storage items.");
            return null;
        }


        // 目前只支持一次拖放一个项目
        if (storageItems.Count > 1)
        {
            _notificationManager.ShowNotification(
                _localizer.GetLocalizedStringOrDefault("/Notifications/DragAndDropCalledWithMoreThanOneStorageItemThisIsCurrentlyNo", "Drag and drop called with more than one storage item, this is currently not supported"), "",
                TimeSpan.FromSeconds(5));
            return null;
        }

        // 同一角色已有安装窗口时，激活该窗口并提示先完成安装
        if (_windowManagerService.GetWindow(modList) is { } window)
        {
            _notificationManager.ShowNotification(
                $"Please finish adding the mod for '{modList.Character.DisplayName}' first",
                $"JASM does not support multiple mod installs for the same character",
                TimeSpan.FromSeconds(8));

            PInvoke.PlaySound("SystemAsterisk", null,
                SND_FLAGS.SND_ASYNC | SND_FLAGS.SND_ALIAS | SND_FLAGS.SND_NODEFAULT);

            _uiDispatcher.TryEnqueue(() => window.Activate());
            return null;
        }

        var storageItem = storageItems.FirstOrDefault();

        InstallMonitor? installMonitor;
        // 拖入的是单个文件（如压缩包），交给扫描器解压后再安装
        if (storageItem is StorageFile)
        {
            var scanner = new DragAndDropScanner(_pathProvider);
            var extractResult = scanner.ScanAndGetContents(storageItem.Path);


            installMonitor = await _modInstallerService.StartModInstallationAsync(
                new DirectoryInfo(extractResult.ExtractedFolder.FullPath), modList);

            return installMonitor;
        }

        if (storageItem is not StorageFolder sourceFolder)
        {
            _logger.LogInformation("Unknown storage item type from drop: {StorageItemType}", storageItem?.GetType());
            return null;
        }

        // 此处不释放临时目录：拖放处理返回后，安装监视器仍需继续读取该文件夹。
        var scratchDirectory = _pathProvider.CreateTempDirectory();
        var destDirectoryInfo = new DirectoryInfo(Path.Combine(scratchDirectory.FullName, storageItem.Name));


        _logger.LogDebug("Source destination folder for drag and drop: {Source}", sourceFolder.Path);
        _logger.LogDebug("Copying folder {FolderName} to {DestinationFolder}", sourceFolder.Path, destDirectoryInfo.FullName);


        var sourceFolderPath = sourceFolder.Path;


        if (sourceFolderPath is null)
        {
            _logger.LogWarning("Source folder path is null, skipping.");
            return null;
        }

        var tmpFolder = _pathProvider.SystemTempDirectory;

        Action<StorageFolder, StorageFolder> recursiveCopy = null!;

        // 源路径位于系统临时目录说明是 7zip 解压出来的，需要使用特殊的复制逻辑
        if (sourceFolderPath.StartsWith(tmpFolder, StringComparison.OrdinalIgnoreCase)) // Is 7zip
        {
            destDirectoryInfo = new DirectoryInfo(Path.Combine(scratchDirectory.FullName, sourceFolder.Name));
            recursiveCopy = RecursiveCopy7z;
        }
        else
        {
            destDirectoryInfo = new DirectoryInfo(Path.Combine(scratchDirectory.FullName, sourceFolder.Name));
            recursiveCopy = RecursiveCopy;
        }

        destDirectoryInfo.Create();

        try
        {
            recursiveCopy.Invoke(sourceFolder,
                await StorageFolder.GetFolderFromPathAsync(destDirectoryInfo.FullName));
        }
        catch (Exception)
        {
            // 复制失败时清理不完整的临时目录，避免残留半成品
            Directory.Delete(destDirectoryInfo.FullName);
            throw;
        }

        installMonitor = await _modInstallerService.StartModInstallationAsync(destDirectoryInfo.Parent!, modList)
            .ConfigureAwait(false);
        DragAndDropFinished?.Invoke(this, new DragAndDropFinishedArgs(new List<ExtractPaths>()));
        return installMonitor;
    }

    // ReSharper disable once InconsistentNaming
    /// <summary>
    /// 7zip 专用复制：把源目录的父目录整体移动到临时目录（避免 7zip 删除源文件），再复制其中的模组文件夹。
    /// </summary>
    /// <param name="sourceFolder">7zip 解压出的源文件夹。</param>
    /// <param name="destinationFolder">目标文件夹。</param>
    private void RecursiveCopy7z(StorageFolder sourceFolder, StorageFolder destinationFolder)
    {
        var tmpFolder = _pathProvider.TempDirectory;
        Directory.CreateDirectory(tmpFolder);
        var parentDir = new DirectoryInfo(Path.GetDirectoryName(sourceFolder.Path)!);
        // 先整体移动父目录，防止 7zip 在我们复制期间删除文件
        parentDir.MoveTo(Path.Combine(tmpFolder, Guid.NewGuid().ToString("N")));

        var modDir = parentDir.EnumerateDirectories().FirstOrDefault();

        // 压缩包内没有文件夹（只有散文件）时视为无效模组
        if (modDir is null)
        {
            throw new DirectoryNotFoundException("No valid mod folder found in archive. Loose files are ignored");
        }

        RecursiveCopy(StorageFolder.GetFolderFromPathAsync(modDir.FullName).GetAwaiter().GetResult(),
            destinationFolder);
    }

    /// <summary>递归复制文件夹及其所有子文件夹与文件。</summary>
    /// <param name="sourceFolder">源文件夹。</param>
    /// <param name="destinationFolder">目标文件夹。</param>
    private void RecursiveCopy(StorageFolder sourceFolder, StorageFolder destinationFolder)
    {
        if (sourceFolder == null || destinationFolder == null)
            throw new ArgumentNullException("Source and destination folders cannot be null.");

        var sourceDir = new DirectoryInfo(sourceFolder.Path);

        // 复制文件
        foreach (var file in sourceDir.GetFiles())
        {
            _logger.LogDebug("Copying file {FileName} to {DestinationFolder}", file.FullName, destinationFolder.Path);
            if (!File.Exists(file.FullName))
            {
                _logger.LogWarning("File {FileName} does not exist.", file.FullName);
                continue;
            }

            file.CopyTo(Path.Combine(destinationFolder.Path, file.Name), true);
        }
        // 递归复制子文件夹

        foreach (var subFolder in sourceDir.GetDirectories())
        {
            _logger.LogDebug("Copying subfolder {SubFolderName} to {DestinationFolder}", subFolder.FullName,
                destinationFolder.Path);
            if (!Directory.Exists(subFolder.FullName))
            {
                _logger.LogWarning("Subfolder {SubFolderName} does not exist.", subFolder.FullName);
                continue;
            }

            var newSubFolder = new DirectoryInfo(Path.Combine(destinationFolder.Path, subFolder.Name));
            newSubFolder.Create();
            RecursiveCopy(StorageFolder.GetFolderFromPathAsync(subFolder.FullName).GetAwaiter().GetResult(),
                StorageFolder.GetFolderFromPathAsync(newSubFolder.FullName).GetAwaiter().GetResult());
        }
    }


    /// <summary>打开指定 URL 对应的 GameBanana 模组页窗口（每个角色只开一个）。</summary>
    /// <param name="modList">目标角色的模组列表。</param>
    /// <param name="uri">模组页地址。</param>
    public async Task AddModFromUrlAsync(ICharacterModList modList, Uri uri)
    {
        var windowKey = $"ModPage_{modList.Character.InternalName}";
        // 该角色的模组页窗口已存在时，直接激活已有窗口
        if (_windowManagerService.GetWindow(windowKey) is { } window)
        {
            PInvoke.PlaySound("SystemAsterisk", null,
                SND_FLAGS.SND_ASYNC | SND_FLAGS.SND_ALIAS | SND_FLAGS.SND_NODEFAULT);

            _uiDispatcher.TryEnqueue(() => window.Activate());
            return;
        }


        var modWindow = _gbModPageWindowFactory.Create(uri, modList.Character, windowKey);
        await Task.Delay(100); // 等待窗口创建完成后再置前
        modWindow.BringToFront();
    }

    /// <summary>拖放完成事件参数。</summary>
    public class DragAndDropFinishedArgs : EventArgs
    {
        /// <summary>创建事件参数。</summary>
        /// <param name="extractResults">解压结果集合。</param>
        public DragAndDropFinishedArgs(IReadOnlyCollection<ExtractPaths> extractResults)
        {
            ExtractResults = extractResults;
        }

        /// <summary>解压结果集合。</summary>
        public IReadOnlyCollection<ExtractPaths> ExtractResults { get; }

        /// <summary>解压路径信息。</summary>
        public record ExtractPaths
        {
            /// <summary>创建解压路径信息，并保证解压目录路径以目录分隔符结尾。</summary>
            /// <param name="sourcePath">源路径。</param>
            /// <param name="extractedFolderPath">解压后的文件夹路径。</param>
            public ExtractPaths(string sourcePath, string extractedFolderPath)
            {
                SourcePath = sourcePath;
                ExtractedFolderPath = Path.EndsInDirectorySeparator(extractedFolderPath)
                    ? extractedFolderPath
                    : extractedFolderPath + Path.DirectorySeparatorChar;
            }

            /// <summary>源路径。</summary>
            public string SourcePath { get; init; }
            /// <summary>解压后的文件夹路径。</summary>
            public string ExtractedFolderPath { get; init; }

            /// <summary>解构为源路径与解压目录路径。</summary>
            public void Deconstruct(out string SourcePath, out string ExtractedFolderPath)
            {
                SourcePath = this.SourcePath;
                ExtractedFolderPath = this.ExtractedFolderPath;
            }
        }
    }
}