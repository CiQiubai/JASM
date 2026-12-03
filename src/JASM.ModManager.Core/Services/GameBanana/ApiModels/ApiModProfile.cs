using System.Text.Json.Serialization;

namespace JASM.ModManager.Core.Services.GameBanana.ApiModels;

/// <summary>
/// GameBanana API 返回的模组资料。
/// </summary>
public class ApiModProfile
{
    /// <summary>模组 Id。</summary>
    [JsonPropertyName("_idRow")]
    public int ModId { get; init; } = -1;

    /// <summary>模组名称。</summary>
    [JsonPropertyName("_sName")]
    public string? ModName { get; init; }

    /// <summary>提交者信息。</summary>
    [JsonPropertyName("_aSubmitter")]
    public ApiAuthor? Author { get; init; }

    /// <summary>预览媒体。</summary>
    [JsonPropertyName("_aPreviewMedia")]
    public ApiImagesRoot? PreviewMedia { get; init; }

    /// <summary>模组页面地址。</summary>
    [JsonPropertyName("_sProfileUrl")]
    public string? ModPageUrl { get; init; }

    /// <summary>模组文件列表。</summary>
    [JsonPropertyName("_aFiles")]
    public ICollection<ApiModFileInfo>? Files { get; init; }
}

/// <summary>
/// GameBanana 模组作者信息。
/// </summary>
public sealed class ApiAuthor
{
    /// <summary>作者名称。</summary>
    [JsonPropertyName("_sName")]
    public string? AuthorName { get; init; }

    /// <summary>作者头像地址。</summary>
    [JsonPropertyName("_sAvatarUrl")]
    public string? AvatarImageUrl { get; init; }

    /// <summary>作者主页地址。</summary>
    [JsonPropertyName("_sProfileUrl")]
    public string? ProfileUrl { get; init; }
}

/// <summary>
/// 预览媒体图片集合的根节点。
/// </summary>
public sealed class ApiImagesRoot
{
    /// <summary>图片列表。</summary>
    [JsonPropertyName("_aImages")]
    public ApiImageUrl[] Images { get; init; } = [];
}

/// <summary>
/// 单张预览图片的地址信息。
/// </summary>
public sealed class ApiImageUrl
{
    /// <summary>图片文件名/Id。</summary>
    [JsonPropertyName("_sFile")]
    public string? ImageId { get; init; }

    /// <summary>图片基础地址。</summary>
    [JsonPropertyName("_sBaseUrl")]
    public string? BaseUrl { get; init; }
}