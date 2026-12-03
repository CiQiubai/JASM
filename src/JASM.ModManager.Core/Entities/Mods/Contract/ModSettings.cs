using JASM.ModManager.Core.Contracts.Entities;
using JASM.ModManager.Core.Entities.Mods.FileModels;
using JASM.ModManager.Core.Entities.Mods.Helpers;
using JASM.ModManager.Core.Helpers;

namespace JASM.ModManager.Core.Entities.Mods.Contract;

/// <summary>
/// 模组的持久化设置（自定义名称、作者、版本、预览图、合并 ini 路径等）。
/// </summary>
public record ModSettings
{
    /// <summary>
    /// 创建模组设置实例。所有可选参数为 <c>null</c> 时使用默认值。
    /// </summary>
    /// <param name="id">模组唯一标识。</param>
    /// <param name="customName">用户自定义名称。</param>
    /// <param name="author">模组作者。</param>
    /// <param name="version">模组版本。</param>
    /// <param name="modUrl">模组来源页面地址。</param>
    /// <param name="imagePath">预览图路径。</param>
    /// <param name="characterSkinOverride">角色皮肤覆盖标识。</param>
    /// <param name="description">模组描述。</param>
    /// <param name="dateAdded">添加到管理器的时间。</param>
    /// <param name="lastChecked">最后一次检查更新的时间。</param>
    /// <param name="mergedIniPath">合并 ini 文件路径。</param>
    /// <param name="ignoreMergedIni">为 <c>true</c> 时忽略合并 ini（不进行按键切换）。</param>
    /// <param name="preferences">自定义键值偏好。</param>
    public ModSettings(Guid id, string? customName = null, string? author = null, string? version = null,
        Uri? modUrl = null, Uri? imagePath = null, string? characterSkinOverride = null, string? description = null,
        DateTime? dateAdded = null,
        DateTime? lastChecked = null, Uri? mergedIniPath = null, bool ignoreMergedIni = false,
        Dictionary<string, string>? preferences = null)
    {
        Id = id;
        CustomName = customName;
        Author = author;
        Version = version;
        ModUrl = modUrl;
        ImagePath = imagePath;
        CharacterSkinOverride = characterSkinOverride;
        Description = description;
        DateAdded = dateAdded;
        LastChecked = lastChecked;
        MergedIniPath = mergedIniPath;
        IgnoreMergedIni = ignoreMergedIni;
        _preferences = preferences;
    }

    /// <summary>
    /// 创建设置的深拷贝，并仅覆盖显式指定的属性（未设置的属性沿用当前值）。
    /// </summary>
    /// <param name="customName">新的自定义名称。</param>
    /// <param name="characterSkinOverride">新的角色皮肤覆盖标识。</param>
    /// <param name="newLastChecked">新的最后检查时间。</param>
    /// <param name="mergedIniPath">新的合并 ini 路径。</param>
    /// <param name="ignoreMergedIni">是否忽略合并 ini。</param>
    /// <param name="author">新的作者。</param>
    /// <param name="modUrl">新的模组页面地址。</param>
    /// <param name="imagePath">新的预览图路径。</param>
    /// <param name="description">新的描述。</param>
    /// <returns>包含修改后的新设置实例。</returns>
    public ModSettings DeepCopyWithProperties(NewValue<string?>? customName = null,
        NewValue<string?>? characterSkinOverride = null,
        NewValue<DateTime?>? newLastChecked = null, NewValue<Uri?>? mergedIniPath = null,
        NewValue<bool>? ignoreMergedIni = null,
        NewValue<string?>? author = null, NewValue<Uri?>? modUrl = null, NewValue<Uri?>? imagePath = null,
        NewValue<string?>? description = null
    )
    {
        return new ModSettings(
            Id,
            customName ?? CustomName,
            author ?? Author,
            Version,
            modUrl ?? ModUrl,
            imagePath ?? ImagePath,
            characterSkinOverride ?? CharacterSkinOverride,
            description ?? Description,
            DateAdded,
            newLastChecked ?? LastChecked,
            mergedIniPath ?? MergedIniPath,
            ignoreMergedIni ?? IgnoreMergedIni,
            _preferences is null ? null : new Dictionary<string, string>(_preferences)
        );
    }

    // 供 JSON 反序列化使用的无参构造。
    internal ModSettings()
    {
    }

    /// <summary>
    /// 模组唯一标识。
    /// </summary>
    public Guid Id { get; internal set; }

    /// <summary>
    /// 用户自定义名称。
    /// </summary>
    public string? CustomName { get; internal set; }

    /// <summary>
    /// 模组作者。
    /// </summary>
    public string? Author { get; internal set; }

    /// <summary>
    /// 模组版本。
    /// </summary>
    public string? Version { get; internal set; }

