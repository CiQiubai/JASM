using JASM.ModManager.Core.Services.GameBanana.Models;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

namespace JASM.ModManager.Core.Services.GameBanana;

/// <summary>
/// 模组归档仓库：管理下载归档的本地存储，包括初始化扫描、去重、命名、缓存与容量控制。
/// </summary>
public sealed class ModArchiveRepository
{
    private readonly ILogger<ModArchiveRepository> _logger;

    private readonly ArchiveService _archiveService;


    private readonly ConcurrentDictionary<string, ModArchiveHandle> _modArchives = new();

    private DirectoryInfo _settingsDirectory = null!;
    private DirectoryInfo _modArchiveDirectory = null!;
    private const string ModArchiveDirectoryName = "ModDownloads";

    private const string DownloadTempPrefix = ".TMP_DOWNLOAD";
    public const string Separator = "_!!_";

    private int _maxDirectorySizeGb;

    /// <summary>
    /// 创建归档仓库实例。
    /// </summary>
    /// <param name="archiveService">用于计算哈希的归档服务。</param>
    /// <param name="logger">日志记录器。</param>
    public ModArchiveRepository(ArchiveService archiveService, ILogger<ModArchiveRepository> logger)
    {
        _archiveService = archiveService;
        _logger = logger;
    }

    /// <summary>模组归档目录的 URI。</summary>
    public Uri ArchiveDirectory => new(_modArchiveDirectory.FullName);

    /// <summary>
    /// 初始化仓库：创建目录、扫描并登记已有归档（删除重复与损坏的文件），随后后台按容量上限清理。
    /// </summary>
    /// <param name="appDataFolder">应用数据目录。</param>
    /// <param name="setup">可选的配置回调（如最大缓存容量）。</param>
    public async Task InitializeAsync(string appDataFolder, Action<SetupOptions>? setup = null)
    {
        ReadOptions(setup);

        _settingsDirectory = new DirectoryInfo(appDataFolder);
        _settingsDirectory.Create();

        _modArchiveDirectory = new DirectoryInfo(Path.Combine(appDataFolder, ModArchiveDirectoryName));
        _modArchiveDirectory.Create();

        var archivesToDelete = new List<FileInfo>();

        foreach (var archive in _modArchiveDirectory.EnumerateFiles().ToArray())
        {
            try
            {
                var archiveHandle = ModArchiveHandle.FromManagedFile(EnsureValidArchive(archive.FullName));

                if (_modArchives.ContainsKey(archiveHandle.FullName))
                {
                    _logger.LogDebug("Duplicate archive found, deleting: {ArchiveName}", archiveHandle.FullName);
                    archivesToDelete.Add(archive);
                    continue;
                }

                TrackArchive(archiveHandle);
            }
            catch (Exception)
            {
                // 无法解析为受管归档（命名非法或文件损坏），直接删除。
                _logger.LogInformation("Invalid archive, deleting: {ArchiveName}", archive.FullName);
                archivesToDelete.Add(archive);
            }
        }

        // 删除是同步 IO，且待删文件通常极少：交给线程池一次即可，
        // 不必为每个文件单独 Task.Run 排队（原实现为每个文件创建一个任务）。
        if (archivesToDelete.Count != 0)
        {
            await Task.Run(() =>
            {
                foreach (var archive in archivesToDelete)
                {
                    try
                    {
                        archive.Delete();
                    }
                    catch (Exception e)
                    {
                        _logger.LogWarning(e, "Failed to delete archive: {ArchiveName}", archive.FullName);
                    }
                }
            }).ConfigureAwait(false);
        }

        // 启动后后台按容量上限清理，避免阻塞初始化；异常必须在此捕获，
        // 否则火忘任务中的异常会被静默丢弃。
        _ = Task.Run(() =>
        {
            try
            {
                RemoveUntilUnderMaxSize();
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Failed to trim the mod archive directory");
            }
        });
    }

    // 读取初始化选项，目前仅支持最大目录容量。
    private void ReadOptions(Action<SetupOptions>? setup = null)
    {
        var options = new SetupOptions();
        setup?.Invoke(options);
        _maxDirectorySizeGb = options.MaxDirectorySizeGb;
    }

