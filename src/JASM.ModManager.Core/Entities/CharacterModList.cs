using JASM.ModManager.Core.Contracts.Entities;
using JASM.ModManager.Core.Entities.Mods.SkinMod;
using JASM.ModManager.Core.Helpers;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace JASM.ModManager.Core.Entities;

/// <summary>
/// <see cref="ICharacterModList"/> 的默认实现：维护某个对象的模组列表，
/// 并通过 <see cref="FileSystemWatcher"/> 同步磁盘上的文件夹变化。
/// </summary>
public sealed class CharacterModList : ICharacterModList
{
    private readonly ILogger<CharacterModList> _logger;
    private readonly ILoggerFactory _loggerFactory;

    /// <summary>
    /// 当前跟踪的所有模组条目。返回的是副本，避免调用方在遍历时受并发修改影响。
    /// </summary>
    public IReadOnlyCollection<CharacterSkinEntry> Mods
    {
        get
        {
            lock (_modsLock)
                return new List<CharacterSkinEntry>(_mods).AsReadOnly();
        }
    }

    /// <summary>
    /// 该对象模组文件夹的绝对路径。
    /// </summary>
    public string AbsModsFolderPath { get; }

    private readonly List<CharacterSkinEntry> _mods = new();

    /// <summary>
    /// 禁用模组文件夹名前缀。
    /// </summary>
    public const string DISABLED_PREFIX = ModFolderHelpers.DISABLED_PREFIX;

    /// <summary>
    /// 兼容旧版本的另一种禁用前缀。
    /// </summary>
    public const string ALT_DISABLED_PREFIX = ModFolderHelpers.ALT_DISABLED_PREFIX;

    /// <summary>
    /// 当前使用的禁用前缀。
    /// </summary>
    public string DisabledPrefix => DISABLED_PREFIX;

    private FileSystemWatcher? _watcher;

    // 监听模组文件夹的父目录，以便在模组文件夹被创建/删除时创建或释放 _watcher。
    private readonly FileSystemWatcher _selfWatcher;

    /// <summary>
    /// 该列表对应的可模组化对象。
    /// </summary>
    public IModdableObject Character { get; }

    // 保护 _mods 列表的锁，文件监听回调与公开 API 会在不同线程上访问该列表。
    private readonly Lock _modsLock = new();

    /// <summary>
    /// 判断模组文件夹是否已创建，并保证文件夹状态与监听器状态一致。
    /// </summary>
    /// <returns>文件夹存在时为 <c>true</c>，此时 <c>_watcher</c> 必定非空。</returns>
    [MemberNotNullWhen(true, nameof(_watcher))]
    public bool IsCharacterFolderCreated()
    {
        var modFolderExists = Directory.Exists(AbsModsFolderPath);

        // 文件夹与监听器必须同时存在或同时不存在，否则说明状态已损坏。
        if (modFolderExists && _watcher is null)
            throw new InvalidOperationException("mod Watcher is null when mod folder exists");

        if (!modFolderExists && _watcher is not null)
            throw new InvalidOperationException("mod Watcher is not null when mod folder does not exist");

        return modFolderExists;
    }

    /// <summary>
    /// 创建角色的模组列表，并开始监听该角色的模组文件夹及其父目录。
    /// </summary>
    /// <param name="character">所属角色。</param>
    /// <param name="absPath">角色模组文件夹的绝对路径。</param>
    /// <param name="loggerFactory">日志工厂。</param>
    internal CharacterModList(IModdableObject character, string absPath, ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(character);
        ArgumentNullException.ThrowIfNull(absPath);

        Character = character;
        AbsModsFolderPath = absPath;
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<CharacterModList>();

        // 监听父目录，以便在对象模组文件夹稍后被创建时自动开始监听其内容。
        _selfWatcher = new FileSystemWatcher(Directory.GetParent(absPath)!.FullName);
        _selfWatcher.NotifyFilter = NotifyFilters.DirectoryName;
        _selfWatcher.Renamed += OnSelfFolderCreated;
        _selfWatcher.Created += OnSelfFolderCreated;
        _selfWatcher.Deleted += OnSelfFolderDeleted;
        _selfWatcher.Error += OnWatcherError;

        _selfWatcher.EnableRaisingEvents = true;

        if (!Directory.Exists(AbsModsFolderPath))
            return;


        _watcher = CreateModWatcher();
    }

