using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.Entities;
using JASM.ModManager.Core.Entities.Mods.Contract;
using JASM.ModManager.Core.Entities.Mods.Exceptions;
using JASM.ModManager.Core.Helpers;
using JASM.ModManager.Core.Services.ModPresetService.JsonModels;
using JASM.ModManager.Core.Services.ModPresetService.Models;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace JASM.ModManager.Core.Services.ModPresetService;

/// <summary>
/// 模组预设服务：负责预设的创建、重命名、删除、排序、应用，以及预设的 JSON 持久化。
/// 所有公开操作串行执行，避免并发读写预设文件。
/// </summary>
/// <param name="skinManagerService">用于查询实际模组及其设置的服务。</param>
/// <param name="logger">日志记录器。</param>
/// <param name="timeProvider">时间提供者，未提供时使用系统时间。</param>
public sealed class ModPresetService(
    ISkinManagerService skinManagerService,
    ILogger<ModPresetService> logger,
    TimeProvider? timeProvider = null) : IDisposable
{
    private readonly ILogger<ModPresetService> _logger = logger;

    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    private readonly ISkinManagerService _skinManagerService = skinManagerService;

    private DirectoryInfo _settingsDirectory = null!;
    private DirectoryInfo _presetDirectory = null!;
    private const string PresetDirectoryName = "Presets";

    private readonly AsyncLock _asyncLock = new();
    private readonly List<ModPreset> _presets = new();

    private readonly JsonSerializerOptions _jsonSerializerOptions = new()
    {
        AllowTrailingCommas = true,
        WriteIndented = true
    };

    private bool _isInitialized;

    /// <summary>获取当前内存中的全部预设。</summary>
    public IEnumerable<ModPreset> GetPresets() => _presets;

    /// <summary>按名称（忽略大小写）查找预设，不存在时返回 <c>null</c>。</summary>
    public ModPreset? GetPresetOrDefault(string name) =>
        _presets.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>按名称获取预设，不存在时抛出 <see cref="ArgumentException"/>。</summary>
    public ModPreset GetPreset(string name) =>
        GetFirstModPreset(name);

    /// <summary>
    /// 从应用数据目录加载全部预设 JSON 文件；重复调用不会重复加载。
    /// </summary>
    /// <param name="appDataFolder">预设文件所在的应用数据根目录。</param>
    public async Task InitializeAsync(string appDataFolder)
    {
        if (_isInitialized)
            return;

        _settingsDirectory = new DirectoryInfo(appDataFolder);
        _settingsDirectory.Create();

        _presetDirectory = new DirectoryInfo(Path.Combine(appDataFolder, PresetDirectoryName));
        _presetDirectory.Create();


        // 单个预设文件损坏时只记录错误，不影响其余预设加载。
        foreach (var jsonPreset in _presetDirectory.EnumerateFiles("*.json"))
        {
            try
            {
                var preset =
                    JsonSerializer.Deserialize<JsonModPreset>(await File.ReadAllTextAsync(jsonPreset.FullName)
                        .ConfigureAwait(false));

                if (preset is not null)
                    _presets.Add(ModPreset.FromJson(Path.GetFileNameWithoutExtension(jsonPreset.Name), preset));
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Failed to load preset from {PresetPath}", jsonPreset.FullName);
            }
        }

        _logger.LogDebug("Loaded {PresetCount} presets", _presets.Count);
        _isInitialized = true;
    }


    /// <summary>
    /// 创建新预设。
    /// </summary>
    /// <param name="name">预设名称，必须非空、不含非法文件名字符且不与现有预设重名。</param>
    /// <param name="createEmptyPreset">为 <c>true</c> 时创建空预设，否则用当前已启用的模组填充。</param>
    public async Task CreatePresetAsync(string name, bool createEmptyPreset = true)
    {
        using var _ = await LockAsync().ConfigureAwait(false);
        name = name.Trim();

        AssertIsValidPresetName(name);


        var nextIndex = GetNextPresetIndex();
        var preset = ModPreset.Create(name, nextIndex);
        _presets.Add(preset);

        var modEntries = createEmptyPreset
            ? new List<ModPresetEntry>()
            : await GetModsAsModEntriesAsync().ConfigureAwait(false);


        preset.AddMods(modEntries);

        await WritePresetsAsync().ConfigureAwait(false);
    }

    //public async Task SaveActiveModsToPresetAsync(string presetName)
    //{
    //    using var _ = await LockAsync().ConfigureAwait(false);

    //    var preset = GetFirstModPreset(presetName);

    //    var modEntries = await GetActiveModsAsModEntriesAsync().ConfigureAwait(false);

    //    preset._mods.Clear();
    //    preset._mods.AddRange(modEntries);

    //    await WritePresetsAsync().ConfigureAwait(false);
    //}

    /// <summary>
    /// 从预设中移除指定模组条目（条目不存在时静默忽略）。
    /// </summary>
    public async Task DeleteModEntryAsync(string presetName, Guid modId, CancellationToken cancellationToken = default)
    {
        using var _ = await LockAsync(cancellationToken).ConfigureAwait(false);

        var preset = GetFirstModPreset(presetName);
        AssertIsEditable(preset.Name);

        var modEntry = preset.Mods.FirstOrDefault(m => m.ModId == modId);
        if (modEntry != null)
        {
            preset.RemoveMods([modEntry]);
        }

        await WritePresetsAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 将指定模组添加到预设中。
    /// </summary>
    /// <returns>新加入的预设条目。</returns>
    /// <exception cref="InvalidOperationException">模组不存在或已在预设中时抛出。</exception>
    public async Task<ModPresetEntry> AddModEntryAsync(string presetName, Guid modId,
        CancellationToken cancellationToken = default)
    {
        using var _ = await LockAsync(cancellationToken).ConfigureAwait(false);

        var preset = GetFirstModPreset(presetName);
        AssertIsEditable(preset.Name);

        var allMods = await GetModsAsModEntriesAsync(true, cancellationToken).ConfigureAwait(false);

        var modEntry = allMods.FirstOrDefault(m => m.ModId == modId);
        if (modEntry is null)
            throw new InvalidOperationException("Mod to add to preset not found");

        if (preset.Mods.Any(m => m.ModId == modId))
            throw new InvalidOperationException("Mod already exists in preset");

        preset.AddMods([modEntry]);

        await WritePresetsAsync(cancellationToken).ConfigureAwait(false);

        return modEntry;
    }

    /// <summary>
    /// 重新读取模组当前设置并刷新预设中的条目（保留原有加入时间）。
    /// </summary>
    /// <returns>刷新后的预设条目。</returns>
    public async Task<ModPresetEntry> UpdateModEntry(string presetName, Guid modId)
    {
        using var _ = await LockAsync().ConfigureAwait(false);

        var preset = GetFirstModPreset(presetName);
        AssertIsEditable(preset.Name);

        var existingModEntry = preset.Mods.FirstOrDefault(m => m.ModId == modId)
                               ?? throw new InvalidOperationException("Mod to update in preset not found");

        var mod = _skinManagerService.GetModById(modId) ??
                  throw new InvalidOperationException("Mod to update in preset not found");

        var modSettings = await mod.Settings.TryReadSettingsAsync(useCache: false).ConfigureAwait(false) ??
                          throw new ModSettingsNotFoundException($"Could not read mod settings for {mod.FullPath}");


        var updatedModEntry = ModPresetEntry.FromSkinMod(mod, modSettings);
        updatedModEntry.AddedAt = existingModEntry.AddedAt;

        preset.RemoveMods([existingModEntry]);
        preset.AddMods([updatedModEntry]);


        await WritePresetsAsync().ConfigureAwait(false);

        return updatedModEntry;
    }

    /// <summary>
    /// 用另一个模组替换预设中的条目，并保留原条目的偏好设置。
    /// </summary>
    /// <param name="oldModPreferences">旧条目的偏好设置，提供时覆盖新模组的偏好。</param>
    /// <returns>替换后的预设条目。</returns>
    public async Task<ModPresetEntry> ReplaceModEntryAsync(string presetName, Guid newModId, Guid oldModId,
        IEnumerable<KeyValuePair<string, string>>? oldModPreferences = null)
    {
        using var _ = await LockAsync().ConfigureAwait(false);

        if (oldModId == newModId)
            throw new InvalidOperationException("Old mod Id and new mod Id are the same");

        var preset = GetFirstModPreset(presetName);
        AssertIsEditable(preset.Name);

        var oldModEntry = preset.Mods.FirstOrDefault(m => m.ModId == oldModId)
                          ?? throw new InvalidOperationException("Mod to update in preset not found");

        var newMod = _skinManagerService.GetModById(newModId) ??
                     throw new InvalidOperationException("New mod to replace in preset not found");

        var newModSettings = await newMod.Settings.TryReadSettingsAsync(useCache: false).ConfigureAwait(false) ??
                             throw new ModSettingsNotFoundException(
                                 $"Could not read mod settings for {newMod.FullPath}");

        var updatedModEntry = ModPresetEntry.FromSkinMod(newMod, newModSettings);


        updatedModEntry.AddedAt = _timeProvider.GetLocalNow().DateTime;
        if (oldModPreferences is not null)
            updatedModEntry.UpdatePreferences(oldModPreferences);

        preset.RemoveMods([oldModEntry]);
        preset.AddMods([updatedModEntry]);

        await WritePresetsAsync().ConfigureAwait(false);
        return updatedModEntry;
    }

    /// <summary>
    /// 切换预设的只读状态；只读预设不允许增删改条目。
    /// </summary>
    public async Task ToggleReadOnlyAsync(string presetName)
    {
        using var _ = await LockAsync().ConfigureAwait(false);

        var preset = GetFirstModPreset(presetName);
        preset.IsReadOnly = !preset.IsReadOnly;

        await WritePresetsAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// 删除预设及其对应的 JSON 文件；只读预设不允许删除。
    /// </summary>
    public async Task DeletePresetAsync(string presetName)
    {
        using var _ = await LockAsync().ConfigureAwait(false);

        var preset = GetFirstModPreset(presetName);
        AssertIsEditable(preset.Name);

        _presets.Remove(preset);

        var presetPath = GetPresetPath(presetName);
        if (File.Exists(presetPath))
            File.Delete(presetPath);
    }

    /// <summary>
    /// 重命名预设；新名称必须合法且不与现有预设重名，旧文件会在写盘时被清理。
    /// </summary>
    public async Task RenamePresetAsync(string oldName, string newName)
    {
        using var _ = await LockAsync().ConfigureAwait(false);

        oldName = oldName.Trim();
        newName = newName.Trim();

        if (oldName.IsNullOrEmpty())
            throw new ArgumentException("Old name cannot be null or whitespace", nameof(oldName));

        AssertIsValidPresetName(newName);

        var preset = GetFirstModPreset(oldName);

        AssertIsEditable(preset.Name);

        preset.Name = newName;

        await WritePresetsAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// 应用预设：启用预设内的模组并写入其偏好设置，同时禁用不在预设中的模组。
    /// 无法解析的条目会被标记为缺失但不会中断流程。
    /// </summary>
    public async Task ApplyPresetAsync(string presetName, CancellationToken cancellationToken = default)
    {
        using var _ = await LockAsync(cancellationToken).ConfigureAwait(false);

        var preset = GetFirstModPreset(presetName);

        var allModEntries = preset.Mods;
        var missingMods = new List<ModPresetEntry>();

        var allModLists = _skinManagerService.CharacterModLists.ToArray();
        var allMods = allModLists.SelectMany(c => c.Mods).ToArray();

        var modEntryToMod = new Dictionary<ModPresetEntry, CharacterSkinEntry>();

        foreach (var modEntry in allModEntries)
        {
            var mod = ResolveModFromPresetEntry(allMods, modEntry);

            if (mod is not null)
            {
                modEntryToMod.Add(modEntry, mod);
                modEntry.IsMissing = false;
                continue;
            }

            _logger.LogWarning("Could not find mod with Id {ModEntryId} at path {ModEntryPath}", modEntry.Name,
                modEntry.FullPath);

            missingMods.Add(modEntry);
            modEntry.IsMissing = true;
        }

        cancellationToken.ThrowIfCancellationRequested();
        // 遍历全部模组：在预设中的启用并写入偏好设置，不在预设中的禁用。
        foreach (var characterSkinEntry in allMods)
        {
            var modList = characterSkinEntry.ModList;
            var enableMod = modEntryToMod.Values.Any(ske => ske.Id == characterSkinEntry.Id);

            if (enableMod)
            {
                if (!characterSkinEntry.IsEnabled)
                {
                    modList.EnableMod(characterSkinEntry.Id);
                }

                // 将预设中保存的偏好设置写回模组

                var modEntry = modEntryToMod.First(ske => ske.Value.Id == characterSkinEntry.Id).Key;

                ModSettings? modSettings;

                try
                {
                    modSettings = await characterSkinEntry.Mod.Settings
                        .TryReadSettingsAsync(useCache: false, cancellationToken: CancellationToken.None)
                        .ConfigureAwait(false);


                    if (modSettings is null)
                        throw new ModSettingsNotFoundException(
                            $"Could not read mod settings for {characterSkinEntry.Mod.FullPath}");
                }
                catch (Exception e)
                {
                    _logger.LogError(e, "Failed to read mod settings for {ModFullPath}",
                        characterSkinEntry.Mod.FullPath);
                    continue;
                }

                modSettings.SetPreferences(modEntry.Preferences is not null
                    ? new Dictionary<string, string>(modEntry.Preferences)
                    : null);

                await characterSkinEntry.Mod.Settings.SaveSettingsAsync(modSettings).ConfigureAwait(false);
            }
            else
            {
                if (characterSkinEntry.IsEnabled)
                {
                    modList.DisableMod(characterSkinEntry.Id);
                }
            }
        }

        await WritePresetsAsync(cancellationToken).ConfigureAwait(false);
    }


    /// <summary>
    /// 复制预设，新预设名称为原名称加 " (Copy)" 后缀。
    /// </summary>
    public async Task DuplicatePresetAsync(string presetName)
    {
        using var _ = await LockAsync().ConfigureAwait(false);

        var preset = GetFirstModPreset(presetName);

        var nextIndex = GetNextPresetIndex();
        var newPreset = ModPreset.Create(preset.Name + " (Copy)", nextIndex);

        AssertIsValidPresetName(newPreset.Name);

        newPreset.AddMods(preset.Mods.Select(m => m.Duplicate()));

        _presets.Add(newPreset);

        await WritePresetsAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// 按给定顺序保存预设排序索引；顺序数量必须与现有预设数量一致。
    /// </summary>
    public async Task SavePresetOrderAsync(IEnumerable<string> presetNamesOrder)
    {
        using var _ = await LockAsync().ConfigureAwait(false);

        var presetOrder = presetNamesOrder.ToList();

        if (presetOrder.Count != _presets.Count)
            throw new ArgumentException("Preset order count does not match preset count");

        var index = 0;
        foreach (var presetName in presetOrder)
        {
            var preset = GetFirstModPreset(presetName);
            preset.Index = index;
            index++;
        }

        await WritePresetsAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// 查找每个指定模组所属的预设集合。
    /// </summary>
    /// <returns>模组 ID 到包含该模组的预设数组的映射。</returns>
    public async Task<Dictionary<Guid, ModPreset[]>> FindPresetsForModsAsync(IEnumerable<Guid> modIds, CancellationToken cancellationToken = default)
    {
        using var _ = await LockAsync(cancellationToken).ConfigureAwait(false);


        var mapping = new Dictionary<Guid, ModPreset[]>();

        foreach (var modId in modIds)
        {
            var presetsForMod = new List<ModPreset>();
            foreach (var modPreset in GetPresets())
            {
                if (modPreset.Mods.Any(m => m.ModId == modId))
                    presetsForMod.Add(modPreset);
            }

            mapping.Add(modId, presetsForMod.ToArray());
        }

        return mapping;
    }


    // 全量写回所有预设，并删除已不存在于内存列表中的残留 JSON 文件（如重命名后的旧文件）。
    private async Task WritePresetsAsync(CancellationToken cancellationToken = default)
    {
        foreach (var preset in _presets)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var presetPath = GetPresetPath(preset.Name);
            var json = JsonSerializer.Serialize(preset.ToJson(), _jsonSerializerOptions);
            await File.WriteAllTextAsync(presetPath, json, cancellationToken).ConfigureAwait(false);
        }


        foreach (var presetFile in _presetDirectory.EnumerateFiles())
        {
            if (_presets.All(p =>
                    !p.Name.Equals(Path.GetFileNameWithoutExtension(presetFile.Name),
                        StringComparison.OrdinalIgnoreCase)))
            {
                presetFile.Delete();
            }
        }
    }

    private int GetNextPresetIndex() => _presets.Count == 0 ? 0 : _presets.Max(p => p.Index) + 1;

    // 并行读取每个模组的设置并生成预设条目；结果使用并发集合收集，顺序不保证。
    private async Task<List<ModPresetEntry>> GetModsAsModEntriesAsync(bool includeDisabled = false,
        CancellationToken cancellationToken = default)
    {
        var options = includeDisabled ? GetOptions.All : GetOptions.Enabled;
        var enabledMods = _skinManagerService.GetAllMods(options);

        var modEntries = new ConcurrentBag<ModPresetEntry>();

        await Parallel.ForEachAsync(enabledMods, cancellationToken, async (characterSkinEntry, ct) =>
        {
            var modSettings = await characterSkinEntry.Mod.Settings
                .TryReadSettingsAsync(useCache: false, cancellationToken: ct)
                .ConfigureAwait(false);

            if (modSettings is null)
                throw new ModSettingsNotFoundException(
                    $"Could not read mod settings for {characterSkinEntry.Mod.FullPath}");

            var modEntry = ModPresetEntry.FromSkinMod(characterSkinEntry.Mod, modSettings);
            modEntries.Add(modEntry);
        }).ConfigureAwait(false);

        return modEntries.ToList();
    }

    private string GetPresetPath(string name) => Path.Combine(_presetDirectory.FullName, $"{name}.json");

    /// <summary>
    /// 按名称获取预设；预设不存在时抛出 <see cref="ArgumentException"/>。
    /// </summary>
    private ModPreset GetFirstModPreset(string presetName) =>
        GetPresetOrDefault(presetName) ??
        throw new ArgumentException($"Preset with name {presetName} not found", nameof(presetName));

    // 预设名称需非空、不含非法文件名字符，且不与现有预设重名（忽略大小写）。
    private bool IsValidPresetName([NotNullWhen(true)] string? name) =>
        !name.IsNullOrEmpty() && name.IndexOfAny(Path.GetInvalidFileNameChars()) == -1 &&
        !_presets.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private void AssertIsValidPresetName([NotNull] string? name)
    {
        if (!IsValidPresetName(name))
            throw new InvalidOperationException(
                $"The preset name '{name}' cannot be empty and must be unique among preset names");
    }

    private void AssertIsEditable(string presetName)
    {
        var preset = GetFirstModPreset(presetName);

        if (preset.IsReadOnly)
            throw new InvalidOperationException($"Preset '{presetName}' is set to read-only");
    }

    // 为避免竞态条件，所有预设相关操作统一加锁。
    // 注意：多个操作（如 CreatePresetAsync / ApplyPresetAsync）在持锁期间会并行读取全部模组设置并写盘，
    // 耗时容易超过 2 秒；原先的 2 秒上限会让第二个调用方超时后“无锁继续”，从而破坏互斥，因此放宽到 30 秒。
    private Task<LockReleaser> LockAsync(CancellationToken cancellationToken = default) =>
        _asyncLock.LockAsync(TimeSpan.FromSeconds(30), cancellationToken);

    /// <summary>释放内部异步锁。</summary>
    public void Dispose() => _asyncLock.Dispose();


    /// <summary>
    /// 重新解析所有预设条目与实际模组的对应关系：
    /// 更新失效的模组 ID、标记缺失条目，并在有变化时写回磁盘。
    /// </summary>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        using var _ = await LockAsync(cancellationToken).ConfigureAwait(false);

        var allMods = _skinManagerService.GetAllMods(GetOptions.All);

        var anyChanges = false;

        foreach (var preset in _presets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var mod in preset.Mods)
            {
                var characterSkinEntry = ResolveModFromPresetEntry(allMods, mod);

                if (characterSkinEntry is null)
                {
                    _logger.LogInformation("Could not resolve mod preset entry at path {ModFullPath}", mod.FullPath);

                    mod.IsMissing = true;
                    anyChanges = true;
                    continue;
                }

                if (characterSkinEntry.Id != mod.ModId)
                {
                    _logger.LogInformation(
                        "Resolved mod preset entry {ModFullPath} to {CharacterSkinEntryFullPath}, updating preset modId",
                        mod.FullPath,
                        characterSkinEntry.Mod.FullPath);

                    mod.ModId = characterSkinEntry.Id;
                    anyChanges = true;
                    continue;
                }

                mod.IsMissing = false;
            }
        }

        if (anyChanges)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await WritePresetsAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    // 依次尝试：按模组 ID 匹配 -> 按绝对路径比较 -> 按模组文件夹比较，全部失败返回 null。
    private CharacterSkinEntry? ResolveModFromPresetEntry(ICollection<CharacterSkinEntry> mods,
        ModPresetEntry modPresetEntry)
    {
        var mod = mods.FirstOrDefault(m => m.Id == modPresetEntry.ModId);

        if (mod is not null)
            return mod;

        mod = mods.FirstOrDefault(m => m.Mod.FullPath.AbsPathCompare(modPresetEntry.FullPath));

        if (mod is not null)
            return mod;

        mod = mods.FirstOrDefault(m => ModFolderHelpers.AbsModFolderCompare(m.Mod.FullPath, modPresetEntry.FullPath));

        return mod;


        // TODO: 尝试从路径中解析分类、角色与模组名，以确保完全准确
        //var modByName = mods
        //    .Where(ske => ModFolderHelpers.FolderNameEquals(ske.Mod.Name, modPresetEntry.Name)).ToArray();

        //if (modByName.Length == 1)
        //    return modByName[0];

        //return null;
    }
}