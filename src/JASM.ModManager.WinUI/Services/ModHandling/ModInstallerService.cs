using CommunityToolkit.WinUI;
using JASM.ModManager.Core.Contracts.Entities;
using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.Entities.Mods.Contract;
using JASM.ModManager.Core.Entities.Mods.SkinMod;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.Helpers;
using JASM.ModManager.Core.Services;
using JASM.ModManager.WinUI.Contracts.Services;
using JASM.ModManager.WinUI.Models;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using System.Diagnostics.CodeAnalysis;

namespace JASM.ModManager.WinUI.Services.ModHandling;

/// <summary>
/// 模组安装服务：在 UI 线程上打开安装窗口，并返回用于跟踪安装过程的监视器。
/// </summary>
public class ModInstallerService(IModInstallerWindowFactory modInstallerWindowFactory,
    IUiDispatcher uiDispatcher)
{
    private IModInstallerWindowFactory ModInstallerWindowFactory { get; } = modInstallerWindowFactory;

    private readonly IUiDispatcher _uiDispatcher = uiDispatcher;

    /// <summary>开始安装指定文件夹中的模组，并打开安装窗口。</summary>
    /// <param name="modFolder">待安装的模组文件夹。</param>
    /// <param name="modList">目标模组列表。</param>
    /// <param name="inGameSkin">目标游戏内皮肤，可为空。</param>
    /// <param name="setup">在创建窗口前配置安装选项的回调。</param>
    /// <returns>安装监视器，可用于等待安装完成。</returns>
    public async Task<InstallMonitor> StartModInstallationAsync(DirectoryInfo modFolder, ICharacterModList modList,
        ICharacterSkin? inGameSkin = null, Action<InstallOptions>? setup = null)
    {
        ArgumentNullException.ThrowIfNull(modFolder);
        ArgumentNullException.ThrowIfNull(modList);


        if (inGameSkin is not null && modList.Character is not ICharacter)
            throw new ArgumentException("The mod list must be a character mod list if inGameSkin is not null");

        // 窗口创建必须在 UI 线程执行；若当前线程没有 DispatcherQueue，则回退到主窗口的队列
        var dispatcherQueue = DispatcherQueue.GetForCurrentThread() ?? _uiDispatcher.Queue;

        var modOptions = new InstallOptions();
        setup?.Invoke(modOptions);


        var monitor =
            await dispatcherQueue.EnqueueAsync(() => InternalStartAsync(modFolder, modList, inGameSkin, modOptions));

        return monitor;
    }

    /// <summary>在 UI 线程上创建安装窗口并包装为监视器。</summary>
    private async Task<InstallMonitor> InternalStartAsync(DirectoryInfo modFolder, ICharacterModList modList,
        ICharacterSkin? inGameSkin = null, InstallOptions? options = null)
    {
        var modInstallerWindow =
            await ModInstallerWindowFactory.CreateAsync(modList, modFolder, inGameSkin, options);

        return new InstallMonitor(modInstallerWindow);
    }
}

/// <summary>安装选项。</summary>
public class InstallOptions
{
    /// <summary>模组来源地址（如 GameBanana 页面）。</summary>
    public Uri? ModUrl { get; set; }
    /// <summary>要更新的已有模组 Id；为空表示安装新模组。</summary>
    public Guid? ExistingModIdToUpdate { get; set; }
}

/// <summary>安装监视器：将安装窗口的关闭事件转换为可等待的任务。</summary>
public sealed class InstallMonitor : IDisposable
{
    private readonly TaskCompletionSource<CloseRequestedArgs> _taskCompletionSource = new();
    private readonly IModInstallerWindow _modInstallerWindow;
    private CancellationTokenRegistration? _cancellationTokenRegistration;

    /// <summary>安装流程任务，在窗口关闭时完成。</summary>
    public Task Task => _taskCompletionSource.Task;