    /// <summary>
    /// 模组文件夹内容（新增、删除、重命名）发生变化时触发。
    /// </summary>
    public event EventHandler<ModFolderChangedArgs>? ModsChanged;

    // 父目录中出现同名文件夹（创建或重命名）时，开始监听该模组文件夹。
    private void OnSelfFolderCreated(object sender, FileSystemEventArgs e)
    {
        if (!Character.InternalNameEquals(e.Name))
            return;

        if (_watcher is not null)
            throw new InvalidOperationException("Watcher is not null when mod folder is created");

        _watcher = CreateModWatcher();
    }

    // 当前未订阅到任何事件，保留作为重命名场景的备用处理。
    private void OnSelfFolderRenamed(object sender, FileSystemEventArgs e)
    {
        if (!Character.InternalNameEquals(e.Name))
            return;

        if (_watcher is not null)
            throw new InvalidOperationException("Watcher is not null when mod folder is created");

        _watcher = CreateModWatcher();
    }


    // 对象模组文件夹被删除时，释放监听器并清空跟踪列表。
    private void OnSelfFolderDeleted(object sender, FileSystemEventArgs e)
    {
        if (!Character.InternalNameEquals(e.Name))
            return;

        if (_watcher is null)
            throw new InvalidOperationException("Self watcher is null when mod folder is deleted");

        var oldModWatcher = _watcher;
        _watcher = null;
        oldModWatcher?.Dispose();

        lock (_modsLock)
        {
            _mods.Clear();
        }
    }


    // 创建监听模组文件夹内容的监视器（只监听顶层目录）。
    private FileSystemWatcher CreateModWatcher()
    {
        var watcher = new FileSystemWatcher(AbsModsFolderPath);
        watcher.NotifyFilter = NotifyFilters.DirectoryName | NotifyFilters.CreationTime;
        watcher.Renamed += OnModRenamed;
        watcher.Created += OnModCreated;
        watcher.Deleted += OnModDeleted;
        watcher.Error += OnWatcherError;

        watcher.IncludeSubdirectories = false;
        watcher.EnableRaisingEvents = true;
        return watcher;
    }


    /// <summary>
    /// 确保对象模组文件夹存在，并在需要时创建对应的监听器。
    /// </summary>
    [MemberNotNull(nameof(_watcher))]
    public void InstantiateCharacterFolder()
    {
        lock (_modsLock)
        {
            if (IsCharacterFolderCreated())
                return;

            // 创建文件夹期间临时关闭父目录监听，避免自触发。
            using var disableSelfWatcher = new DisableWatcher(_selfWatcher);
            Directory.CreateDirectory(AbsModsFolderPath);
            _watcher = CreateModWatcher();
        }

        _logger.LogDebug("Created {CharacterName} mod folder", Character.InternalName);
    }

    // FileSystemWatcher 内部错误（如缓冲区溢出）只记录日志，不中断服务。
    private void OnWatcherError(object sender, ErrorEventArgs e)
    {
        _logger.LogError(e.GetException(), "Error in FileSystemWatcher");
    }

    // 文件夹被删除：若仍被跟踪则停止跟踪，然后通知订阅者。
    private void OnModDeleted(object sender, FileSystemEventArgs e)
    {
        _logger.LogInformation("Mod {ModName} in {characterFolder} folder was deleted", e.Name, Character.InternalName);
        // 文件监听回调不应长时间阻塞，将处理放到线程池执行。
        Task.Run(() =>
        {
            try
            {
                // Mods 返回加锁后的快照，避免与公开 API 并发修改 _mods 时抛异常。
                var deletedMod = Mods.FirstOrDefault(mod => mod.Mod.FullPath == e.FullPath)?.Mod;

                if (deletedMod is null)
                    _logger.LogWarning("Deleted folder {Folder} was not tracked in mod list", e.FullPath);
                else
                    UnTrackMod(deletedMod);

                ModsChanged?.Invoke(this, new ModFolderChangedArgs(e.FullPath, ModFolderChangeType.Deleted));
            }
            catch (Exception exception)
            {
                // 火忘任务中的异常若不在本地捕获，会被线程池静默丢弃，问题将无从排查。
                _logger.LogError(exception, "Failed to handle deleted mod folder {Folder}", e.FullPath);
            }
        });
    }

