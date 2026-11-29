using System.IO.Compression;
using Serilog;
using SharpCompress.Archives;
using SharpCompress.Common;

namespace GIMI_ModManager.Core.Helpers;

/// <summary>
/// Extracts archives without any native dependency.
/// Zip is handled by the in-box <see cref="ZipFile"/>, everything else (rar, 7z, ...) by SharpCompress.
/// </summary>
public static class ArchiveExtractor
{
    private static readonly HashSet<string> _archiveExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".zip", ".rar", ".7z" };

    public static bool IsArchive(string path) => _archiveExtensions.Contains(Path.GetExtension(path));

    public static void ExtractToDirectory(string archivePath, string destinationPath, ILogger? logger = null)
    {
        if (Path.GetExtension(archivePath).Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            logger?.Information("Extracting Zip archive with System.IO.Compression");
            ZipFile.ExtractToDirectory(archivePath, destinationPath, overwriteFiles: true);
            return;
        }

        using var archive = ArchiveFactory.OpenArchive(archivePath);
        logger?.Information("Extracting {ArchiveType} archive with SharpCompress", archive.Type);

        foreach (var entry in archive.Entries)
        {
            logger?.Debug("Extracting {EntryName}", entry.Key);
            entry.WriteToDirectory(destinationPath, new ExtractionOptions
            {
                ExtractFullPath = true,
                Overwrite = true,
                PreserveFileTime = false
            });
        }
    }
}
