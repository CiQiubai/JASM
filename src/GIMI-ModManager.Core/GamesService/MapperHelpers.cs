using GIMI_ModManager.Core.GamesService.Models;
using GIMI_ModManager.Core.Helpers;
using Microsoft.Extensions.Logging;

namespace GIMI_ModManager.Core.GamesService;

/// <summary>
/// 模型映射辅助方法，用于根据约定规则解析图片文件路径。
/// </summary>
internal static class MapperHelpers
{
    /// <summary>
    /// 将两个路径片段组合为绝对 <see cref="Uri"/>，组合结果不是绝对路径时返回 <c>null</c>。
    /// </summary>
    private static Uri? CombinePaths(string path1, string path2)
    {
        var imagePath = Path.Combine(path1, path2);

        var uri = Uri.TryCreate(imagePath, UriKind.Absolute, out var uriResult)
            ? uriResult
            : null;
        return uri;
    }

    /// <summary>
    /// 获取可修改对象的图片路径。未在 JSON 中指定图片名时，会按
    /// <c>{分类内部名}_{对象内部名}{扩展名}</c> 的约定在目录中查找受支持的图片文件。
    /// </summary>
    /// <param name="internalName">对象内部名，用于拼装约定的图片文件名。</param>
    /// <param name="imageFolderPath">图片所在目录；为空时直接返回 <c>null</c>。</param>
    /// <param name="category">对象所属分类，用于拼装约定的图片文件名。</param>
    /// <param name="jsonImageFileName">JSON 配置中显式指定的图片文件名。</param>
    /// <param name="logger">可选的日志记录器，图片缺失时输出警告。</param>
    /// <returns>存在的图片文件 URI；未找到时返回 <c>null</c>。</returns>
    internal static Uri? GetImageUri(InternalName internalName, string? imageFolderPath,
        ICategory? category = null, string? jsonImageFileName = null, ILogger? logger = null)
    {
        if (string.IsNullOrWhiteSpace(imageFolderPath))
            return null;


        // 未显式指定图片时，按分类与内部名约定依次尝试各受支持的扩展名
        if (string.IsNullOrWhiteSpace(jsonImageFileName) && category is not null)
        {
            var acceptedExtensions = Constants.SupportedImageExtensions;

            foreach (var acceptedExtension in acceptedExtensions)
            {
                var imageName = $"{category.InternalName}_{internalName.Id}{acceptedExtension}";

                if (!File.Exists(CombinePaths(imageFolderPath, imageName)?.LocalPath))
                    continue;

                jsonImageFileName = imageName;
                break;
            }
        }

        if (string.IsNullOrWhiteSpace(jsonImageFileName))
            return null;


        var imageUri = CombinePaths(imageFolderPath, jsonImageFileName);

        // 仅返回磁盘上真实存在的图片
        if (imageUri is not null && File.Exists(imageUri.LocalPath))
        {
            return imageUri;
        }

        logger?.LogWarning("Image for {InternalName} not found at {ImageUri}", internalName, imageUri);

        return null;
    }
}