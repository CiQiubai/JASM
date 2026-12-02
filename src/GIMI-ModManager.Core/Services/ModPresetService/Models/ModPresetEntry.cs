using GIMI_ModManager.Core.Contracts.Entities;
using GIMI_ModManager.Core.Entities.Mods.Contract;
using GIMI_ModManager.Core.Helpers;
using GIMI_ModManager.Core.Services.ModPresetService.JsonModels;
using System.Globalization;

namespace GIMI_ModManager.Core.Services.ModPresetService.Models;

/// <summary>
/// 预设中的单个模组条目，记录模组标识、路径及附加偏好设置。
/// </summary>
public class ModPresetEntry
{
    /// <summary>模组 ID。</summary>
    public Guid ModId { get; internal set; }

    /// <summary>模组目录的完整路径。</summary>
    public required string FullPath { get; init; }

    /// <summary>
    /// 模组是否已从磁盘缺失，和/或无法通过 ModId 或 FullPath 解析到实际模组。
    /// </summary>
    public bool IsMissing { get; set; }

    /// <summary>用户自定义显示名，为 <c>null</c> 时使用目录名。</summary>
    public string? CustomName { get; init; }

    /// <summary>模组来源链接。</summary>
    public Uri? SourceUrl { get; init; }

    /// <summary>显示名称：取目录名并去掉禁用前缀。</summary>
    public string Name => ModFolderHelpers.GetFolderNameWithoutDisabledPrefix(new DirectoryInfo(FullPath).Name);


    /// <summary>模组偏好设置键值对，未设置时为 <c>null</c>。</summary>
    public IReadOnlyDictionary<string, string>? Preferences { get; private set; }

    /// <summary>条目加入预设的时间。</summary>
    public DateTime? AddedAt { get; internal set; }


    private ModPresetEntry()
    {
    }


    // 复制一份条目，用于在修改预设前保留原始数据。
    internal ModPresetEntry Duplicate()
    {
        return new ModPresetEntry
        {
            ModId = ModId,
            FullPath = FullPath,
            CustomName = CustomName,
            SourceUrl = SourceUrl,
            Preferences = Preferences,
            AddedAt = AddedAt
        };
    }

    // 由实际模组及其设置创建条目；无偏好设置时存 null 以免写入空对象。
    internal static ModPresetEntry FromSkinMod(ISkinMod skinMod, ModSettings settings)
    {
        return new ModPresetEntry
        {
            ModId = skinMod.Id,
            CustomName = settings.CustomName,
            FullPath = skinMod.FullPath,
            Preferences = settings.Preferences.Count == 0 ? null : settings.Preferences,
            SourceUrl = settings.ModUrl,
            AddedAt = DateTime.Now
        };
    }

    internal void UpdatePreferences(IEnumerable<KeyValuePair<string, string>>? preferences)
    {
        Preferences = preferences?.ToDictionary();
    }

    // 从 JSON 模型还原条目；无法解析的链接或时间会退化为 null / 当前时间。
    internal static ModPresetEntry FromJson(JsonModPresetEntry json)
    {
        return new ModPresetEntry
        {
            ModId = json.ModId,
            CustomName = json.CustomName,
            FullPath = json.FullPath,
            Preferences = json.Preferences,
            SourceUrl = Uri.TryCreate(json.SourceUrl, UriKind.Absolute, out var uri) ? uri : null,
            AddedAt = DateTime.TryParse(json.AddedAt, out var date) ? date : DateTime.Now,
            IsMissing = json.IsMissing
        };
    }

    // 序列化为 JSON 模型；时间以当前区域性格式写入，缺失时使用当前时间。
    internal JsonModPresetEntry ToJson()
    {
        return new JsonModPresetEntry
        {
            ModId = ModId,
            CustomName = CustomName,
            FullPath = FullPath,
            Preferences = Preferences?.ToDictionary() ?? new Dictionary<string, string>(),
            SourceUrl = SourceUrl?.ToString(),
            AddedAt =
                AddedAt?.ToString(CultureInfo.CurrentCulture) ?? DateTime.Now.ToString(CultureInfo.CurrentCulture),
            IsMissing = IsMissing
        };
    }
}