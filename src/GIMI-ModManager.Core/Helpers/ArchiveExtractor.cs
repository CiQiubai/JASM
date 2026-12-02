using Microsoft.Extensions.Logging;
using SharpCompress.Archives;
using SharpCompress.Common;
using System.IO.Compression;

namespace GIMI_ModManager.Core.Helpers;

/// <summary>
/// 不依赖原生组件的压缩包解压器。
/// Zip 由内置的 <see cref="ZipFile"/> 处理，其余格式（rar、7z 等）由 SharpCompress 处理。
/// </summary>
public static class ArchiveExtractor
{
    private static readonly HashSet<string> _archiveExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".zip", ".rar", ".7z" };

    /// <summary>
    /// 判断路径是否为支持的压缩包类型。
    /// </summary>
    public static bool IsArchive(string path) => _archiveExtensions.Contains(Path.GetExtension(path));

    /// <summary>
    /// 将压缩包解压到目标目录，已存在的文件会被覆盖。
    /// </summary>
    /// <param name="archivePath">压缩包路径。</param>
    /// <param name="destinationPath">解压目标目录。</param>
    /// <param name="logger">日志记录器，可选。</param>
    public static void ExtractToDirectory(string archivePath, string destinationPath, ILogger? logger = null)
    {
        if (Path.GetExtension(archivePath).Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            logger?.LogInformation("Extracting Zip archive with System.IO.Compression");
            ZipFile.ExtractToDirectory(archivePath, destinationPath, overwriteFiles: true);
            return;
        }

        using var archive = ArchiveFactory.OpenArchive(archivePath);
        logger?.LogInformation("Extracting {ArchiveType} archive with SharpCompress", archive.Type);

        foreach (var entry in archive.Entries)
        {
            logger?.LogDebug("Extracting {EntryName}", entry.Key);
            entry.WriteToDirectory(destinationPath, new ExtractionOptions
            {
                ExtractFullPath = true,
                Overwrite = true,
                PreserveFileTime = false
            });
        }
    }
}