    /// <summary>包装指定安装窗口。</summary>
    /// <param name="modInstallerWindow">要监视的安装窗口。</param>
    public InstallMonitor(IModInstallerWindow modInstallerWindow)
    {
        _modInstallerWindow = modInstallerWindow;

        _modInstallerWindow.CloseRequested += (_, e) => _taskCompletionSource.TrySetResult(e);

        // 窗口未经 CloseRequested 就直接关闭时，视为用户取消
        _modInstallerWindow.Closed += (_, _) =>
        {
            if (!_taskCompletionSource.Task.IsCompleted)
                _taskCompletionSource.TrySetResult(new CloseRequestedArgs(CloseRequestedArgs.CloseReasons.Canceled));
        };
    }

    /// <summary>等待安装窗口关闭。</summary>
    /// <param name="cancellationToken">取消令牌；取消时会关闭安装窗口。</param>
    /// <returns>窗口关闭原因。</returns>
    public Task<CloseRequestedArgs> WaitForCloseAsync(CancellationToken? cancellationToken = null)
    {
        if (cancellationToken is not null)
            _cancellationTokenRegistration = cancellationToken.Value.Register(() =>
            {
                if (!_taskCompletionSource.Task.IsCompleted)
                {
                    _taskCompletionSource.TrySetCanceled();
                    _modInstallerWindow.Close();
                }
            });

        return _taskCompletionSource.Task;
    }

    /// <summary>释放取消令牌注册。</summary>
    public void Dispose()
    {
        _cancellationTokenRegistration?.Dispose();
        _cancellationTokenRegistration = null;
    }
}

/// <summary>
/// 单次模组安装上下文：锁定源文件夹以防止安装过程中被修改，并提供重命名、去重、写入设置等操作。
/// </summary>
public sealed class ModInstallation : IDisposable
{
    private readonly ILogger<ModInstallation> _logger;
    private readonly ModCrawlerService _modCrawlerService;
    private readonly ISkinManagerService _skinManagerService;
    private readonly IAppPathProvider _pathProvider;

    private ICharacterModList DestinationModList { get; }
    private DirectoryInfo OriginalModFolder { get; }
    private readonly List<FileStream> _lockedFiles = new();

    private FileInfo? _jasmConfigFile;
    /// <summary>当前模组根目录。</summary>
    public DirectoryInfo ModFolder { get; private set; }
    private DirectoryInfo? _shaderFixesFolder;

    // TODO: Enable later
    private List<FileInfo> _shaderFixesFiles = new();


    private ModInstallation(DirectoryInfo originalModFolder, ICharacterModList destinationModList,
        ILogger<ModInstallation> logger, ModCrawlerService modCrawlerService,
        ISkinManagerService skinManagerService, IAppPathProvider pathProvider)
    {
        _logger = logger;
        _modCrawlerService = modCrawlerService;
        _skinManagerService = skinManagerService;
        _pathProvider = pathProvider;
        OriginalModFolder = originalModFolder;
        DestinationModList = destinationModList;
        SetRootModFolder(originalModFolder);
        LockFiles();
    }

