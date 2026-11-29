using System.Security.Cryptography;
using GIMI_ModManager.Core.Helpers;
using Serilog;

namespace GIMI_ModManager.Core.Services;

public class ArchiveService
{
    private readonly ILogger _logger;

    public ArchiveService(ILogger logger)
    {
        _logger = logger.ForContext<ArchiveService>();
    }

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

        ArchiveExtractor.ExtractToDirectory(archive.FullName, extractedFolder, _logger);

        return new DirectoryInfo(extractedFolder);
    }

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

    public bool IsHashEqual(byte[] hash1, byte[] hash2)
    {
        return hash1.SequenceEqual(hash2);
    }
    }