    // 新文件夹出现时尝试将其初始化为皮肤模组并开始跟踪。
    private void OnModCreated(object sender, FileSystemEventArgs e)
    {
        _logger.LogInformation("Mod {ModName} was created in {characterFolder} created", e.Name, Character.InternalName);

        Task.Run(async () =>
        {
            try
            {
                ISkinMod newSkinMod;
                try
                {
                    newSkinMod = await SkinMod.CreateModAsync(new DirectoryInfo(e.FullPath), true, _loggerFactory)
                        .ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    _logger.LogError(exception, "Error initializing mod");
                    return;
                }


                if (ModAlreadyAdded(newSkinMod))
                    _logger.LogWarning("Created folder {Folder} was already tracked in {characterFolder} mod list", e.Name,
                        Character.InternalName);
                else
                    TrackMod(newSkinMod);
                ModsChanged?.Invoke(this, new ModFolderChangedArgs(e.FullPath, ModFolderChangeType.Created));
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Failed to handle created mod folder {Folder}", e.FullPath);
            }
        });
    }

    // 文件夹重命名后重建模组实例，并用新实例替换旧的跟踪条目。
    private void OnModRenamed(object sender, RenamedEventArgs e)
    {
        _logger.LogInformation("Mod {ModName} renamed to {NewName}", e.OldFullPath, e.FullPath);

        Task.Run(async () =>
        {
            try
            {
                var oldMod = Mods.FirstOrDefault(mod => mod.Mod.FullPath == e.OldFullPath)?.Mod;

                if (oldMod is null)
                {
                    _logger.LogWarning("Renamed folder {Folder} was not tracked in mod list", e.OldFullPath);
                }
                else
                {
                    ISkinMod newSkinMod;
                    try
                    {
                        newSkinMod = await SkinMod.CreateModAsync(new DirectoryInfo(e.FullPath), false, _loggerFactory)
                            .ConfigureAwait(false);
                        await newSkinMod.Settings.ReadSettingsAsync().ConfigureAwait(false);
                    }
                    catch (Exception exception)
                    {
                        _logger.LogError(exception, "Error initializing mod");
                        return;
                    }

                    UnTrackMod(oldMod);
                    TrackMod(newSkinMod);
                }

                ModsChanged?.Invoke(this,
                    new ModFolderChangedArgs(e.FullPath, ModFolderChangeType.Renamed, e.OldFullPath));
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Failed to handle renamed mod folder {Folder}", e.FullPath);
            }
        });
    }


    /// <summary>
    /// 开始跟踪指定模组；若已在列表中则仅记录警告。
    /// 启用状态由文件夹名是否带禁用前缀决定。
    /// </summary>
    public void TrackMod(ISkinMod mod)
    {
        lock (_modsLock)
        {
            if (ModAlreadyAdded(mod))
            {
                _logger.LogWarning("Mod {ModName} was already tracked in {CharacterName} modList", mod.Name,
                    Character.InternalName);
                return;
            }

            _mods.Add(ModFolderHelpers.FolderHasDisabledPrefix(mod.Name)
                ? new CharacterSkinEntry(mod, this, false)
                : new CharacterSkinEntry(mod, this, true));
            _logger.LogTrace("Tracking {ModName} in {CharacterName} modList", mod.Name, Character.InternalName);
            Debug.Assert(_mods.DistinctBy(m => m.Id).Count() == _mods.Count);
        }
    }

    /// <summary>
    /// 停止跟踪指定模组；若未在列表中则仅记录警告。
    /// </summary>
    public void UnTrackMod(ISkinMod mod)
    {
        lock (_modsLock)
        {
            if (!ModAlreadyAdded(mod))
            {
                _logger.LogWarning("Mod {ModName} was not tracked in {CharacterName} modList", mod.Name,
                    Character.DisplayName);
                return;
            }

            _mods.Remove(_mods.First(m => m.Mod.Equals(mod)));

            _logger.LogTrace("Stopped tracking {ModName} in {CharacterName} modList", mod.Name, Character.InternalName);
            Debug.Assert(_mods.DistinctBy(m => m.Id).Count() == _mods.Count);
        }
    }

