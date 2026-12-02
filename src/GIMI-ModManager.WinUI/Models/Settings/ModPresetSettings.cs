using System.Text.Json.Serialization;

namespace GIMI_ModManager.WinUI.Models.Settings;

/// <summary>
/// 模组预设相关的持久化设置。
/// </summary>
public class ModPresetSettings
{
    /// <summary>
    /// 该设置在设置存储中使用的键。
    /// </summary>
    [JsonIgnore]
    public const string Key = "ModPresetSettings";

    /// <summary>
    /// 是否在应用预设时自动同步模组。
    /// </summary>
    public bool AutoSyncMods { get; set; } = false;
}