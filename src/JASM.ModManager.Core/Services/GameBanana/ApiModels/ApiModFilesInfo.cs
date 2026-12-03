using System.Text.Json.Serialization;

namespace JASM.ModManager.Core.Services.GameBanana.ApiModels;

/// <summary>
/// GameBanana API 返回的模组文件集合信息。
/// </summary>
public class ApiModFilesInfo
{
    /// <summary>是否已移入回收站。</summary>
    [JsonPropertyName("_bIsTrashed")]
    public bool IsTrashed { get; init; }

    /// <summary>是否被暂扣/隐藏。</summary>
    [JsonPropertyName("_bIsWithheld")]
    public bool IsWithheld { get; init; }

    /// <summary>文件列表。</summary>
    [JsonPropertyName("_aFiles")]
    public ICollection<ApiModFileInfo> Files { get; init; } = [];
}