    /// <summary>
    /// 将外部归档复制到受管目录，计算哈希后按规范命名并登记；若已登记则直接返回现有句柄。
    /// </summary>
    /// <param name="archivePath">源归档路径。</param>
    /// <param name="modFileIdentifier">归档对应的模组文件标识。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task<ModArchiveHandle> CopyAndTrackModArchiveAsync(string archivePath,
        GbModFileIdentifier modFileIdentifier,
        CancellationToken cancellationToken = default)
    {
        var archiveFile = EnsureValidArchive(archivePath);

        await foreach (var modArchiveHandle in GetModArchivesAsync(cancellationToken).ConfigureAwait(false))
        {
            if (modArchiveHandle.FullName.Equals(archiveFile.FullName, StringComparison.OrdinalIgnoreCase))
                return modArchiveHandle;
        }

        var archiveHash = await _archiveService.CalculateFileMd5HashAsync(archiveFile.FullName, cancellationToken)
            .ConfigureAwait(false);
        var newName = await GetManagedArchiveNameAsync(archiveFile.Name, modFileIdentifier, archiveHash)
            .ConfigureAwait(false);

        archiveFile = archiveFile.CopyTo(Path.Combine(_modArchiveDirectory.FullName, newName), true);

        var archiveHandle = ModArchiveHandle.FromManagedFile(archiveFile);
        TrackArchive(archiveHandle);
        return archiveHandle;
    }


    /// <summary>
    /// 通过回调向临时文件写入内容来创建归档，完成后计算哈希、重命名并登记。
    /// 失败时删除临时文件并重新抛出异常。
    /// </summary>
    /// <param name="streamToWrite">写入归档内容的回调，返回归档文件名。</param>
    /// <param name="modIdentifier">归档对应的模组文件标识。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task<ModArchiveHandle> CreateAndTrackModArchiveAsync(
        Func<FileStream, Task<string>> streamToWrite, GbModFileIdentifier modIdentifier,
        CancellationToken cancellationToken = default)
    {
        var newFile =
            new FileInfo(Path.Combine(_modArchiveDirectory.FullName, $"{DownloadTempPrefix}_{Guid.NewGuid()}"));

        if (newFile.Exists)
            newFile.Delete();


        try
        {
            var fileStream = newFile.Create();

            var archiveName = "";
            await using (fileStream.ConfigureAwait(false))
            {
                archiveName = await streamToWrite(fileStream).ConfigureAwait(false);
            }

            var archiveHash = await _archiveService.CalculateFileMd5HashAsync(newFile.FullName, cancellationToken)
                .ConfigureAwait(false);

            var newName = await GetManagedArchiveNameAsync(archiveName, modIdentifier, archiveHash)
                .ConfigureAwait(false);

            newFile.MoveTo(Path.Combine(_modArchiveDirectory.FullName, newName), true);
        }
        catch (Exception e)
        {
            newFile.Delete();

            _logger.LogError(e, "Failed to download mod archive");
            throw;
        }


        var archiveHandle = ModArchiveHandle.FromManagedFile(newFile);
        TrackArchive(archiveHandle);
        return archiveHandle;
    }

    /// <summary>
    /// 返回第一个满足条件的归档；没有匹配项时返回 <c>null</c>。
    /// </summary>
    /// <param name="predicate">匹配条件。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task<ModArchiveHandle?> FirstOrDefaultAsync(Predicate<ModArchiveHandle> predicate,
        CancellationToken cancellationToken = default)
    {
        await foreach (var archiveHandle in GetModArchivesAsync(cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (predicate(archiveHandle))
            {
                return archiveHandle;
            }
        }

        return null;
    }

    /// <summary>
    /// 异步枚举当前登记的归档；枚举时会刷新状态并自动剔除已不存在的文件。
    /// </summary>
    public async IAsyncEnumerable<ModArchiveHandle> GetModArchivesAsync(
        [EnumeratorCancellation]
        CancellationToken cancellationToken = default)
    {
        // 先快照，避免枚举过程中字典被并发修改。
        var archives = _modArchives.ToArray();

        foreach (var archiveHandle in archives)
        {
            cancellationToken.ThrowIfCancellationRequested();
            archiveHandle.Value.Refresh();

            if (!archiveHandle.Value.Exists)
            {
                // 文件已被外部删除，从登记表中移除。
                _modArchives.TryRemove(archiveHandle.Key, out _);
                continue;
            }

            yield return archiveHandle.Value;
        }
    }


    // 将归档句柄登记到字典，重复键时覆盖为新值。
    private void TrackArchive(ModArchiveHandle archiveHandle)
    {
        ArgumentNullException.ThrowIfNull(archiveHandle);
        _modArchives.AddOrUpdate(archiveHandle.FullName, (_) => archiveHandle, (_, _) => archiveHandle);
    }

    // 按 名称_!!_模组Id_!!_文件Id_!!_哈希.扩展名 的规范拼接受管文件名。
    private Task<string> GetManagedArchiveNameAsync(string archiveFileName, GbModFileIdentifier modFileIdentifier,
        string? archiveHash)
    {
        ArgumentNullException.ThrowIfNull(modFileIdentifier);
        var archiveName = Path.GetFileNameWithoutExtension(archiveFileName);
        var archiveExtension = Path.GetExtension(archiveFileName);

        // 哈希未知时使用占位符，保证分段数量固定。
        var hash = archiveHash ?? "|REPLACE|";

        return Task.FromResult(
            $"{archiveName}{Separator}{modFileIdentifier.ModId}{Separator}{modFileIdentifier.ModFileId}{Separator}{hash}{archiveExtension}");
    }

    // 使用已有句柄的字段重新生成受管文件名。
    private Task<string> GetManagedArchiveNameAsync(ModArchiveHandle archiveHandle)
    {
        var modId = new GbModId(archiveHandle.ModId);
        var modFileId = new GbModFileId(archiveHandle.ModFileId);

        var archiveHash = archiveHandle.MD5Hash;

        return GetManagedArchiveNameAsync(archiveHandle.Name, new GbModFileIdentifier(modId, modFileId), archiveHash);
    }

    // 校验归档路径有效（含文件名与扩展名且文件存在），返回对应的 FileInfo。
    private static FileInfo EnsureValidArchive(string archivePath)
    {
        var archiveFileName = Path.GetFileNameWithoutExtension(archivePath);
        var archiveExtension = Path.GetExtension(archivePath);

        if (string.IsNullOrEmpty(archiveFileName) || string.IsNullOrEmpty(archiveExtension))
            throw new ArgumentException($"Invalid archive file path: {archivePath}", nameof(archivePath));

        if (!File.Exists(archivePath))
            throw new FileNotFoundException("Archive not found", archivePath);

        var archiveFile = new FileInfo(archivePath);

        return archiveFile;
    }

    /// <summary>
    /// 计算当前缓存归档的总大小（GB）。
    /// </summary>
    public double GetTotalCacheSizeInGB() => _modArchives.Sum(x => x.Value.SizeInGb);

    // 按最后写入时间从旧到新删除归档，直到总容量低于上限。
    private void RemoveUntilUnderMaxSize()
    {
        var currentSize = GetTotalCacheSizeInGB();

        if (currentSize <= _maxDirectorySizeGb)
            return;

        _logger.LogInformation(
            "Mod archive directory is over the size limit, removing archives. Limit {MaxLimit} | CurrentSize: {CurrentSize}",
            _maxDirectorySizeGb, currentSize);

        // 一次排序后顺序删除，避免原实现每轮都用 MinBy + Sum 重新扫描字典（O(n²)）；
        // 同时字典为空时 MinBy 返回 default(KeyValuePair)，原实现会抛 NullReferenceException。
        foreach (var archive in _modArchives.OrderBy(x => x.Value.LastWriteTime))
        {
            if (currentSize <= _maxDirectorySizeGb)
                break;

            if (_modArchives.TryRemove(archive.Key, out _))
                currentSize -= archive.Value.SizeInGb;

            try
            {
                if (archive.Value.Exists)
                    File.Delete(archive.Value.FullName);
            }
            catch (Exception e)
            {
                _logger.LogWarning(e, "Failed to delete archive: {ArchiveName}", archive.Value.FullName);
            }
        }
    }
}

