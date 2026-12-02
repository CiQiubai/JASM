using GIMI_ModManager.WinUI.Services.Notifications;
using System.Text.Json.Serialization;

namespace GIMI_ModManager.WinUI.Models.Settings;

/// <summary>
/// 模组关注（通知）状态的持久化设置。
/// </summary>
public class ModAttentionSettings
{
    /// <summary>
    /// 该设置在设置存储中使用的键。
    /// </summary>
    [JsonIgnore]
    public const string Key = "ModAttentionSettings";

    /// <summary>
    /// 按模组标识保存的通知列表。
    /// </summary>
    public Dictionary<string, ModNotification[]> ModNotifications { get; set; } = new();
}