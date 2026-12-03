#if DEBUG
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
#endif
using System.Collections.Concurrent;
using System.Text.Json;
using JASM.ModManager.Core.Contracts.Entities;
using JASM.ModManager.Core.Contracts.Results;
using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.Entities;
using JASM.ModManager.Core.Entities.Mods;
using JASM.ModManager.Core.Entities.Mods.SkinMod;
using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.GamesService.Models;
using JASM.ModManager.Core.Helpers;
using Microsoft.Extensions.Logging;
using static JASM.ModManager.Core.Contracts.Results.RefreshResult;

namespace JASM.ModManager.Core.Services;

/// <summary>
/// 皮肤（模组）管理服务：扫描并跟踪磁盘上的模组、刷新模组列表、在角色之间转移模组、
/// 导出模组以及整理模组目录结构。
/// </summary>
public sealed class SkinManagerService : ISkinManagerService
{
    private readonly ILogger<SkinManagerService> _logger;
    private readonly ILoggerFactory _loggerFactory;
    private readonly TimeProvider _timeProvider;

    private readonly IGameService _gameService;
    private readonly ModCrawlerService _modCrawlerService;

    private DirectoryInfo _unloadedModsFolder = null!;
    private DirectoryInfo _activeModsFolder = null!;
    private DirectoryInfo? _threeMigotoFolder;

    private FileSystemWatcher _userIniWatcher = null!;

    private readonly List<ICharacterModList> _characterModLists = new();

    /// <summary>3DMigoto 根目录；未配置时返回空字符串。</summary>
    public string ThreeMigotoRootfolder => _threeMigotoFolder?.FullName ?? string.Empty;

    /// <summary>所有已启用的角色模组列表（只读快照）。</summary>
    public IReadOnlyCollection<ICharacterModList> CharacterModLists
    {
        get
        {
            // 必须复制一份再返回：AsReadOnly() 只是活视图，调用方在锁外枚举时
            // 仍可能遇到集合被并发修改而抛 InvalidOperationException。
            lock (_modListLock)
            {
                return _characterModLists.ToList().AsReadOnly();
            }
        }
    }


    private readonly Lock _modListLock = new();

    /// <summary>服务是否已完成初始化。</summary>
    public bool IsInitialized { get; private set; }