/// <summary>
/// 受管模组归档的句柄，封装文件信息并提供模组 Id、文件 Id 与哈希等元数据。
/// </summary>
public class ModArchiveHandle
{
    private readonly FileInfo _archiveFile;

    /// <summary>所属模组 Id。</summary>
    public string ModId { get; private set; }

    /// <summary>模组文件 Id。</summary>
    public string ModFileId { get; private set; }

    /// <summary>原始模组文件名。</summary>
    public string ModFileName { get; private set; }

    /// <summary>归档的 MD5 哈希。</summary>
    public string MD5Hash { get; private set; }

    /// <summary>归档完整路径（小写）。</summary>
    public string FullName => _archiveFile.FullName.ToLowerInvariant();

    /// <summary>归档文件名（小写）。</summary>
    public string Name => _archiveFile.Name.ToLowerInvariant();

    /// <summary>归档文件是否存在。</summary>
    public bool Exists => _archiveFile.Exists;

    /// <summary>归档大小（GB）。</summary>
    public double SizeInGb => _archiveFile.Length / 1024D / 1024D / 1024D;

    /// <summary>归档最后写入时间。</summary>
    public DateTime LastWriteTime => _archiveFile.LastWriteTime;

    /// <summary>刷新文件缓存信息。</summary>
    public void Refresh() => _archiveFile.Refresh();

