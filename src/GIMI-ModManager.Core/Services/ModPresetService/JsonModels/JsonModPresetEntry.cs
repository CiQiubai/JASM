using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;

namespace GIMI_ModManager.Core.Services.ModPresetService.JsonModels;

/// <summary>
/// 预设中单个模组条目的 JSON 持久化模型。
/// </summary>
[SuppressMessage("ReSharper", "PropertyCanBeMadeInitOnly.Global", Justification = "This is a json model")]
internal class JsonModPresetEntry
{
    /// <summary>模组 ID。</summary>
    public required Guid ModId { get; set; }

    /// <summary>模组目录的完整路径。</summary>
    public required string FullPath { get; set; }

    /// <summary>模组是否已从磁盘缺失或无法解析。</summary>
    public bool IsMissing { get; set; }

    /// <summary>用户自定义显示名；为 <c>null</c> 时不写入 JSON。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CustomName { get; set; }

    /// <summary>模组来源链接；为 <c>null</c> 时不写入 JSON。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SourceUrl { get; set; }

    /// <summary>模组偏好设置键值对；为 <c>null</c> 时不写入 JSON。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, string>? Preferences { get; set; }

    /// <summary>条目加入时间（字符串形式，便于兼容历史数据）；为 <c>null</c> 时不写入 JSON。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AddedAt { get; set; }
}