    /// <summary>
    /// 模组来源页面地址。
    /// </summary>
    public Uri? ModUrl { get; internal set; }

    /// <summary>
    /// 预览图路径。
    /// </summary>
    public Uri? ImagePath { get; internal set; }

    /// <summary>
    /// 合并 ini 文件路径。
    /// </summary>
    public Uri? MergedIniPath { get; internal set; }

    /// <summary>
    /// 为 <c>true</c> 时忽略合并 ini（不进行按键切换）。
    /// </summary>
    public bool IgnoreMergedIni { get; internal set; }

    /// <summary>
    /// 角色皮肤覆盖标识。
    /// </summary>
    public string? CharacterSkinOverride { get; internal set; }

    /// <summary>
    /// 模组描述。
    /// </summary>
    public string? Description { get; internal set; }

    /// <summary>
    /// 添加到管理器的时间。
    /// </summary>
    public DateTime? DateAdded { get; internal set; }

    /// <summary>
    /// 最后一次检查更新的时间。
    /// </summary>
    public DateTime? LastChecked { get; internal set; }

    private Dictionary<string, string>? _preferences;

    /// <summary>
    /// 自定义键值偏好，只读视图；无数据时返回空字典。
    /// </summary>
    public IReadOnlyDictionary<string, string> Preferences => _preferences ??= new Dictionary<string, string>();


    // 将 JSON 持久化模型转换为领域模型，相对路径会基于模组目录解析为绝对路径。
    internal static ModSettings FromJsonSkinSettings(ISkinMod? skinMod, JsonModSettings settings)
    {
        return new ModSettings
        {
            Id = SkinModHelpers.StringToGuid(settings.Id),
            CustomName = settings.CustomName,
            Author = settings.Author,
            Version = settings.Version,
            ModUrl = SkinModHelpers.StringUrlToUri(settings.ModUrl),
            ImagePath = skinMod is not null
                ? SkinModHelpers.RelativeModPathToAbsPath(skinMod.FullPath, settings.ImagePath)
                : null,
            CharacterSkinOverride = settings.CharacterSkinOverride,
            Description = settings.Description,
            DateAdded = DateTime.TryParse(settings.DateAdded, out var dateAdded) ? dateAdded : null,
            LastChecked = DateTime.TryParse(settings.LastChecked, out var lastChecked) ? lastChecked : null,
            MergedIniPath = skinMod is not null
                ? SkinModHelpers.RelativeModPathToAbsPath(skinMod.FullPath, settings.MergedIniPath)
                : null,
            IgnoreMergedIni = settings.MergedIniPath == string.Empty,
            _preferences = settings.Preferences is null
                ? null
                : new Dictionary<string, string>(settings.Preferences)
        };
    }

    // 将领域模型转换为 JSON 持久化模型，模组内的绝对路径会被转为相对路径。
    internal JsonModSettings ToJsonSkinSettings(ISkinMod skinMod)
    {
        return new JsonModSettings
        {
            Id = Id.ToString(),
            CustomName = CustomName,
            Author = Author,
            Version = Version,
            ModUrl = ModUrl?.ToString(),
            ImagePath = SkinModHelpers.UriPathToModRelativePath(skinMod, ImagePath?.LocalPath),
            CharacterSkinOverride = CharacterSkinOverride,
            Description = Description,
            DateAdded = DateAdded?.ToString(),
            LastChecked = LastChecked?.ToString(),
            MergedIniPath = IgnoreMergedIni
                ? ""
                : SkinModHelpers.UriPathToModRelativePath(skinMod, MergedIniPath?.LocalPath),
            Preferences = Preferences.Count == 0 ? null : new Dictionary<string, string>(Preferences)
        };
    }


    /// <summary>
    /// 比较两个设置对象的持久化字段是否相同（不比较偏好字典）。
    /// </summary>
    public bool SettingsEquals(ModSettings? other)
    {
        if (ReferenceEquals(this, other))
            return true;
        if (ReferenceEquals(other, null))
            return false;

        if (Id != other.Id)
            return false;
        if (CustomName != other.CustomName)
            return false;
        if (Author != other.Author)
            return false;
        if (Version != other.Version)
            return false;
        if (ModUrl != other.ModUrl)
            return false;
        if (ImagePath != other.ImagePath)
            return false;
        if (CharacterSkinOverride != other.CharacterSkinOverride)
            return false;
        if (MergedIniPath != other.MergedIniPath)
            return false;
        if (IgnoreMergedIni != other.IgnoreMergedIni)
            return false;

        return true;
    }

    // 替换偏好字典（供内部读取流程使用）。
    internal void SetPreferences(Dictionary<string, string>? preferences)
    {
        _preferences = preferences;
    }
}