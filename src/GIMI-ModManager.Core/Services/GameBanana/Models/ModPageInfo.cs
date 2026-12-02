using GIMI_ModManager.Core.Services.GameBanana.ApiModels;

namespace GIMI_ModManager.Core.Services.GameBanana.Models;

/// <summary>
/// 模组页面信息的领域模型，由 GameBanana API 资料转换而来。
/// </summary>
public class ModPageInfo
{
    /// <summary>
    /// 从 API 资料创建页面信息，并过滤掉非 https 或非 images.gamebanana.com 的预览图。
    /// </summary>
    /// <param name="apiModProfile">GameBanana API 返回的模组资料。</param>
    public ModPageInfo(ApiModProfile apiModProfile)
    {
        ModId = apiModProfile.ModId.ToString();
        ModPageUrl = Uri.TryCreate(apiModProfile.ModPageUrl, UriKind.Absolute, out var modPageUrl) ? modPageUrl : null;
        ModName = apiModProfile.ModName;
        AuthorName = apiModProfile.Author?.AuthorName;
        List<Uri> previewImageUrls = [];
        if (apiModProfile.PreviewMedia is not null)
        {
            foreach (var previewMediaImage in apiModProfile.PreviewMedia.Images)
            {
                var imageUrl = Uri.TryCreate(previewMediaImage.BaseUrl + "/" + previewMediaImage.ImageId,
                    UriKind.Absolute, out var uri)
                    ? uri
                    : null;


                // 只接受来自 GameBanana 图床的 https 图片，其余忽略。
                if (imageUrl is null ||
                    imageUrl.Scheme != Uri.UriSchemeHttps ||
                    !imageUrl.Host.Equals("images.gamebanana.com", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                previewImageUrls.Add(imageUrl);
            }
        }

        PreviewImages = previewImageUrls.AsReadOnly();

        Files = apiModProfile.Files?.Select(apiModFileInfo => new ModFileInfo(apiModFileInfo, ModId)).ToList() ??
                [];
    }

    /// <summary>模组 Id。</summary>
    public string ModId { get; init; }

    /// <summary>模组页面地址。</summary>
    public Uri? ModPageUrl { get; init; }

    /// <summary>模组名称。</summary>
    public string? ModName { get; init; }

    /// <summary>作者名称。</summary>
    public string? AuthorName { get; init; }

    /// <summary>已过滤的预览图地址列表。</summary>
    public IReadOnlyList<Uri> PreviewImages { get; init; }

    /// <summary>模组文件列表。</summary>
    public IReadOnlyList<ModFileInfo> Files { get; init; }
}