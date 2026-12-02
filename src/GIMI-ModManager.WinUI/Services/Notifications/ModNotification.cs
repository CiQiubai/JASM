using GIMI_ModManager.WinUI.Services.ModHandling;
using System.Text.Json.Serialization;

namespace GIMI_ModManager.WinUI.Services.Notifications;

/// <summary>表示一条模组通知，记录涉及的模组、关注类型与提示消息。</summary>
public sealed class ModNotification
{
    /// <summary>通知创建时间。</summary>
    public DateTime Time { get; init; } = DateTime.Now;
    /// <summary>通知的唯一标识。</summary>
    public Guid Id { get; init; } = Guid.NewGuid();
    /// <summary>相关模组的标识。</summary>
    public Guid ModId { get; init; }
    /// <summary>角色的内部名称（用于查找角色资源）。</summary>
    public string CharacterInternalName { get; init; } = string.Empty;
    /// <summary>用户为模组设置的自定义名称。</summary>
    public string ModCustomName { get; init; } = string.Empty;
    /// <summary>模组所在的文件夹名称。</summary>
    public string ModFolderName { get; init; } = string.Empty;
    /// <summary>是否在概览页面显示该通知。</summary>
    public bool ShowOnOverview { get; init; }
    /// <summary>该通知对应的关注类型。</summary>
    public AttentionType AttentionType { get; init; }
    /// <summary>通知的提示文本。</summary>
    public string Message { get; init; } = string.Empty;
    /// <summary>是否持久显示（不随自动清除消失）；不参与序列化。</summary>
    [JsonIgnore]
    public bool IsPersistent { get; set; }


    /// <summary>通知产生时检索到的模组结果，可为空。</summary>
    public ModsRetrievedResult? ModsRetrievedResult { get; init; }
}