    private ModArchiveHandle(string modId, string modFileId, string modFileName, string md5Hash, FileInfo archiveFile)
    {
        ModId = modId;
        ModFileId = modFileId;
        ModFileName = modFileName;
        MD5Hash = md5Hash;
        _archiveFile = archiveFile;
    }

    /// <summary>
    /// 从受管文件名解析出归档句柄；名称格式非法时抛出异常。
    /// </summary>
    internal static ModArchiveHandle FromManagedFile(FileInfo archiveFile)
    {
        var archiveFileName = Path.GetFileNameWithoutExtension(archiveFile.Name);

        var sections = archiveFileName.Split(ModArchiveRepository.Separator);

        // 规范名称必须正好 4 段：名称、模组 Id、文件 Id、哈希。
        if (sections.Length != 4)
            throw new InvalidArchiveNameFormatException();

        var modFileName = sections[0];
        var modId = sections[1];
        var modFileId = sections[2];
        var md5Hash = sections[3];

        if (string.IsNullOrEmpty(modFileName) || string.IsNullOrEmpty(modId) || string.IsNullOrEmpty(modFileId) ||
            string.IsNullOrEmpty(md5Hash))
            throw new InvalidArchiveNameFormatException();


        return new ModArchiveHandle(modId, modFileId, modFileName, md5Hash, archiveFile);
    }
}

/// <summary>
/// 归档文件名不符合受管命名规范时抛出的异常。
/// </summary>
public class InvalidArchiveNameFormatException : Exception
{
    /// <summary>
    /// 使用自定义消息构造异常。
    /// </summary>
    public InvalidArchiveNameFormatException(string message) : base(message)
    {
    }

    /// <summary>
    /// 使用默认消息构造异常。
    /// </summary>
    public InvalidArchiveNameFormatException() : base("Invalid archive name format")
    {
    }
}

/// <summary>
/// 归档仓库的初始化选项。
/// </summary>
public class SetupOptions
{
    private int _maxDirectorySizeGb = 10;

    /// <summary>
    /// 归档目录允许的最大容量（GB），默认 10。
    /// </summary>
    public int MaxDirectorySizeGb
    {
        get => _maxDirectorySizeGb;
        // 非正值一律按 0 处理，表示不保留任何归档。
        set => _maxDirectorySizeGb = value <= 0 ? 0 : value;
    }
}