    /// <summary>
    /// 启用指定模组：去掉文件夹名的禁用前缀，并更新条目状态。
    /// </summary>
    public void EnableMod(Guid modId)
    {
        // 重命名磁盘文件夹与更新条目状态必须在同一把锁内完成，
        // 否则并发的 Toggle/Disable 可能看到一半新一半旧的状态。
        lock (_modsLock)
        {
            try
            {
                // 重命名期间暂停监听，避免将自己触发的重命名事件当作外部变化处理。
                _watcher?.EnableRaisingEvents = false;

                var mod = _mods.First(m => m.Id == modId).Mod;

                if (!ModFolderHelpers.FolderHasDisabledPrefix(mod.Name))
                    throw new InvalidOperationException("Cannot enable a enabled mod");

                var newName = ModFolderHelpers.GetFolderNameWithoutDisabledPrefix(mod.Name);

                if (Directory.Exists(Path.Combine(AbsModsFolderPath, newName)))
                    throw new InvalidOperationException("Cannot disable a mod with the same name as a disabled mod");

                mod.Rename(newName);


                _mods.First(m => m.Mod.Equals(mod)).IsEnabled = true;
            }
            finally
            {
                _watcher?.EnableRaisingEvents = true;
            }
        }
    }

    /// <summary>
    /// 禁用指定模组：为文件夹名添加禁用前缀，并更新条目状态。
    /// </summary>
    public void DisableMod(Guid modId)
    {
        lock (_modsLock)
        {
            try
            {
                // 重命名期间暂停监听，避免将自己触发的重命名事件当作外部变化处理。
                _watcher?.EnableRaisingEvents = false;
                var mod = _mods.First(m => m.Id == modId).Mod;

                if (ModFolderHelpers.FolderHasDisabledPrefix(mod.Name))
                    throw new InvalidOperationException("Cannot disable a disabled mod");

                var newName = ModFolderHelpers.GetFolderNameWithDisabledPrefix(mod.Name);

                if (Directory.Exists(Path.Combine(AbsModsFolderPath, newName)))
                    throw new InvalidOperationException("Cannot disable a mod with the same name as a disabled mod");

                mod.Rename(newName);
                _mods.First(m => m.Mod.Equals(mod)).IsEnabled = false;
            }
            finally
            {
                _watcher?.EnableRaisingEvents = true;
            }
        }
    }

    /// <summary>
    /// 切换指定模组的启用状态。
    /// </summary>
    /// <returns>切换后为启用状态时返回 <c>true</c>，否则返回 <c>false</c>。</returns>
    public bool ToggleMod(Guid modId)
    {
        ISkinMod? mod;
        bool isEnabled;

        lock (_modsLock)
        {
            mod = _mods.FirstOrDefault(m => m.Id == modId)?.Mod;

            if (mod is null)
                throw new InvalidOperationException("Mod not found");

            isEnabled = _mods.First(m => m.Mod.Equals(mod)).IsEnabled;
        }

        if (isEnabled)
        {
            DisableMod(modId);
            return false;
        }

        EnableMod(modId);
        return true;
    }

    /// <summary>
    /// 判断指定模组是否已启用。
    /// </summary>
    public bool IsModEnabled(ISkinMod mod)
    {
        lock (_modsLock)
        {
            if (!ModAlreadyAdded(mod))
                throw new InvalidOperationException("Mod not added");

            return _mods.First(m => m.Mod.Equals(mod)).IsEnabled;
        }
    }

    /// <summary>
    /// 重命名模组，并根据当前启用状态自动保留/添加禁用前缀。
    /// </summary>
    public void RenameMod(ISkinMod mod, string newName)
    {
        lock (_modsLock)
        {
            if (!ModAlreadyAdded(mod))
                throw new InvalidOperationException("Mod not tracked");

            if (FolderAlreadyExists(newName))
                throw new InvalidOperationException("Cannot rename mod to a name that already exists");

            using var disableWatcher = DisableWatcher();

            if (IsModEnabled(mod))
            {
                var newModName = ModFolderHelpers.GetFolderNameWithoutDisabledPrefix(newName);
                mod.Rename(newModName);
            }
            else
            {
                var newModName = ModFolderHelpers.GetFolderNameWithDisabledPrefix(newName);
                mod.Rename(newModName);
            }
        }
    }

    private bool ModAlreadyAdded(ISkinMod mod)
    {
        lock (_modsLock)
            return _mods.Any(m => m.Mod.Equals(mod));
    }

    /// <summary>
    /// 释放两个文件监听器。
    /// </summary>
    public void Dispose()
    {
        _watcher?.Dispose();
        _selfWatcher?.Dispose();
        _watcher = null;
    }

    public override string ToString()
    {
        return $"{Character} ({Mods.Count} mods)";
    }

    /// <summary>
    /// 在模组文件夹已存在的前提下，返回一个在释放时恢复监听的临时禁用句柄。
    /// </summary>
    public DisableWatcher DisableWatcher()
    {
        InstantiateCharacterFolder();
        return new DisableWatcher(_watcher);
    }

