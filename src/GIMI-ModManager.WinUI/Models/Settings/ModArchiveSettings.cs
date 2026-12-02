using System.Text.Json.Serialization;

namespace GIMI_ModManager.WinUI.Models.Settings;

/// <summary>
/// 模组压缩包缓存相关的设置。
/// </summary>
internal class ModArchiveSettings
{
    /// <summary>
    /// 该设置在设置存储中使用的键。
    /// </summary>
    [JsonIgnore]
    public const string Key = "ModArchiveSettings";

    /// <summary>
    /// 本地压缩包缓存的最大容量（GB），超出后需要清理。
    /// </summary>
    public int MaxLocalArchiveCacheSizeGb { get; set; } = 10;
}