    /// <summary>
    /// 创建皮肤管理服务。
    /// </summary>
    /// <param name="gameService">提供角色、分类等游戏元数据的服务。</param>
    /// <param name="modCrawlerService">用于从路径推断所属角色的爬取服务。</param>
    /// <param name="loggerFactory">日志工厂。</param>
    /// <param name="timeProvider">时间提供者，未提供时使用系统时间。</param>
    public SkinManagerService(
        IGameService gameService,
        ModCrawlerService modCrawlerService,
        ILoggerFactory loggerFactory,
        TimeProvider? timeProvider = null)
    {
        _gameService = gameService;
        _modCrawlerService = modCrawlerService;
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<SkinManagerService>();
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>已卸载模组存放目录。</summary>
    public string UnloadedModsFolderPath => _unloadedModsFolder.FullName;

    /// <summary>当前生效的模组目录。</summary>
    public string ActiveModsFolderPath => _activeModsFolder.FullName;

    /// <summary>是否启用了“卸载模组”功能（配置了已卸载模组目录时为 <c>true</c>）。</summary>
    public bool UnloadingModsEnabled { get; private set; }


    // 将角色模组列表加入集合；同一角色不允许存在两个列表。
    private void AddNewModList(ICharacterModList newModList)
    {
        lock (_modListLock)
        {
            if (_characterModLists.Any(x => x.Character.InternalNameEquals(newModList.Character.InternalName)))
                throw new InvalidOperationException(
                    $"Mod list for character '{newModList.Character.DisplayName}' already exists");

            _characterModLists.Add(newModList);
        }
    }

    /// <summary>
    /// 扫描 Mods 目录下所有可修改对象的文件夹，为每个角色建立模组列表并跟踪找到的模组。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task ScanForModsAsync(CancellationToken cancellationToken = default)
    {
        _activeModsFolder.Refresh();

        var characters = _gameService.GetAllModdableObjects();

        var modsFound = new ConcurrentDictionary<Guid, ISkinMod>();


        // 并行扫描各角色目录，用并发字典记录已使用的模组 ID 以便检测重复。
        await Parallel.ForEachAsync(characters, cancellationToken, async (modObject, ct) =>
        {
            var modObjectFolder = new DirectoryInfo(GetCharacterModFolderPath(modObject));

            var characterModList =
                new CharacterModList(modObject, modObjectFolder.FullName, _loggerFactory);
            AddNewModList(characterModList);

            if (!modObjectFolder.Exists)
            {
                _logger.LogTrace("ModdableObject folder for '{Character}' does not exist", modObject.DisplayName);
                return;
            }

            foreach (var modFolder in modObjectFolder.EnumerateDirectories())
            {
                try
                {
                    var mod = await CreateModAsync(modFolder).ConfigureAwait(false);

                    if (!modsFound.TryAdd(mod.Id, mod))
                    {
                        // ID 重复时强制生成新 ID 后重新创建模组
                        mod = await SkinMod.CreateModAsync(modFolder.FullName, true, _loggerFactory)
                            .ConfigureAwait(false);
                        // 若仍然失败则跳过该模组（重新生成 ID 后又重复的概率极低）
                        if (!modsFound.TryAdd(mod.Id, mod))
                        {
                            _logger.LogError("Failed to generate new ID for mod '{ModName}', JASM will not track this mod", mod.FullPath);
                            continue;
                        }
                    }


                    characterModList.TrackMod(mod);
                }
                catch (Exception e)
                {
                    _logger.LogError(e, "Failed to initialize mod '{ModFolder}'", modFolder.FullName);
                }
            }
        }).ConfigureAwait(false);
    }

    // 创建模组；若配置文件 JSON 损坏，则将其重命名为 *.invalid 后重新生成。
    private async Task<ISkinMod> CreateModAsync(DirectoryInfo modFolder)
    {
        try
        {
            return await SkinMod.CreateModAsync(modFolder.FullName, false, _loggerFactory).ConfigureAwait(false);
        }
        catch (JsonException e)
        {
            modFolder.Refresh();

            var invalidJasmConfigFile = modFolder.EnumerateFiles(Constants.ModConfigFileName).FirstOrDefault();
            if (invalidJasmConfigFile is null)
                throw new FileNotFoundException("Could not find JASM config file", Constants.ModConfigFileName, e);


            _logger.LogError(e, "Failed to initialize mod due to invalid config file'{ModFolder}'",
                modFolder.FullName);
            _logger.LogInformation("Renaming invalid config file '{ConfigFile}' to {ConfigFile}.invalid",
                invalidJasmConfigFile.FullName, invalidJasmConfigFile.FullName);
            invalidJasmConfigFile.MoveTo(Path.Combine(modFolder.FullName,
                invalidJasmConfigFile.Name + ".invalid"));

            return await SkinMod.CreateModAsync(modFolder.FullName, false, _loggerFactory).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 重新同步模组列表与磁盘内容：跟踪新出现的模组、移除已删除的模组，
    /// 并修复同时存在启用/禁用两个文件夹的重复模组。
    /// </summary>
    /// <param name="refreshForCharacter">仅刷新指定角色（内部名）；为 <c>null</c> 时刷新全部角色。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>刷新结果，包含被移除、新增、重命名的模组以及错误信息。</returns>
    public async Task<RefreshResult> RefreshModsAsync(string? refreshForCharacter = null, CancellationToken ct = default)
    {
        var modsUntracked = new List<string>();
        var newModsFound = new List<ISkinMod>();
        var duplicateModsFound = new List<DuplicateMods>();
        var errors = new List<string>();

        foreach (var characterModList in CharacterModLists)
        {
            ct.ThrowIfCancellationRequested();
            if (refreshForCharacter is not null &&
                !characterModList.Character.InternalNameEquals(refreshForCharacter))
                continue;

            var modsDirectory = new DirectoryInfo(characterModList.AbsModsFolderPath);
            modsDirectory.Refresh();

            if (!modsDirectory.Exists)
            {
                _logger.LogDebug("RefreshModsAsync() Character mod folder for '{Character}' does not exist",
                    characterModList.Character.DisplayName);

                if (characterModList.IsCharacterFolderCreated())
                    throw new InvalidOperationException(
                        $"Character mod folder for '{characterModList.Character.DisplayName}' does not exist, but the character folder is created");

                continue;
            }

            // 先假设所有已跟踪模组都已从磁盘消失，匹配到的会从该列表中移除。
            var orphanedMods = new List<CharacterSkinEntry>(characterModList.Mods);

            foreach (var modDirectory in modsDirectory.EnumerateDirectories())
            {
                CharacterSkinEntry? mod = null;

                foreach (var x in characterModList.Mods)
                {
                    if (x.Mod.FullPath.AbsPathCompare(modDirectory.FullName)
                        &&
                        Directory.Exists(Path.Combine(characterModList.AbsModsFolderPath,
                            ModFolderHelpers.GetFolderNameWithDisabledPrefix(modDirectory.Name)))
                        &&
                        Directory.Exists(Path.Combine(characterModList.AbsModsFolderPath,
                            ModFolderHelpers.GetFolderNameWithoutDisabledPrefix(modDirectory.Name)))
                       )
                    {
                        // 重命名直到不与其他文件夹冲突，避免覆盖已有目录
                        var newName = modDirectory.Name;

                        while (Directory.Exists(Path.Combine(characterModList.AbsModsFolderPath, newName)))
                            newName = DuplicateModAffixHelper.AppendNumberAffix(newName);

                        _logger.LogWarning(
                            "Mod '{ModName}' has both enabled and disabled folders, renaming folder",
                            modDirectory.Name);

                        duplicateModsFound.Add(new DuplicateMods(x.Mod.Name, newName));
                        x.Mod.Rename(newName);
                        mod = x;
                        mod.Mod.ClearCache();
                        orphanedMods.Remove(x);
                        await TryRefreshIniPathAsync(mod.Mod, errors).ConfigureAwait(false);
                        break;
                    }

                    if (x.Mod.FullPath.AbsPathCompare(modDirectory.FullName))
                    {
                        mod = x;
                        mod.Mod.ClearCache();
                        orphanedMods.Remove(x);
                        await TryRefreshIniPathAsync(mod.Mod, errors).ConfigureAwait(false);
                        break;
                    }

                    // 已跟踪的禁用模组目录名带禁用前缀，需要带上前缀再比较
                    var disabledName = ModFolderHelpers.GetFolderNameWithDisabledPrefix(modDirectory.Name);
                    if (x.Mod.FullPath.AbsPathCompare(Path.Combine(characterModList.AbsModsFolderPath, disabledName)))
                    {
                        mod = x;
                        mod.Mod.ClearCache();
                        orphanedMods.Remove(x);
                        await TryRefreshIniPathAsync(mod.Mod, errors).ConfigureAwait(false);
                        break;
                    }
                }

                if (mod is not null)
                    continue;

                try
                {
                    var newMod = await SkinMod.CreateModAsync(modDirectory.FullName, false, _loggerFactory)
                        .ConfigureAwait(false);

                    // 新模组 ID 与已有模组冲突时重新生成 ID
                    if (GetModById(newMod.Id) is not null)
                    {
                        _logger.LogDebug("Mod '{ModName}' has ID that already exists in mod list, generating new ID",
                            newMod.Name);
                        newMod = await SkinMod.CreateModAsync(modDirectory.FullName, true, _loggerFactory)
                            .ConfigureAwait(false);
                    }


                    characterModList.TrackMod(newMod);
                    newModsFound.Add(newMod);
                    _logger.LogDebug("Found new mod '{ModName}' in '{CharacterFolder}'", newMod.Name,
                        characterModList.Character.DisplayName);
                }
                catch (Exception e)
                {
                    _logger.LogError(e, "Failed to create mod from folder '{ModFolder}'", modDirectory.FullName);
                    errors.Add(
                        $"Failed to track new mod folder: '{modDirectory.FullName}' | For character {characterModList.Character.DisplayName}");
                }
            }

            // 剩余未匹配到磁盘目录的模组视为已删除，停止跟踪
            orphanedMods.ForEach(x =>
            {
                characterModList.UnTrackMod(x.Mod);
                modsUntracked.Add(x.Mod.FullPath);
                _logger.LogDebug("Mod '{ModName}' in '{CharacterFolder}' is no longer tracked", x.Mod.Name,
                    characterModList.Character.DisplayName);
            });
            continue;

            // 刷新模组的 ini 路径缓存；Debug 下直接抛出以便定位问题，Release 下记录错误并继续。
            async Task TryRefreshIniPathAsync(ISkinMod mod, IList<string> errorList)
            {
                try
                {
                    await mod.GetModIniPathAsync().ConfigureAwait(false);
                }
#if DEBUG
                catch (Exception)
                {
                    throw;
                }
#else
                catch (Exception e)
                {
                    _logger.LogError(e, "Failed getting mod .ini path when refreshing mods");
                    errorList.Add(
                        $"Failed to get ini path for mod: '{mod.GetDisplayName()}' | Mod file path: {mod.FullPath}");
                }
#endif
            }
        }

        return new RefreshResult(modsUntracked, newModsFound, duplicateModsFound, errors: errors);
    }


    /// <summary>
    /// 将模组从一个角色的模组列表移动到另一个角色的模组列表，并清除目标角色的皮肤覆盖设置。
    /// </summary>
    /// <param name="source">源角色模组列表。</param>
    /// <param name="destination">目标角色模组列表。</param>
    /// <param name="modsEntryIds">要转移的模组条目 ID 集合。</param>
    /// <returns>全部成功时返回 <see cref="Success"/>，否则返回错误集合。</returns>
    public async Task<TransferModsResult> TransferMods(ICharacterModList source,
        ICharacterModList destination,
        IEnumerable<Guid> modsEntryIds)
    {
        var mods = source.Mods.Where(x => modsEntryIds.Contains(x.Id)).Select(x => x.Mod).ToList();
        foreach (var mod in mods)
        {
            if (!source.Mods.Select(modEntry => modEntry.Mod).Contains(mod))
                throw new InvalidOperationException(
                    $"Mod {mod.Name} is not in source character mod list {source.Character.DisplayName}");


            if (mods.Select(x => x.Name).Any(destination.FolderAlreadyExists))
                throw new InvalidOperationException(
                    $"Mod {mod.Name} already exists in destination character mod list {destination.Character.DisplayName}");
        }

        _logger.LogInformation("Transferring {ModsCount} mods from '{SourceCharacter}' to '{DestinationCharacter}'",
            mods.Count, source.Character.InternalName, destination.Character.InternalName);

        // 移动期间暂停文件监视，避免自身操作触发刷新。
        using var sourceDisabled = source.DisableWatcher();
        using var destinationDisabled = destination.DisableWatcher();

        var errors = new List<JasmError>();
        foreach (var mod in mods)
        {
            source.UnTrackMod(mod);
            mod.MoveTo(destination.AbsModsFolderPath);
            destination.TrackMod(mod);

            // 换角色后原皮肤覆盖已失效，需要清空；失败只记录错误，不影响已完成的移动。
            try
            {
                var skinSettings = await mod.Settings.ReadSettingsAsync().ConfigureAwait(false);
                skinSettings.CharacterSkinOverride = null;
                await mod.Settings.SaveSettingsAsync(skinSettings).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Failed to clear skin override for mod '{ModName}'", mod.Name);
                errors.Add(new JasmError.Unexpected(
                    $"Failed to clear skin override for mod '{mod.Name}'. Reason: {e.Message}", e));
            }
        }

        return errors.Count != 0 ? errors.ToArray() : new Success();
    }

    /// <summary>模组导出进度变化事件。</summary>
    public event EventHandler<ExportProgress>? ModExportProgress;

    /// <summary>按模组 ID 查找模组，未找到时返回 <c>null</c>。</summary>
    public ISkinMod? GetModById(Guid id) =>
        CharacterModLists.SelectMany(x => x.Mods).FirstOrDefault(x => x.Id == id)?.Mod;

    /// <summary>按条目 ID 查找模组条目（含禁用模组），未找到时返回 <c>null</c>。</summary>
    public CharacterSkinEntry? GetModEntryById(Guid id)
    {
        var modEntries = GetAllMods(GetOptions.All);
        return modEntries.FirstOrDefault(x => x.Id == id);
    }

    /// <summary>判断指定可修改对象是否已有启用的模组列表。</summary>
    public Task<bool> IsModListEnabledAsync(IModdableObject moddableObject)
    {
        var modList = GetCharacterModListOrDefault(moddableObject.InternalName);
        return Task.FromResult(modList is not null);
    }

    /// <summary>为指定可修改对象启用模组列表并扫描其文件夹。</summary>
    public Task EnableModListAsync(IModdableObject moddableObject)
    {
        var modList = new CharacterModList(moddableObject, GetCharacterModFolderPath(moddableObject),
            _loggerFactory);

        AddNewModList(modList);

        return RefreshModsAsync(moddableObject.InternalName);
    }

    /// <summary>
    /// 停用指定可修改对象的模组列表。
    /// </summary>
    /// <param name="deleteFolder">为 <c>true</c> 时连同磁盘上的模组文件夹一起删除。</param>
    public Task DisableModListAsync(IModdableObject moddableObject, bool deleteFolder = false)
    {
        var modList = GetCharacterModList(moddableObject);
        var modFolder = new DirectoryInfo(modList.AbsModsFolderPath);
        lock (_modListLock)
        {
            _characterModLists.Remove(modList);
            modList.Dispose();
        }

        if (deleteFolder && modFolder.Exists)
        {
            _logger.LogInformation("Deleting mod folder '{ModFolder}'", modFolder.FullName);
            modFolder.Delete(true);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// 将模组添加到指定角色的模组列表。
    /// </summary>
    /// <param name="mod">要添加的模组。</param>
    /// <param name="modList">目标角色模组列表。</param>
    /// <param name="move">为 <c>true</c> 时移动原目录，否则复制一份。</param>
    /// <returns>最终被跟踪的模组实例（复制时为副本）。</returns>
    public ISkinMod AddMod(ISkinMod mod, ICharacterModList modList, bool move = false)
    {
        if (GetModById(mod.Id) is not null)
            throw new InvalidOperationException($"Mod with id {mod.Id} is already tracked in a modList");

        var existingMods = modList.Mods.Select(ske => ske.Mod).ToArray();

        foreach (var existingMod in existingMods)
        {
            if (ModFolderHelpers.FolderNameEquals(mod.Name, existingMod.Name))
                throw new InvalidOperationException(
                    $"Mod with name {mod.Name} already exists in modList {modList.Character.DisplayName}");
        }

        modList.InstantiateCharacterFolder();

        using var disableWatcher = modList.DisableWatcher();
        if (move)
            mod.MoveTo(modList.AbsModsFolderPath);
        else
            mod = mod.CopyTo(modList.AbsModsFolderPath);

        modList.TrackMod(mod);
        return mod;
    }

    /// <summary>
    /// 将指定角色模组列表中的模组导出到目标目录（目前仅支持文件夹形式，<paramref name="zip"/> 为 <c>true</c> 时抛出异常）。
    /// </summary>
    /// <param name="characterModLists">要导出的角色模组列表。</param>
    /// <param name="exportPath">导出根目录。</param>
    /// <param name="removeLocalJasmSettings">是否删除导出副本中的 JASM 本地设置文件。</param>
    /// <param name="zip">是否打包为 zip；当前未实现。</param>
    /// <param name="keepCharacterFolderStructure">是否保留“分类/角色”目录结构。</param>
    /// <param name="setModStatus">导出后对模组启用状态的调整方式。</param>
    public void ExportMods(ICollection<ICharacterModList> characterModLists, string exportPath,
        bool removeLocalJasmSettings = true, bool zip = true, bool keepCharacterFolderStructure = false,
        SetModStatus setModStatus = SetModStatus.KeepCurrent)
    {
        if (characterModLists.Count == 0)
            throw new ArgumentException("Value cannot be an empty collection.", nameof(characterModLists));
        ArgumentNullException.ThrowIfNull(exportPath);

        // 导出目录名带时间戳，避免多次导出互相覆盖
        var exportFolderResultName = $"JASM_MOD_EXPORT_{_timeProvider.GetLocalNow():yyyy-MM-dd_HH-mm-ss}";

        var exportFolder = new DirectoryInfo(Path.Combine(exportPath, exportFolderResultName));
        exportFolder.Create();

        if (exportFolder.EnumerateFileSystemInfos().Any())
            throw new InvalidOperationException("Export folder is not empty");


        var modsToExport = new List<CharacterSkinEntry>();


        foreach (var characterModList in characterModLists)
            modsToExport.AddRange(characterModList.Mods);

        // 进度按“每个模组一份 + 可选的后处理步骤一份”均分到 100%
        double modsProgress = 0;
        double divider = modsToExport.Count + (removeLocalJasmSettings ? 1 : 0) +
                         (setModStatus != SetModStatus.KeepCurrent ? 1 : 0);
        var modsProgressIncrement = 100 / divider;

        if (!keepCharacterFolderStructure && !zip) // 平铺复制所有模组
        {
            var exportedMods = new List<IMod>();
            foreach (var characterSkinEntry in modsToExport)
            {
                var mod = characterSkinEntry.Mod;
                ModExportProgress?.Invoke(this,
                    new ExportProgress(modsProgress += modsProgressIncrement, mod.Name, "Copying Folders"));

                if (CheckForDuplicates(exportFolder, mod)) // 处理重名模组
                {
                    // 临时给模组名追加 GUID 再复制，复制完成后恢复原名，避免影响原模组
                    _logger.LogInformation(
                        "Mod '{ModName}' already exists in export folder, appending GUID to folder name",
                        characterSkinEntry.Mod.Name);
                    var oldName = mod.Name;
                    using var disableWatcher = characterSkinEntry.ModList.DisableWatcher();
                    mod.Rename(mod.Name + "__" + Guid.NewGuid().ToString("N"));
                    exportedMods.Add(mod.CopyTo(exportFolder.FullName));
                    mod.Rename(oldName);
                    _logger.LogInformation("Copied mod '{ModName}' to export folder", mod.Name);
                    continue;
                }

                exportedMods.Add(characterSkinEntry.Mod.CopyTo(exportFolder.FullName));
                _logger.LogInformation("Copied mod '{ModName}' to export folder", mod.Name);
            }

            ModExportProgress?.Invoke(this,
                new ExportProgress(modsProgress += modsProgressIncrement, null, "Removing JASM settings..."));
            RemoveJASMSettings(removeLocalJasmSettings, exportedMods);

            ModExportProgress?.Invoke(this,
                new ExportProgress(modsProgress += modsProgressIncrement, null, "Setting Mod Status..."));
            SetModsStatus(setModStatus, exportedMods);

            ModExportProgress?.Invoke(this,
                new ExportProgress(100, null, "Finished"));
            return;
        }

        if (keepCharacterFolderStructure && !zip) // 按角色分类目录复制模组
        {
            var characterToFolder = new Dictionary<IModdableObject, DirectoryInfo>();
            var emptyFoldersCount = 0;

            foreach (var characterModList in characterModLists)
            {
                if (characterModList.Mods.Count == 0)
                {
                    emptyFoldersCount++;
                    continue; // 跳过没有模组的角色文件夹
                }

                var characterFolder = new DirectoryInfo(Path.Combine(exportFolder.FullName,
                    characterModList.Character.ModCategory.InternalName, characterModList.Character.InternalName));

                characterToFolder.Add(characterModList.Character, characterFolder);
                characterFolder.Create();
            }

            // 角色数量与游戏数据不一致说明目录结构异常，直接失败以避免导出残缺结果
            if (characterToFolder.Count != _gameService.GetAllModdableObjects().Count - emptyFoldersCount)
                throw new InvalidOperationException(
                    "Failed to create character folders in export folder, character mismatch");

            var exportedMods = new List<IMod>();
            foreach (var characterSkinEntry in modsToExport)
            {
                var mod = characterSkinEntry.Mod;
                var destinationFolder = characterToFolder[characterSkinEntry.ModList.Character];
                ModExportProgress?.Invoke(this,
                    new ExportProgress(modsProgress += modsProgressIncrement, mod.Name, "Copying Folders"));

                if (CheckForDuplicates(destinationFolder, mod)) // 处理重名模组
                {
                    // 同样临时追加 GUID 复制后再恢复原名
                    _logger.LogInformation(
                        "Mod '{ModName}' already exists in export folder, appending GUID to folder name",
                        characterSkinEntry.Mod.Name);

                    var oldName = mod.Name;
                    using var disableWatcher = characterSkinEntry.ModList.DisableWatcher();
                    mod.Rename(mod.Name + "__" + Guid.NewGuid().ToString("N"));
                    exportedMods.Add(mod.CopyTo(destinationFolder.FullName));
                    mod.Rename(oldName);
                    _logger.LogInformation("Copied mod '{ModName}' to export character folder '{CharacterFolder}'",
                        mod.Name,
                        characterSkinEntry.ModList.Character.InternalName);

                    continue;
                }

                exportedMods.Add(characterSkinEntry.Mod.CopyTo(destinationFolder.FullName));
                _logger.LogInformation("Copied mod '{ModName}' to export character folder '{CharacterFolder}'", mod.Name,
                    characterSkinEntry.ModList.Character.InternalName);
            }

            ModExportProgress?.Invoke(this,
                new ExportProgress(modsProgress += modsProgressIncrement, null, "Removing JASM settings..."));
            RemoveJASMSettings(removeLocalJasmSettings, exportedMods);

            ModExportProgress?.Invoke(this,
                new ExportProgress(modsProgress += modsProgressIncrement, null, "Setting Mod Status..."));
            SetModsStatus(setModStatus, exportedMods);

            ModExportProgress?.Invoke(this,
                new ExportProgress(100, null, "Finished"));


            return;
        }

        if (zip)
            throw new NotImplementedException();
    }

    // 通过目录名（忽略大小写）判断目标文件夹中是否已存在同名或带禁用前缀的同名模组。
    private static bool CheckForDuplicates(DirectoryInfo destinationFolder, IMod mod)
    {
        destinationFolder.Refresh();
        foreach (var directory in destinationFolder.EnumerateDirectories())
        {
            if (directory.Name.Equals(mod.Name, StringComparison.CurrentCultureIgnoreCase))
                return true;

            if (directory.Name.EndsWith(mod.Name, StringComparison.CurrentCultureIgnoreCase))
                return true;

            if (mod.Name.Replace(CharacterModList.DISABLED_PREFIX, "") == directory.Name ||
                mod.Name.Replace("DISABLED", "") == directory.Name)
                return true;
        }

        return false;
    }

    // 按指定策略统一启用或禁用导出的模组（通过重命名去掉/加上禁用前缀实现）。
    private static void SetModsStatus(SetModStatus setModStatus, IEnumerable<IMod> mods)
    {
        switch (setModStatus)
        {
            case SetModStatus.EnableAllMods:
                {
                    foreach (var mod in mods)
                    {
                        var enabledName = mod.Name;
                        enabledName = enabledName.Replace(CharacterModList.DISABLED_PREFIX, "");
                        enabledName = enabledName.Replace("DISABLED", "");
                        if (enabledName != mod.Name)
                            mod.Rename(enabledName);
                    }

                    break;
                }
            case SetModStatus.DisableAllMods:
                {
                    foreach (var mod in mods)
                        if (!mod.Name.StartsWith("DISABLED") || !mod.Name.StartsWith(CharacterModList.DISABLED_PREFIX))
                            mod.Rename(CharacterModList.DISABLED_PREFIX + mod.Name);

                    break;
                }
        }
    }

    // 递归删除导出副本中的 .JASM_* 本地设置文件，使导出结果可分享。
    private void RemoveJASMSettings(bool removeLocalJasmSettings, IEnumerable<IMod> exportedMods)
    {
        if (removeLocalJasmSettings)
            foreach (var file in exportedMods.Select(mod => new DirectoryInfo(mod.FullPath))
                         .SelectMany(folder => folder.EnumerateFileSystemInfos(".JASM_*", SearchOption.AllDirectories)))
            {
                _logger.LogDebug("Deleting local jasm file '{JasmFile}' in modFolder", file.FullName);
                file.Delete();
            }
    }

    /// <summary>按角色内部名获取模组列表，不存在时抛出异常。</summary>
    public ICharacterModList GetCharacterModList(string internalName)
    {
        ICharacterModList? characterModList;

        lock (_modListLock)
        {
            characterModList = _characterModLists.FirstOrDefault(x => x.Character.InternalNameEquals(internalName));
        }

        return characterModList ??
               throw new InvalidOperationException($"Mod list for character '{internalName}' was not found");
    }

    /// <summary>按可修改对象获取模组列表，不存在时抛出异常。</summary>
    public ICharacterModList GetCharacterModList(IModdableObject character) => GetCharacterModList(character.InternalName);


    /// <summary>按角色内部名获取模组列表，不存在时返回 <c>null</c>。</summary>
    public ICharacterModList? GetCharacterModListOrDefault(string internalName)
    {
        lock (_modListLock)
        {
            return _characterModLists.FirstOrDefault(x => x.Character.InternalNameEquals(internalName));
        }
    }

    /// <summary>
    /// 初始化服务：创建模组目录结构、配置 3DMigoto 根目录，并扫描现有模组。
    /// 重复调用会被忽略。
    /// </summary>
    /// <param name="activeModsFolderPath">生效模组目录。</param>
    /// <param name="unloadedModsFolderPath">已卸载模组目录，提供时启用卸载功能。</param>
    /// <param name="threeMigotoRootfolder">3DMigoto 根目录，必须已存在。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task InitializeAsync(string activeModsFolderPath, string? unloadedModsFolderPath = null,
        string? threeMigotoRootfolder = null, CancellationToken cancellationToken = default)
    {
        if (IsInitialized)
        {
            _logger.LogError("ModManagerService is already initialized");
            return;
        }

        _logger.LogDebug(
            "Initializing ModManagerService, activeModsFolderPath: {ActiveModsFolderPath}, unloadedModsFolderPath: {UnloadedModsFolderPath}",
            activeModsFolderPath, unloadedModsFolderPath);
        if (unloadedModsFolderPath is not null)
        {
            _unloadedModsFolder = new DirectoryInfo(unloadedModsFolderPath);
            _unloadedModsFolder.Create();
            UnloadingModsEnabled = true;
        }

        if (threeMigotoRootfolder is not null)
        {
            _threeMigotoFolder = new DirectoryInfo(threeMigotoRootfolder);
            _threeMigotoFolder.Refresh();
            if (!_threeMigotoFolder.Exists)
                throw new InvalidOperationException("3DMigoto folder does not exist");

            // 以下 d3dx_user.ini 监视逻辑目前未启用，保留以备将来使用
            //_userIniWatcher = new FileSystemWatcher(_threeMigotoFolder.FullName, _d3dxUserIni);
            //_userIniWatcher.Changed += OnUserIniChanged;
            //_userIniWatcher.NotifyFilter = NotifyFilters.LastWrite;
            //_userIniWatcher.IncludeSubdirectories = false;
            //_userIniWatcher.EnableRaisingEvents = true;
        }

        _activeModsFolder = new DirectoryInfo(activeModsFolderPath);
        _activeModsFolder.Create();
        InitializeFolderStructure();
        await ScanForModsAsync(cancellationToken).ConfigureAwait(false);
        IsInitialized = true;

#if DEBUG
        // Debug 下启动后台重复 ID 检查器，故意不等待其完成（原代码对一个未 await 的 Task 调用 ConfigureAwait，毫无作用）。
        _ = Task.Run(DebugDuplicateIdChecker);
#endif
    }

    // 为每个游戏分类创建对应的模组子目录。
    private void InitializeFolderStructure()
    {
        var categories = _gameService.GetCategories();

        foreach (var category in categories)
        {
            var categoryFolder = GetCategoryFolderPath(category.InternalName);
            categoryFolder.Create();
        }
    }

    /// <summary>获取指定分类在模组目录下的文件夹路径。</summary>
    public DirectoryInfo GetCategoryFolderPath(InternalName categoryInternalName)
    {
        return new DirectoryInfo(Path.Combine(_activeModsFolder.FullName, categoryInternalName));
    }


    /// <summary>
    /// 整理模组目录结构：把散落在 Mods 根目录或角色文件夹中的模组移动到正确的“分类/角色”目录，
    /// 无法判断归属的模组移入 “Others”。
    /// </summary>
    /// <param name="characterFolderToReorganize">仅整理指定角色；为 <c>null</c> 时整理整个 Mods 目录。</param>
    /// <param name="disableMods">为 <c>true</c> 时把整理后的模组统一禁用。</param>
    /// <returns>移动的模组数量；无法获取 “Others” 角色时返回 -1。</returns>
    public async Task<int> ReorganizeModsAsync(InternalName? characterFolderToReorganize = null,
        bool disableMods = false)
    {
        if (_activeModsFolder is null)
            throw new InvalidOperationException("ModManagerService is not initialized");

        var characterFolder = characterFolderToReorganize is null
            ? null
            : _gameService.GetModdableObjectByIdentifier(characterFolderToReorganize);

        if (characterFolderToReorganize is null)
            _logger.LogInformation("Reorganizing mods");
        else
            _logger.LogInformation("Reorganizing mods for '{Character}'", characterFolder?.InternalName);

        _activeModsFolder.Refresh();
        var characters = _gameService.GetAllModdableObjects();

        var disabledCharacters = _gameService.GetAllModdableObjects(GetOnly.Disabled);

        var othersCharacter = _gameService.GetModdableObjectByIdentifier(new InternalName("Others"));
        if (othersCharacter is null)
        {
            _logger.LogError("Failed to get 'Others' character");
            return -1;
        }

        var movedMods = 0;

        var folderToReorganize = characterFolder is null
            ? _activeModsFolder
            : new DirectoryInfo(GetCharacterModFolderPath(characterFolder));

        if (!folderToReorganize.Exists)
            return movedMods;

        foreach (var folder in folderToReorganize.EnumerateDirectories())
        {
            // 情况一：该文件夹本身是角色文件夹（被放错在根目录），需要把它内部的模组移入分类目录
            var character = characters.Concat(disabledCharacters).FirstOrDefault(x =>
                x.InternalName.Equals(folder.Name));


            if (character is not null)
            {
                var existingModList = GetCharacterModListOrDefault(character.InternalName);
                if (existingModList is null)
                {
                    _logger.LogInformation(
                        "Character folder '{CharacterFolder}' does not have a mod list, disabled? Ignoring and continuing",
                        folder.FullName);
                    continue;
                }

                if (folder.EnumerateFileSystemInfos().Any())
                    _logger.LogWarning($"""
                                     During mod reorganization, a moddableObject (Navia, Ayaka... etc) folder was found in root mods folder.
                                     But should be in the their respective category folder. example: Mods/Character/Ayaka/<mod folders>
                                     JASM will move the mod folders in the moddableObject folder to the moddableObject folder in the category folder.
                                     Then delete the moddableObject folder in the root mods folder if it is empty.
                                     If there any loose files they will be ignored in the root of the moddableObject, but will not be deleted.
                                     => Mods in the folder {folder.FullName} will be moved to {existingModList.AbsModsFolderPath} folder.
                                     """);

                if (HasFilesWithModExtensionsInRoot(folder, character))
                {
                    _logger.LogWarning($"""
                                     Found files that are usually at the root of a mod in a character folder. Therefore, JASM will ignore this folder:
                                     {folder.Name} - {folder.FullName}
                                     {character.InternalName} is a reserved name for a character folder. It is suggested to avoid naming a mod folder the same as a character. JASM uses internal names stored in the Assets folder to determine chracter folder names.
                                     JASM will ignore this folder and continue.
                                     """);
                    continue;
                }


                foreach (var modFolder in folder.EnumerateDirectories())
                {
                    if (existingModList.FolderAlreadyExists(modFolder.Name))
                    {
                        _logger.LogWarning(
                            "Mod '{ModName}' already exists in '{CharacterFolder}', skipping mod",
                            modFolder.Name, existingModList.Character.InternalName);
                        continue;
                    }

                    try
                    {
                        AddMod(await SkinMod.CreateModAsync(modFolder, false, _loggerFactory).ConfigureAwait(false),
                            existingModList, true);
                        _logger.LogInformation("Moved mod '{ModName}' to '{CharacterFolder}' mod folder",
                            modFolder.Name, existingModList.Character.InternalName);
                        movedMods++;
                    }
                    catch (Exception e)
                    {
                        _logger.LogError(e, "Failed to move mod '{ModName}' to '{CharacterFolder}'", modFolder.FullName,
                            existingModList.Character.InternalName);
                    }
                }


                if (!folder.EnumerateFileSystemInfos().Any())
                {
                    _logger.LogInformation("Deleting empty character folder '{CharacterFolder}'", folder.FullName);
                    folder.Delete();
                }

                continue;
            }


            // 情况二：该文件夹本身是分类文件夹，忽略
            if (_gameService.GetCategories().Any(x => x.InternalName.Equals(folder.Name)))
            {
                _logger.LogDebug("Found category folder '{CategoryFolder}' in root mods folder, ignoring",
                    folder.FullName);
                continue;
            }


            // 情况三：普通模组文件夹，先按路径关键词匹配角色，再退化为按名称模糊匹配（阈值 200）
            var closestMatchCharacter =
                _modCrawlerService.GetMatchingModdableObjects(folder.FullName).FirstOrDefault();


            if (closestMatchCharacter is null)
            {
                closestMatchCharacter = _gameService.QueryModdableObjects(
                    ModFolderHelpers.GetFolderNameWithoutDisabledPrefix(folder.Name),
                    minScore: 200).OrderByDescending(x => x.Value).FirstOrDefault().Key;
            }

            switch (closestMatchCharacter)
            {
                case null when characterFolderToReorganize is null:
                    _logger.LogInformation(
                        "Mod folder '{ModFolder}' does not seem to belong to a character. Moving to 'Others' folder",
                        folder.Name);
                    closestMatchCharacter = othersCharacter;
                    break;
                case null:
                    continue; // 无法判断归属角色，跳过该文件夹
            }


            var modList = GetCharacterModList(closestMatchCharacter.InternalName);
            ISkinMod? mod = null;
            try
            {
                mod = await SkinMod.CreateModAsync(folder, false, _loggerFactory).ConfigureAwait(false);
                if (GetModById(mod.Id) is not null)
                {
                    _logger.LogDebug("Mod '{ModName}' has ID that already exists in mod list, generating new ID",
                        mod.Name);
                    mod = await SkinMod.CreateModAsync(folder, true, _loggerFactory).ConfigureAwait(false);
                }
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Failed to initialize mod folder '{ModFolder}'", folder.FullName);
                continue;
            }

            modList.InstantiateCharacterFolder();

            try
            {
                using var disableWatcher = modList.DisableWatcher();

                // 目标角色目录已存在同名模组时，反复追加数字后缀重命名
                var renameAttempts = 0;
                while (modList.FolderAlreadyExists(mod.Name))
                {
                    var oldName = mod.Name;
                    mod.Rename(DuplicateModAffixHelper.AppendNumberAffix(mod.Name));
                    _logger.LogInformation(
                        "Mod '{ModName}' already exists in '{CharacterFolder}', renaming to {NewModName}",
                        oldName, closestMatchCharacter.InternalName, mod.Name);
                    renameAttempts++;
                    if (renameAttempts <= 10)
                        continue;
                    _logger.LogError(
                        "Failed to rename mod '{ModName}' to '{NewModName}' after 10 attempts, skipping mod",
                        mod.Name, mod.Name);
                    break;
                }

                // 重命名超过 10 次仍冲突则放弃该模组，避免死循环
                if (renameAttempts > 10)
                    continue;


                mod.MoveTo(GetCharacterModList(closestMatchCharacter.InternalName).AbsModsFolderPath);
                _logger.LogInformation("Moved mod '{ModName}' to '{CharacterFolder}' mod folder", mod.Name,
                    closestMatchCharacter.InternalName);
                movedMods++;
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Failed to move mod '{ModName}' to '{CharacterFolder}'", mod.FullPath,
                    closestMatchCharacter.InternalName);
                continue;
            }

            modList.TrackMod(mod);
            if (disableMods && modList.IsModEnabled(mod))
            {
                try
                {
                    modList.DisableMod(mod.Id);
                }
                catch (Exception e)
                {
                    _logger.LogError(e, "Failed to disable mod '{ModName}'", mod.Name);
                }
            }
        }

        return movedMods;
    }

    // 判断目录根部是否存在通常属于模组根目录的文件（ini 脚本、封面、预览图、模组扩展名文件），
    // 用于区分“角色文件夹”和“以角色名命名的模组文件夹”。
    private bool HasFilesWithModExtensionsInRoot(DirectoryInfo directoryInfo, IModdableObject? moddableObject = null)
    {
        foreach (var file in directoryInfo.EnumerateFiles())
        {
            if (Constants.ScriptIniNames.Any(x => x.Equals(file.Name, StringComparison.OrdinalIgnoreCase)))
                return true;

            if (file.Name.StartsWith("cover", StringComparison.OrdinalIgnoreCase))
                return true;

            if (file.Name.StartsWith("preview", StringComparison.OrdinalIgnoreCase))
                return true;

            if (moddableObject is not null &&
                file.Name.Equals($"{moddableObject.InternalName}.ini", StringComparison.OrdinalIgnoreCase))
                return true;

            if (ModCrawlerService.ModExtensions.Any(ext =>
                    ext.Equals(file.Extension, StringComparison.OrdinalIgnoreCase)))
                return true;
        }

        return false;
    }

    // 拼出角色的模组目录：Mods/分类/角色。
    private string GetCharacterModFolderPath(IModdableObject character)
    {
        var category = _gameService.GetCategories()
            .FirstOrDefault(c => c.InternalName.Equals(character.ModCategory.InternalName));

        if (category is null)
            throw new InvalidOperationException(
                $"Failed to get category for character '{character.DisplayName}'");

        return Path.Combine(_activeModsFolder.FullName, category.InternalName, character.InternalName);
    }

    /// <summary>
    /// 清理模组目录：删除只含 JASM 文件（已无实际内容）的模组文件夹、空的角色文件夹
    /// 以及 Mods 根目录下未知的空文件夹。
    /// </summary>
    /// <returns>被删除的文件夹集合。</returns>
    public ICollection<DirectoryInfo> CleanCharacterFolders()
    {
        var deletedFolders = new List<DirectoryInfo>();
        foreach (var characterModList in CharacterModLists)
        {
            var characterFolder = new DirectoryInfo(characterModList.AbsModsFolderPath);
            if (!characterFolder.Exists)
                continue;

            var characterModFolders = characterFolder.EnumerateDirectories().ToArray();

            foreach (var modFolder in characterModFolders)
            {
                // 只剩 JASM 自身的设置文件说明模组内容已被删除，可安全清理
                var containsOnlyJasmFiles = modFolder.EnumerateFileSystemInfos().All(ModFolderHelpers.IsJASMFileEntry);

                if (!containsOnlyJasmFiles)
                    continue;

                _logger.LogInformation("Deleting mod folder, due to it only containing jasm files '{ModFolder}'",
                    modFolder.FullName);

                modFolder.Delete(true);
                deletedFolders.Add(modFolder);
            }

            if (characterFolder.EnumerateFileSystemInfos().Any())
                continue;

            _logger.LogInformation("Deleting empty character folder '{CharacterFolder}'", characterFolder.FullName);
            characterFolder.Delete();
            deletedFolders.Add(characterFolder);
        }

        var categories = _gameService.GetCategories();
        foreach (var directory in _activeModsFolder.EnumerateDirectories())
        {
            if (categories.Any(x => x.InternalName.Equals(directory.Name)))
                continue;

            if (directory.EnumerateFileSystemInfos().Any())
                continue;

            _logger.LogInformation("Deleting unknown empty folder '{Folder}'", directory.FullName);
            directory.Delete();
            deletedFolders.Add(directory);
        }

        return deletedFolders;
    }

    /// <summary>
    /// 获取全部模组条目，可按启用状态过滤。
    /// </summary>
    /// <param name="getOptions">过滤选项：全部、仅启用或仅禁用。</param>
    public IList<CharacterSkinEntry> GetAllMods(GetOptions getOptions = GetOptions.All)
    {
        // 先一次性取出全部条目再过滤，缩短持有锁的时间
        var allMods = CharacterModLists.SelectMany(x => x.Mods).ToList();

        return getOptions switch
        {
            GetOptions.All => allMods,
            GetOptions.Enabled => allMods.Where(x => x.IsEnabled).ToList(),
            GetOptions.Disabled => allMods.Where(x => !x.IsEnabled).ToList(),
            _ => throw new ArgumentOutOfRangeException(nameof(getOptions), getOptions, null)
        };
    }

    // d3dx_user.ini 变更时转发事件（文件监视当前未启用）。
    private void OnUserIniChanged(object sender, FileSystemEventArgs e)
    {
        _logger.LogDebug("d3dx_user.ini was changed");
        UserIniChanged?.Invoke(this, new UserIniChanged());
    }

    /// <summary><c>d3dx_user.ini</c> 内容发生变化时触发。</summary>
    public event EventHandler<UserIniChanged>? UserIniChanged;

    private static string _d3dxUserIni = Constants.UserIniFileName;

    /// <summary>
    /// 从 <c>d3dx_user.ini</c> 的 Constants 节中读取指定模组当前的 swapvar 变量值。
    /// </summary>
    /// <returns>变量值；3DMigoto 未配置或无法确定时返回 "3DMigoto folder not set" / "Unknown"。</returns>
    public async Task<string> GetCurrentSwapVariationAsync(Guid characterSkinEntryId)
    {
        if (_threeMigotoFolder is null || !_threeMigotoFolder.Exists)
            return "3DMigoto folder not set";

        var characterSkinEntry = CharacterModLists.SelectMany(x => x.Mods)
            .FirstOrDefault(x => x.Id == characterSkinEntryId);
        if (characterSkinEntry is null)
            throw new InvalidOperationException(
                $"CharacterSkinEntry with id {characterSkinEntryId} was not found in any character mod list");
        var mod = characterSkinEntry.Mod;


        var d3dxUserIni = new FileInfo(Path.Combine(_threeMigotoFolder.FullName, _d3dxUserIni));
        if (!d3dxUserIni.Exists)
        {
            _logger.LogDebug("d3dx_user.ini does not exist in 3DMigoto folder");
            return "Unknown";
        }

        var lines = await File.ReadAllLinesAsync(d3dxUserIni.FullName).ConfigureAwait(false);

        // 只在 [Constants] 节内查找，遇到下一个节即停止
        var sectionStarted = false;
        var returnVar = "Unknown";
        foreach (var line in lines)
        {
            if (IniConfigHelpers.IsComment(line))
                continue;
            if (IniConfigHelpers.IsSection(line, "Constants"))
            {
                sectionStarted = true;
                continue;
            }

            if (!sectionStarted)
                continue;
            if (IniConfigHelpers.IsSection(line))
                break;

            // 只关心以 swapvar 结尾且键名包含模组名的变量
            var iniKey = IniConfigHelpers.GetIniKey(line);
            if (iniKey is null || !iniKey.EndsWith("swapvar", StringComparison.CurrentCultureIgnoreCase))
                continue;

            if (!iniKey.Contains(mod.Name.ToLower()))
                continue;

            returnVar = IniConfigHelpers.GetIniValue(line) ?? "Unknown";
            break;
        }

        return returnVar;
    }

    /// <summary>释放文件监视器并停用所有角色模组列表。</summary>
    public void Dispose()
    {
        _userIniWatcher?.Dispose();

        ICharacterModList[] allModLists;

        // 先复制一份再遍历，避免在枚举过程中修改集合
        lock (_modListLock)
        {
            allModLists = _characterModLists.ToArray();
            _characterModLists.Clear();
        }

        foreach (var modList in allModLists)
            modList.Dispose();
    }


#if DEBUG
    // Debug 专用：每秒检查一次是否存在重复的模组 ID，发现后输出日志并中断调试器。
    [DoesNotReturn]
    private async Task DebugDuplicateIdChecker()
    {
        while (true)
        {
            await Task.Delay(TimeSpan.FromSeconds(1), _timeProvider).ConfigureAwait(false);
            var mods = CharacterModLists.SelectMany(x => x.Mods).Select(x => x.Mod);
            var duplicateIds = mods.GroupBy(x => x.Id).Where(x => x.Count() > 1).ToArray();

            if (duplicateIds.Length != 0)
            {
                foreach (var duplicateId in duplicateIds)
                {
                    _logger.LogError("Duplicate ID found: {Id}", duplicateId.Key);
                    foreach (var mod in duplicateId)
                        _logger.LogError("Mod: {ModName}", mod.Name);
                }

                Debugger.Break();
            }
        }
    }
#endif
}

/// <summary>
/// <c>d3dx_user.ini</c> 变更事件的参数（当前不含额外数据）。
/// </summary>
public class UserIniChanged : EventArgs
{
}