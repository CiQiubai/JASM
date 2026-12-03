using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.Entities;
using JASM.ModManager.Core.Entities.Mods;
using JASM.ModManager.Core.Helpers;
using Microsoft.Extensions.Logging;
using System.Diagnostics.CodeAnalysis;

namespace JASM.ModManager.Core.Services;

/// <summary>
/// 用户偏好服务：在模组设置文件与 3DMigoto 的 <c>d3dx_user.ini</c> 之间双向同步模组偏好设置。
/// </summary>
/// <param name="skinManagerService">提供 3DMigoto 根目录、Mods 目录及模组列表的服务。</param>
/// <param name="logger">日志记录器。</param>
public class UserPreferencesService(
    ISkinManagerService skinManagerService,
    ILogger<UserPreferencesService> logger)
{
    private readonly ILogger<UserPreferencesService> _logger = logger;

    private readonly ISkinManagerService _skinManagerService = skinManagerService;

    private DirectoryInfo _threeMigotoFolder = null!;
    private DirectoryInfo _activeModsFolder = null!;
    private static string _d3dxUserIni = Constants.UserIniFileName;


    /// <summary>
    /// 从模组管理器获取 3DMigoto 根目录与 Mods 目录，完成服务初始化。
    /// </summary>
    public Task InitializeAsync()
    {
        _threeMigotoFolder = new DirectoryInfo(_skinManagerService.ThreeMigotoRootfolder);
        _activeModsFolder = new DirectoryInfo(_skinManagerService.ActiveModsFolderPath);

        return Task.CompletedTask;
    }

    /// <summary>
    /// 将 <c>d3dx_user.ini</c> 中的偏好设置保存到各模组的设置文件，覆盖设置文件中已有的偏好。
    /// 需先在 3DMigoto 中按 F10 刷新，使其把新偏好写入 <c>d3dx_user.ini</c>，再调用本方法持久化。
    /// </summary>
    /// <param name="modId">仅保存指定模组；为 <c>null</c> 或空 Guid 时处理所有已启用模组。</param>
    /// <returns>成功返回 <c>true</c>；3DMigoto 目录或 <c>d3dx_user.ini</c> 不存在时返回 <c>false</c>。</returns>
    public async Task<bool> SaveModPreferencesAsync(Guid? modId = null)
    {
        if (!_threeMigotoFolder.Exists)
        {
            _logger.LogWarning("3DMigoto folder does not exist");
            return false;
        }

        var d3dxUserIni = new FileInfo(Path.Combine(_threeMigotoFolder.FullName, _d3dxUserIni));
        if (!d3dxUserIni.Exists)
        {
            _logger.LogInformation("d3dx_user.ini does not exist in 3DMigoto folder");
            return false;
        }

        var lines = await File.ReadAllLinesAsync(d3dxUserIni.FullName).ConfigureAwait(false);

        var activeMods = _skinManagerService.GetAllMods(GetOptions.Enabled).AsEnumerable();

        if (modId is not null && modId != Guid.Empty)
            activeMods = activeMods.Where(ske => ske.Mod.Id == modId);

        foreach (var characterSkinEntry in activeMods)
        {
            var modSettings = await characterSkinEntry.Mod.Settings.TryReadSettingsAsync(false).ConfigureAwait(false);
            if (modSettings is null)
                continue;

            var existingModPref = FindExistingModPref(_activeModsFolder.FullName, lines, characterSkinEntry);


            // 仅收集真正带键值对的条目，跳过纯路径匹配项。
            var keyValues = existingModPref
                .Where(x => x.HasKeyValue || x.KeyValuePair is not null)
                .Select(x => x.KeyValuePair!.Value);

            var pref = new Dictionary<string, string>(keyValues);
            modSettings.SetPreferences(pref);

            await characterSkinEntry.Mod.Settings.SaveSettingsAsync(modSettings).ConfigureAwait(false);
        }

        return true;
    }


    /// <summary>
    /// 从 <c>d3dx_user.ini</c> 中删除指定模组的偏好设置行。
    /// </summary>
    /// <param name="resetOnlyEnabledMods">为 <c>true</c> 时只清理已启用的模组，否则清理全部模组。</param>
    public async Task Clear3DMigotoModPreferencesAsync(bool resetOnlyEnabledMods)
    {
        var getOption = resetOnlyEnabledMods ? GetOptions.Enabled : GetOptions.All;

        var mods = _skinManagerService.GetAllMods(getOption);

        if (!_threeMigotoFolder.Exists)
            throw new DirectoryNotFoundException($"3DMigoto folder not found at {_threeMigotoFolder.FullName}");

        var d3dxUserIni = new FileInfo(Path.Combine(_threeMigotoFolder.FullName, _d3dxUserIni));
        if (!d3dxUserIni.Exists)
        {
            _logger.LogDebug("d3dx_user.ini does not exist in 3DMigoto folder");
            return;
        }

        var lines = (await File.ReadAllLinesAsync(d3dxUserIni.FullName).ConfigureAwait(false)).ToList();

        foreach (var characterSkinEntry in mods)
        {
            var existingModPref = FindExistingModPref(_activeModsFolder.FullName, lines, characterSkinEntry);

            // 逆序删除，避免前面的删除导致后面记录的行号偏移。
            var reversedList = existingModPref.ToList();
            reversedList.Reverse();
            foreach (var pref in reversedList)
            {
                lines.RemoveAt(pref.Index);
            }
        }

        await File.WriteAllLinesAsync(d3dxUserIni.FullName, lines).ConfigureAwait(false);
        _logger.LogInformation("3DMigoto mod preferences cleared for {ModTypes}", getOption.ToString());
    }

    /// <summary>
    /// 用模组设置文件中的偏好覆盖 <c>d3dx_user.ini</c> 中对应模组的偏好行。
    /// </summary>
    /// <param name="modId">仅处理指定模组；为 <c>null</c> 或空 Guid 时处理所有已启用模组。</param>
    /// <returns>成功返回 <c>true</c>；3DMigoto 目录、<c>d3dx_user.ini</c> 或 Constants 节不存在时返回 <c>false</c>。</returns>
    public async Task<bool> SetModPreferencesAsync(Guid? modId = null, CancellationToken cancellationToken = default)
    {
        if (!_threeMigotoFolder.Exists)
        {
            _logger.LogWarning("3DMigoto folder does not exist");
            return false;
        }


        var d3dxUserIni = new FileInfo(Path.Combine(_threeMigotoFolder.FullName, _d3dxUserIni));
        if (!d3dxUserIni.Exists)
        {
            _logger.LogInformation("d3dx_user.ini does not exist in 3DMigoto folder");
            return false;
        }

        var lines =
            (await File.ReadAllLinesAsync(d3dxUserIni.FullName, cancellationToken).ConfigureAwait(false)).ToList();

        // 找不到 Constants 节时用一个不可能出现的占位字符串代替，使 IndexOf 返回 -1。
        var constantSectionIndex =
            lines.IndexOf(lines.FirstOrDefault(x => IniConfigHelpers.IsSection(x, "Constants")) ?? "SomeString");

        if (constantSectionIndex == -1)
        {
            _logger.LogWarning("Constants section not found in d3dx_user.ini");
            return false;
        }


        // 跳过设置无法读取或偏好为空的模组，避免把空偏好写入 ini。
        var activeMods = _skinManagerService.GetAllMods(GetOptions.Enabled)
            .OrderBy(ske => ske.ModList.Character.InternalName.Id)
            .Where(ske => !ske.Mod.Settings.TryGetSettings(out var modSettings) || modSettings.Preferences.Count != 0);

        if (modId is not null && modId != Guid.Empty)
            activeMods = activeMods.Where(ske => ske.Mod.Id == modId);


        foreach (var characterSkinEntry in activeMods)
        {
            var modSettings = await characterSkinEntry.Mod.Settings.TryReadSettingsAsync(false, cancellationToken)
                .ConfigureAwait(false);
            if (modSettings is null || modSettings.Preferences.Count == 0)
                continue;


            var modSettingsPref = modSettings.Preferences
                .Select(kv => CreateUserIniPreference(_activeModsFolder.FullName, characterSkinEntry, kv))
                .Where(pref => pref.HasKeyValue)
                .ToArray();

            var existingModPref = FindExistingModPref(_activeModsFolder.FullName, lines, characterSkinEntry);

            // 先移除该模组已存在的偏好行（逆序删除以避免行号偏移）
            var reversedList = existingModPref.ToList();
            reversedList.Reverse();
            foreach (var pref in reversedList)
            {
                lines.RemoveAt(pref.Index);
            }

            // 再从模组设置中写入新的偏好行

            // 沿用原第一行的位置；没有旧行时插入到 Constants 节后两行处
            var i = existingModPref.FirstOrDefault()?.Index ?? constantSectionIndex + 2;
            foreach (var iniPreference in modSettingsPref)
            {
                lines.Insert(i, iniPreference);
            }
        }

        // 对 Constants 节之后的模组偏好行按字典序排序，保持 ini 内容稳定。
        var rootModFolderPrefix = CreateModRootPrefix(_activeModsFolder.FullName);
        var lastModIndex = lines.FindLastIndex(
            x => x.StartsWith(rootModFolderPrefix, StringComparison.OrdinalIgnoreCase));

        if (lastModIndex != -1)
        {
            lines.Sort(constantSectionIndex + 1, lastModIndex - constantSectionIndex,
                StringComparer.OrdinalIgnoreCase);
        }


        await File.WriteAllLinesAsync(d3dxUserIni.FullName, lines, cancellationToken).ConfigureAwait(false);

        return true;
    }


    /// <summary>
    /// 清空模组设置文件中的偏好设置（不改动 <c>d3dx_user.ini</c>）。
    /// </summary>
    /// <param name="resetOnlyEnabledMods">为 <c>true</c> 时只重置已启用模组，否则重置全部模组。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task ResetPreferencesAsync(bool resetOnlyEnabledMods, CancellationToken cancellationToken = default)
    {
        var getOption = resetOnlyEnabledMods ? GetOptions.Enabled : GetOptions.All;
        var activeMods = _skinManagerService.GetAllMods(getOption);


        await Parallel.ForEachAsync(activeMods, cancellationToken, async (characterSkinEntry, ct) =>
        {
            var modSettings =
                await characterSkinEntry.Mod.Settings.TryReadSettingsAsync(false, ct).ConfigureAwait(false);
            if (modSettings is null)
                return;

            modSettings.SetPreferences(null);
            await characterSkinEntry.Mod.Settings.SaveSettingsAsync(modSettings, cancellationToken: ct)
                .ConfigureAwait(false);
        }).ConfigureAwait(false);
    }

    // 在 ini 行中查找属于指定模组的所有偏好行，并记录其在集合中的行号。
    private List<IniPreference> FindExistingModPref(string rootModFolderPath, ICollection<string> lines,
        CharacterSkinEntry skinEntry)
    {
        // 形如 $\Mods\Character\dehya\modfolder\ 的命名空间前缀
        var modNameSpace = CreateUserIniPreference(rootModFolderPath, skinEntry);

        var modIndexes = new List<IniPreference>();


        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines.ElementAt(i);

            if (line.StartsWith(modNameSpace, StringComparison.OrdinalIgnoreCase))
            {
                var keyValue = line.Replace(modNameSpace, "").Split("=", StringSplitOptions.TrimEntries);

                // 不是 "key = value" 形式的行（例如空行或注释）直接跳过
                if (keyValue.Length != 2)
                    continue;

                modIndexes.Add(CreateUserIniPreference(rootModFolderPath, skinEntry,
                    new KeyValuePair<string, string>(keyValue[0], keyValue[1])));

                modIndexes.Last().Index = i;
            }
        }

        return modIndexes;
    }

    // 根据模组所属分类、角色和名称构造 ini 偏好项；提供键值对时一并带上。
    private IniPreference CreateUserIniPreference(string rootModFolderPath, CharacterSkinEntry skinEntry,
        KeyValuePair<string, string>? keyValueTuple = null)
    {
        // 形如 $\mods\ 的根前缀
        var rootPath = CreateModRootPrefix(rootModFolderPath);

        return new IniPreference(rootPath,
            skinEntry.ModList.Character.ModCategory.InternalName,
            skinEntry.ModList.Character.InternalName,
            skinEntry.Mod.Name,
            keyValueTuple);
    }

    // 取 Mods 目录的最后一级名称并拼接成 3DMigoto 使用的 $\mods\ 前缀。
    private string CreateModRootPrefix(string rootModFolderPath)
    {
        var separator = Path.DirectorySeparatorChar;
        rootModFolderPath = rootModFolderPath.TrimEnd(separator);

        // 形如 $\mods\
        return "$" + separator + rootModFolderPath.Split(separator).Last() +
               separator;
    }

    /// <summary>
    /// <c>d3dx_user.ini</c> 中的一条模组偏好记录，包含其在文件中的行号与完整行文本。
    /// 比较与哈希均基于忽略大小写的 <see cref="FullPath"/>。
    /// </summary>
    internal class IniPreference : IEquatable<IniPreference>
    {
        /// <summary>该记录在 ini 行集合中的索引；未知时为 -1。</summary>
        public int Index { get; set; } = -1;

        /// <summary>完整行文本（小写），格式为路径前缀加 <c>key = value</c>。</summary>
        public string FullPath { get; }

        /// <summary>模组分类名（小写）。</summary>
        public string Category { get; }

        /// <summary>角色内部名（小写）。</summary>
        public string Character { get; }

        /// <summary>模组名称（小写）。</summary>
        public string ModName { get; }

        /// <summary>偏好键值对；仅表示路径、不含具体键值时为 <c>null</c>。</summary>
        public KeyValuePair<string, string>? KeyValuePair { get; set; }

        /// <summary>
        /// 构造偏好记录，所有文本均转为小写以便与 3DMigoto 写入的内容进行忽略大小写比较。
        /// </summary>
        public IniPreference(
            string modRoot,
            string category,
            string character,
            string modName,
            KeyValuePair<string, string>? keyValueTuple = null)
        {
            Category = category.ToLower();
            Character = character.ToLower();
            ModName = modName.ToLower();
            KeyValuePair = keyValueTuple is null
                ? null
                : new KeyValuePair<string, string>(keyValueTuple.Value.Key.ToLower(),
                    keyValueTuple.Value.Value.ToLower());

            var separator = Path.DirectorySeparatorChar;

            // 完整行文本 = 根前缀 + 分类\角色\模组名\ ，有键值对时再追加 "key = value"
            FullPath = modRoot + category + separator + character + separator + modName + separator;
            if (keyValueTuple is not null)
                FullPath += $"{keyValueTuple.Value.Key} = {keyValueTuple.Value.Value}";

            FullPath = FullPath.ToLower();
        }

        /// <summary>返回完整行文本。</summary>
        public override string ToString() => FullPath;

        /// <summary>隐式转换为完整行文本，便于直接与 ini 行做字符串比较。</summary>
        public static implicit operator string(IniPreference iniPreference) => iniPreference.FullPath;

        /// <summary>是否包含具体的偏好键值对。</summary>
        [MemberNotNullWhen(true, nameof(KeyValuePair))]
        public bool HasKeyValue => KeyValuePair is not null;

        /// <summary>忽略大小写比较键名。</summary>
        public bool KeyEquals(string key) => KeyValuePair?.Key.Equals(key, StringComparison.OrdinalIgnoreCase) ?? false;

        /// <summary>忽略大小写比较值。</summary>
        public bool ValueEquals(string value) =>
            KeyValuePair?.Value.Equals(value, StringComparison.OrdinalIgnoreCase) ?? false;

        /// <summary>按完整行文本（忽略大小写）判断两条记录是否相同。</summary>
        public bool Equals(IniPreference? other)
        {
            if (ReferenceEquals(null, other))
                return false;
            if (ReferenceEquals(this, other))
                return true;
            return FullPath.Equals(other.FullPath, StringComparison.OrdinalIgnoreCase);
        }

        public override bool Equals(object? obj)
        {
            if (ReferenceEquals(null, obj))
                return false;
            if (ReferenceEquals(this, obj))
                return true;
            if (obj.GetType() != GetType())
                return false;
            return Equals((IniPreference)obj);
        }

        /// <summary>基于忽略大小写的完整行文本生成哈希值。</summary>
        public override int GetHashCode()
        {
            var hashCode = new HashCode();
            hashCode.Add(FullPath, StringComparer.OrdinalIgnoreCase);
            return hashCode.ToHashCode();
        }

        public static bool operator ==(IniPreference? left, IniPreference? right)
        {
            return Equals(left, right);
        }

        public static bool operator !=(IniPreference? left, IniPreference? right)
        {
            return !Equals(left, right);
        }
    }
}