    /// <summary>
    /// 检查模组文件夹中是否已存在同名文件夹（无论是否带禁用前缀）。
    /// </summary>
    public bool FolderAlreadyExists(string folderName)
    {
        if (Path.IsPathFullyQualified(folderName))
            folderName = Path.GetDirectoryName(folderName) ?? folderName;

        var enabledFolderNamePath = Path.Combine(AbsModsFolderPath,
            ModFolderHelpers.GetFolderNameWithoutDisabledPrefix(folderName));
        var disabledFolderNamePath =
            Path.Combine(AbsModsFolderPath, ModFolderHelpers.GetFolderNameWithDisabledPrefix(folderName));

        return Directory.Exists(enabledFolderNamePath) || Directory.Exists(disabledFolderNamePath);
    }


    /// <summary>
    /// 按条目 ID 删除模组：先停止跟踪，再删除整个模组文件夹。
    /// </summary>
    /// <param name="skinEntryId">模组条目 ID。</param>
    /// <param name="moveToRecycleBin">为 <c>true</c> 时移入回收站，否则直接删除。</param>
    public void DeleteModBySkinEntryId(Guid skinEntryId, bool moveToRecycleBin = true)
    {
        ISkinMod? mod = null;
        lock (_modsLock)
        {
            var skinEntry = _mods.FirstOrDefault(modEntry => modEntry.Id == skinEntryId);
            if (skinEntry is null)
                throw new InvalidOperationException("Skin entry not found");
            using var disableWatcher = DisableWatcher();
            mod = skinEntry.Mod;
            UnTrackMod(skinEntry.Mod);
        }

        using var disable = DisableWatcher();
        mod.Delete(moveToRecycleBin);
        _logger.LogInformation("{Operation} mod {ModName} from {CharacterName} modList",
            moveToRecycleBin ? "Recycled" : "Deleted", mod.Name, Character.InternalName);
    }

    /// <summary>
    /// 判断当前是否启用了多个模组。
    /// </summary>
    /// <param name="perSkin">保留参数，当前实现未使用。</param>
    public bool IsMultipleModsActive(bool perSkin = false)
    {
        lock (_modsLock)
            return _mods.Count(mod => mod.IsEnabled) > 1;
    }
}

/// <summary>
/// 模组文件夹变化事件参数。
/// </summary>
public class ModFolderChangedArgs : EventArgs
{
    /// <summary>
    /// 创建文件夹变化事件参数。
    /// </summary>
    /// <param name="newName">变化后的路径。</param>
    /// <param name="changeType">变化类型。</param>
    /// <param name="oldName">重命名前的路径，重命名时必须提供。</param>
    public ModFolderChangedArgs(string newName, ModFolderChangeType changeType, string? oldName = null)
    {
        if (changeType == ModFolderChangeType.Renamed && oldName is null)
            throw new ArgumentException("Old name must be provided when change type is renamed", nameof(oldName));

        ArgumentNullException.ThrowIfNull(newName);

        NewName = newName;
        ChangeType = changeType;
        OldName = oldName;
    }

    /// <summary>
    /// 变化后的路径。
    /// </summary>
    public string NewName { get; }

    /// <summary>
    /// 变化前的路径，仅重命名时有值。
    /// </summary>
    public string? OldName { get; }

    /// <summary>
    /// 变化类型。
    /// </summary>
    public ModFolderChangeType ChangeType { get; }
}

/// <summary>
/// 模组文件夹变化类型。
/// </summary>
public enum ModFolderChangeType
{
    /// <summary>文件夹被创建。</summary>
    Created,

    /// <summary>文件夹被删除。</summary>
    Deleted,

    /// <summary>文件夹被重命名。</summary>
    Renamed
}

/// <summary>
/// 在生命周期内暂停 <see cref="FileSystemWatcher"/> 的事件，释放时自动恢复。
/// </summary>
public class DisableWatcher : IDisposable
{
    private readonly FileSystemWatcher _watcher;

    /// <summary>
    /// 立即关闭监听器的事件触发。
    /// </summary>
    public DisableWatcher(FileSystemWatcher watcher)
    {
        ArgumentNullException.ThrowIfNull(watcher);
        _watcher = watcher;
        _watcher.EnableRaisingEvents = false;
    }

    /// <summary>
    /// 重新启用监听器的事件触发。
    /// </summary>
    public void Dispose()
    {
        _watcher.EnableRaisingEvents = true;
    }
}