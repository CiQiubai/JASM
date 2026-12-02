using GIMI_ModManager.Core.Contracts.Entities;
using GIMI_ModManager.Core.Helpers;

namespace GIMI_ModManager.Core.Entities.Mods.Helpers;

/// <summary>
/// 皮肤模组相关的路径、URI 与预览图辅助方法。
/// </summary>
public static class SkinModHelpers
{
    /// <summary>
    /// 将模组内的绝对文件路径/URI 转换为相对于模组根目录的路径。
    /// 无法解析为模组内路径时，退化为仅返回文件名。
    /// </summary>
    /// <param name="mod">所属模组。</param>
    /// <param name="uriPath">绝对路径或 file URI。</param>
    public static string? UriPathToModRelativePath(ISkinMod mod, string? uriPath)
    {
        if (string.IsNullOrWhiteSpace(uriPath))
            return null;

        var modPath = mod.FullPath;

        var modUri = Uri.TryCreate(modPath, UriKind.Absolute, out var result) &&
                     result.Scheme == Uri.UriSchemeFile
            ? result
            : null;

        var uri = Uri.TryCreate(uriPath, UriKind.Absolute, out var uriResult) &&
                  uriResult.Scheme == Uri.UriSchemeFile
            ? uriResult
            : null;

        // 正常情况下只会走这一分支：路径与模组目录都是合法的 file URI。
        if (modUri is not null && uri is not null)
        {
            var relativeUri = modUri.MakeRelativeUri(uri);

            var modName = modUri.Segments.LastOrDefault();
            if (string.IsNullOrWhiteSpace(modName))
                modName = mod.Name;

            // MakeRelativeUri 的结果会带上模组文件夹名，需要移除才能得到模组内相对路径。
            var relativePath = relativeUri.OriginalString.Replace($"{modName}/", "");

            return relativePath;
        }


        // 回退：无法与模组目录建立相对关系时，只保留文件名。
        if (Uri.IsWellFormedUriString(uriPath, UriKind.Absolute))
        {
            var filename = Path.GetFileName(uriPath);
            return string.IsNullOrWhiteSpace(filename) ? null : filename;
        }

        var absPath = Path.GetFileName(uriPath);

        var file = Path.GetFileName(absPath);
        return string.IsNullOrWhiteSpace(file) ? null : file;
    }

    /// <summary>
    /// 将模组内相对路径与模组目录拼接为绝对 file URI。
    /// 输入为空或结果不是合法 file URI 时返回 <c>null</c>。
    /// </summary>
    public static Uri? RelativeModPathToAbsPath(string modPath, string? relativeModPath)
    {
        if (string.IsNullOrWhiteSpace(relativeModPath))
            return null;

        var uri = Uri.TryCreate(Path.Combine(modPath, relativeModPath), UriKind.Absolute, out var result) &&
                  result.Scheme == Uri.UriSchemeFile
            ? result
            : null;

        return uri;
    }

    /// <summary>
    /// 判断给定 URI 指向的文件是否位于模组文件夹内。
    /// </summary>
    public static bool IsInModFolder(ISkinMod mod, Uri path)
    {
        if (path.Scheme != Uri.UriSchemeFile)
            return false;

        var fsPath = path.LocalPath;


        return fsPath.StartsWith(mod.FullPath, StringComparison.OrdinalIgnoreCase);
    }


    /// <summary>
    /// 将字符串转换为绝对 URI；为空或格式非法时返回 <c>null</c>。
    /// </summary>
    public static Uri? StringUrlToUri(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return null;

        return Uri.IsWellFormedUriString(url, UriKind.Absolute) ? new Uri(url) : null;
    }

    /// <summary>
    /// 解析 GUID；输入为空或解析失败时生成一个新的随机 GUID。
    /// </summary>
    public static Guid StringToGuid(string? guid)
    {
        if (string.IsNullOrWhiteSpace(guid))
            return Guid.NewGuid();

        return Guid.TryParse(guid, out var result) ? result : Guid.NewGuid();
    }

    /// <summary>
    /// 预览图文件名优先级（从高到低）。
    /// </summary>
    public static string[] ImageNamePriority { get; } = new[] { ".jasm_cover", "preview", "cover" };

    /// <summary>
    /// 检测模组文件夹中可用作预览图的图片，并按文件名优先级排序。
    /// </summary>
    /// <param name="modDirPath">模组文件夹路径。</param>
    public static Uri[] DetectModPreviewImages(string modDirPath)
    {
        var modDir = new DirectoryInfo(modDirPath);
        if (!modDir.Exists)
            return Array.Empty<Uri>();

        var images = new List<FileInfo>();
        foreach (var file in modDir.EnumerateFiles())
        {
            if (!ImageNamePriority.Any(i => file.Name.ToLower().StartsWith(i)))
                continue;


            var extension = file.Extension.ToLower();
            if (!Constants.SupportedImageExtensions.Contains(extension))
                continue;

            images.Add(file);
        }

        // 从最低优先级开始向前插入，使高优先级图片最终排在最前。
        foreach (var imageName in ImageNamePriority.Reverse())
        {
            var image = images.FirstOrDefault(x => x.Name.ToLower().StartsWith(imageName));
            if (image is null)
                continue;

            images.Remove(image);
            images.Insert(0, image);
        }

        return images.Select(x => new Uri(x.FullName)).ToArray();
    }
}