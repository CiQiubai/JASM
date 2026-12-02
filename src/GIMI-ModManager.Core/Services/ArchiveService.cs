using GIMI_ModManager.Core.Helpers;
using System.Security.Cryptography;

namespace GIMI_ModManager.Core.Services;

/// <summary>
/// 归档文件处理服务：负责解压压缩包以及计算文件 MD5 哈希。
/// </summary>
public class ArchiveService
{
    /// <summary>
    /// 将归档文件解压到目标目录下以归档文件名命名的子目录中。
    /// </summary>
    /// <param name="archivePath">归档文件的路径。</param>
    /// <param name="destinationPath">解压的目标父目录。</param>
    /// <param name="overwritePath">保留参数，当前实现未使用。</param>
    /// <returns>解压后生成的子目录信息。</returns>
    /// <exception cref="FileNotFoundException">归档文件不存在。</exception>
    /// <exception cref="InvalidOperationException">文件不是归档格式，或目标子目录已存在。</exception>
    public DirectoryInfo ExtractArchive(string archivePath, string destinationPath, bool overwritePath = false)
    {
        var archive = new FileInfo(archivePath);
        if (!archive.Exists)
            throw new FileNotFoundException("Archive not found", archivePath);

        if (!ArchiveExtractor.IsArchive(archivePath))
            throw new InvalidOperationException("File is not an archive");

        var destinationDirectory = Directory.CreateDirectory(destinationPath);

        var extractedFolder = Path.Combine(destinationDirectory.FullName, archive.Name);

        if (Directory.Exists(extractedFolder))
            throw new InvalidOperationException("Destination folder already exists, could not extract folder");

        Directory.CreateDirectory(extractedFolder);

        ArchiveExtractor.ExtractToDirectory(archive.FullName, extractedFolder);

        return new DirectoryInfo(extractedFolder);
    }

    /// <summary>
    /// 异步计算指定文件的 MD5 哈希，并以小写十六进制字符串返回。
    /// </summary>
    /// <param name="filePath">待计算的文件路径。</param>
    /// <param name="cancellationToken">用于取消计算的令牌。</param>
    /// <returns>小写、无分隔符的 MD5 十六进制字符串。</returns>
    /// <exception cref="FileNotFoundException">文件不存在。</exception>
    // https://stackoverflow.com/a/31349703
    public async Task<string> CalculateFileMd5HashAsync(string filePath, CancellationToken cancellationToken = default)
    {
        var file = new FileInfo(filePath);
        if (!file.Exists)
            throw new FileNotFoundException("File not found", filePath);


        using var md5 = MD5.Create();
        await using var stream = file.OpenRead();
        var hash = await md5.ComputeHashAsync(stream, cancellationToken).ConfigureAwait(false);
        var convertedHash = BitConverter.ToString(hash).Replace("-", string.Empty).ToLowerInvariant();
        return convertedHash;
    }

    /// <summary>
    /// 按字节比较两个哈希值是否完全一致。
    /// </summary>
    /// <param name="hash1">第一个哈希。</param>
    /// <param name="hash2">第二个哈希。</param>
    /// <returns>两个哈希字节序列相同时返回 <c>true</c>。</returns>
    public bool IsHashEqual(byte[] hash1, byte[] hash2)
    {
        return hash1.SequenceEqual(hash2);
    }
}