    /// <summary>以读写方式打开源文件夹中所有文件，使安装期间外部无法修改或删除它们。</summary>
    private void LockFiles()
    {
        foreach (var fileInfo in OriginalModFolder.GetFiles("*", SearchOption.AllDirectories))
        {
            var fileStream = fileInfo.Open(FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
            _lockedFiles.Add(fileStream);
        }
    }

    // 锁定模组文件夹
    /// <summary>创建安装上下文并锁定源文件夹。</summary>
    /// <param name="modFolder">源模组文件夹。</param>
    /// <param name="destinationModList">目标模组列表。</param>
    /// <param name="logger">日志记录器。</param>
    /// <param name="modCrawlerService">用于扫描模组目录的服务。</param>
    /// <param name="skinManagerService">模组管理服务。</param>
    /// <param name="pathProvider">应用路径提供者。</param>
    public static ModInstallation Start(DirectoryInfo modFolder, ICharacterModList destinationModList,
        ILogger<ModInstallation> logger, ModCrawlerService modCrawlerService,
        ISkinManagerService skinManagerService, IAppPathProvider pathProvider)
    {
        return new ModInstallation(modFolder, destinationModList, logger, modCrawlerService,
            skinManagerService, pathProvider);
    }

    /// <summary>设置模组根目录，并重新定位 JASM 配置文件。</summary>
    /// <param name="newRootFolder">新的模组根目录。</param>
    [MemberNotNull(nameof(ModFolder))]
    public void SetRootModFolder(DirectoryInfo newRootFolder)
    {
        if (newRootFolder.FullName == _shaderFixesFolder?.FullName)
            throw new ArgumentException("The new root folder is the same as the current shader fixes folder");

        if (!newRootFolder.Exists)
            throw new DirectoryNotFoundException($"The folder {newRootFolder.FullName} does not exist");

        ModFolder = new DirectoryInfo(newRootFolder.FullName);
        _jasmConfigFile = _modCrawlerService.GetFirstJasmConfigFileAsync(ModFolder, false);
    }

    /// <summary>设置 ShaderFixes 文件夹（目前功能尚未启用，方法直接返回）。</summary>
    /// <param name="shaderFixesFolder">ShaderFixes 文件夹。</param>
    public void SetShaderFixesFolder(DirectoryInfo shaderFixesFolder)
    {
        // TODO: 后续版本再启用；当前立即返回，下方代码为不可达代码
#pragma warning disable CS0162 // Unreachable code detected
        return;

        if (shaderFixesFolder.FullName == ModFolder.FullName)
            throw new ArgumentException("The new shader fixes folder is the same as the current root folder");

        if (!shaderFixesFolder.Exists)
            throw new DirectoryNotFoundException($"The folder {shaderFixesFolder.FullName} does not exist");

        _shaderFixesFiles.Clear();
        _shaderFixesFiles.AddRange(shaderFixesFolder.GetFiles("*.txt", SearchOption.TopDirectoryOnly));
        _shaderFixesFolder = shaderFixesFolder;
#pragma warning restore CS0162 // Unreachable code detected
    }


    /// <summary>
    /// 自动推断模组根目录：优先使用 JASM 配置文件所在目录，其次使用合并后的 ini 文件所在目录，
    /// 最后取源文件夹的第一个子文件夹。
    /// </summary>
    /// <returns>推断出的根目录；无法推断时返回 <see langword="null"/>。</returns>
    public DirectoryInfo? AutoSetModRootFolder()
    {
        var jasmConfigFile = _modCrawlerService.GetFirstJasmConfigFileAsync(OriginalModFolder);
        DirectoryInfo? modRootFolder = null;
        if (jasmConfigFile is not null)
        {
            modRootFolder = new DirectoryInfo(jasmConfigFile.DirectoryName!);
        }
        else
        {
            var mergedIniFile = _modCrawlerService.GetMergedIniFile(OriginalModFolder);
            if (mergedIniFile is not null)
                modRootFolder = new DirectoryInfo(mergedIniFile.DirectoryName!);
        }

        // 没有配置文件时，回退到第一个子文件夹（压缩包通常套一层目录）
        modRootFolder ??= OriginalModFolder.EnumerateDirectories().FirstOrDefault();


        if (modRootFolder is null)
            return null;

        SetRootModFolder(modRootFolder);
        return modRootFolder;
    }

    /// <summary>自动查找并设置 ShaderFixes 文件夹。</summary>
    /// <returns>找到的 ShaderFixes 文件夹；未找到时返回 <see langword="null"/>。</returns>
    public DirectoryInfo? AutoSetShaderFixesFolder()
    {
        var shaderFixesFolder = _modCrawlerService.GetShaderFixesFolder(OriginalModFolder);
        if (shaderFixesFolder is null)
            return null;

        SetShaderFixesFolder(shaderFixesFolder);
        return shaderFixesFolder;
    }

    /// <summary>尝试读取模组设置；读取失败时重新加锁并返回 <see langword="null"/>。</summary>
    /// <returns>模组设置；无配置文件或读取失败时返回 <see langword="null"/>。</returns>
    public async Task<ModSettings?> TryReadModSettingsAsync()
    {
        if (_jasmConfigFile is null)
            return null;

        // 读取前先释放配置文件锁，否则无法读取
        await RemoveJasmConfigFileLockAsync().ConfigureAwait(false);
        try
        {
            return await SkinModSettingsManager.ReadSettingsAsync(_jasmConfigFile.FullName);
        }
        catch (Exception)
        {
            // ignored
        }

        // 读取失败，重新加锁后返回
        LockJasmConfigFile();
        return null;
    }

    /// <summary>检查目标列表中是否已存在同名模组文件夹。</summary>
    /// <returns>重名的模组；无重名时返回 <see langword="null"/>。</returns>
    public ISkinMod? AnyDuplicateName()
    {
        var skinEntries = DestinationModList.Mods;


        foreach (var skinEntry in skinEntries)
        {
            if (ModFolderHelpers.FolderNameEquals(skinEntry.Mod.Name, ModFolder.Name))
                return skinEntry.Mod;
        }

        return null;
    }

    /// <summary>重命名已存在的重名模组，并同时添加新模组。</summary>
    /// <param name="options">新模组的添加选项。</param>
    /// <param name="dupeMod">已存在的重名模组。</param>
    /// <param name="dupeModNewFolderName">重名模组的新文件夹名。</param>
    /// <param name="dupeModNewCustomName">重名模组的新自定义名称，可为空。</param>
    /// <returns>新添加的模组。</returns>
    public async Task<ISkinMod> RenameAndAddAsync(AddModOptions options, ISkinMod dupeMod,
        string dupeModNewFolderName, string? dupeModNewCustomName = null)
    {
        if (dupeModNewFolderName.IsNullOrEmpty() && options.NewModFolderName.IsNullOrEmpty())
            throw new ArgumentException("The new mod folder name and old folder name cannot be null or empty");

        if (ModFolderHelpers.FolderNameEquals(dupeModNewFolderName, options.NewModFolderName!))
            throw new ArgumentException("The new mod folder name and old folder name cannot be the same");

        ReleaseLockedFiles();

        var skinMod = await CreateSkinModWithOptionsAsync(options);
        var newModRenamed = false;
        if (!options.NewModFolderName.IsNullOrEmpty() &&
            !ModFolderHelpers.FolderNameEquals(skinMod.Name, options.NewModFolderName))
        {
            // 需要改名：先复制到临时目录再重命名，避免直接修改源目录
            var tmpFolder = _pathProvider.CreateTempDirectory();
            skinMod = await SkinMod.CreateModAsync(skinMod.CopyTo(tmpFolder.FullName).FullPath).ConfigureAwait(false);
            skinMod.Rename(options.NewModFolderName);
            newModRenamed = true;
        }

        if (!dupeModNewFolderName.IsNullOrEmpty() &&
            !ModFolderHelpers.FolderNameEquals(dupeMod.Name, dupeModNewFolderName))
        {
            DestinationModList.RenameMod(dupeMod, dupeModNewFolderName);
        }

        // 为重名模组设置新的自定义名称
        if (!dupeModNewCustomName.IsNullOrEmpty())
        {
            var dupeModSettings = await dupeMod.Settings.ReadSettingsAsync().ConfigureAwait(false);

            await dupeMod.Settings
                .SaveSettingsAsync(
                    dupeModSettings.DeepCopyWithProperties(customName: NewValue<string?>.Set(dupeModNewCustomName)))
                .ConfigureAwait(false);
        }

        _skinManagerService.AddMod(skinMod, DestinationModList, newModRenamed);
        return skinMod;
    }


    /// <summary>用新模组替换已存在的重名模组。</summary>
    /// <param name="dupeMod">要被替换的模组。</param>
    /// <param name="options">新模组的添加选项。</param>
    /// <returns>新添加的模组。</returns>
    public async Task<ISkinMod> AddAndReplaceAsync(ISkinMod dupeMod, AddModOptions? options = null)
    {
        ReleaseLockedFiles();
        var skinMod = await CreateSkinModWithOptionsAsync(options).ConfigureAwait(false);
        try
        {
            DestinationModList.DeleteModBySkinEntryId(dupeMod.Id);
        }
        catch (DirectoryNotFoundException)
        {
            // 旧模组文件夹已不存在，忽略即可
        }

        return _skinManagerService.AddMod(skinMod, DestinationModList);
    }

    /// <summary>将模组添加到目标模组列表。</summary>
    /// <param name="options">添加选项。</param>
    /// <returns>新添加的模组。</returns>
    public async Task<ISkinMod> AddModAsync(AddModOptions? options = null)
    {
        if (AnyDuplicateName() is not null)
            throw new InvalidOperationException("There is already a mod with the same name");

        ReleaseLockedFiles();
        var skinMod = await CreateSkinModWithOptionsAsync(options);

        return _skinManagerService.AddMod(skinMod, DestinationModList);
    }

    /// <summary>创建模组对象，并根据选项写入模组设置（名称、作者、图片、来源等）。</summary>
    private async Task<ISkinMod> CreateSkinModWithOptionsAsync(AddModOptions? options = null)
    {
        await RemoveJasmConfigFileLockAsync().ConfigureAwait(false);

        var skinMod = await SkinMod.CreateModAsync(ModFolder, true).ConfigureAwait(false);

        if (options is null)
            return skinMod;

        var settings = new ModSettings(
            id: skinMod.Id,
            customName: options.ModName,
            imagePath: options.ModImage,
            author: options.Author,
            modUrl: Uri.TryCreate(options.ModUrl, UriKind.Absolute, out var modUrl) ? modUrl : null,
            description: options.Description,
            dateAdded: DateTime.Now
        );
        await skinMod.Settings.SaveSettingsAsync(settings, new SaveSettingsOptions { DeleteOldImage = false })
            .ConfigureAwait(false);
        return skinMod;
    }

    /// <summary>释放对 JASM 配置文件的锁，以便后续读取或修改。</summary>
    private async Task RemoveJasmConfigFileLockAsync()
    {
        if (_jasmConfigFile is not null)
        {
            _jasmConfigFile.Refresh();
            var jasmFs = _lockedFiles.FirstOrDefault(file =>
                file.Name.Equals(_jasmConfigFile.FullName, StringComparison.OrdinalIgnoreCase));

            if (jasmFs is not null)
            {
                await jasmFs.DisposeAsync().ConfigureAwait(false);
                _lockedFiles.Remove(jasmFs);
            }
        }
    }

    /// <summary>重新对 JASM 配置文件加锁。</summary>
    private void LockJasmConfigFile()
    {
        if (_jasmConfigFile is not null)
        {
            _jasmConfigFile.Refresh();
            if (!_jasmConfigFile.Exists)
                return;

            var jasmFs = _jasmConfigFile.Open(FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
            _lockedFiles.Add(jasmFs);
        }
    }

    /// <summary>释放全部文件锁。</summary>
    private void ReleaseLockedFiles()
    {
        foreach (var fileStream in _lockedFiles.ToArray())
        {
            fileStream.Dispose();
            _lockedFiles.Remove(fileStream);
        }

        _logger.LogDebug("Released locked files, {time}", DateTime.Now);
    }

    /// <summary>释放所有文件锁。</summary>
    public void Dispose()
    {
        ReleaseLockedFiles();
    }
}

/// <summary>添加模组时可选的元数据。</summary>
public record AddModOptions
{
    /// <summary>新的模组文件夹名称。</summary>
    public string? NewModFolderName { get; set; }
    /// <summary>模组自定义名称。</summary>
    public string? ModName { get; set; }
    /// <summary>模组预览图。</summary>
    public Uri? ModImage { get; set; }
    /// <summary>模组来源地址。</summary>
    public string? ModUrl { get; set; }
    /// <summary>作者。</summary>
    public string? Author { get; set; }
    /// <summary>描述。</summary>
    public string? Description { get; set; }
}