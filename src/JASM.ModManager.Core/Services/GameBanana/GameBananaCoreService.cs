using JASM.ModManager.Core.Helpers;
using JASM.ModManager.Core.Services.GameBanana.ApiModels;
using JASM.ModManager.Core.Services.GameBanana.Models;
using Microsoft.Extensions.DependencyInjection;
using System.Collections.Concurrent;

namespace JASM.ModManager.Core.Services.GameBanana;

/// <summary>
/// 面向 GameBanana 的高层服务，提供模组资料查询、文件检测与下载等功能，
/// 并通过缓存减少 API 调用次数。
/// </summary>
public sealed class GameBananaCoreService(
    IServiceProvider serviceProvider,
    ModArchiveRepository modArchiveRepository,
    TimeProvider? timeProvider = null)
{
    private readonly IServiceProvider _serviceProvider = serviceProvider;
    private readonly ModArchiveRepository _modArchiveRepository = modArchiveRepository;

    private readonly ApiGameBananaCache _cache = new(TimeSpan.FromMinutes(10), timeProvider ?? TimeProvider.System);
    private readonly ConcurrentDictionary<Uri, DownloadHandle> _downloadHandles = new();


    private IApiGameBananaClient CreateApiGameBananaClient() =>
        _serviceProvider.GetRequiredService<IApiGameBananaClient>();

    /// <summary>
    /// 检查 GameBanana API 是否可访问。
    /// </summary>
    public async Task<bool> HealthCheckAsync(CancellationToken ct = default)
    {
        var apiGameBananaClient = CreateApiGameBananaClient();

        return await apiGameBananaClient.HealthCheckAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// 获取模组资料，并使用缓存减少 API 调用。
    /// 返回的 <see cref="ModPageInfo"/> 中也包含模组文件信息 <see cref="ModFileInfo"/>。
    /// </summary>
    public async Task<ModPageInfo?> GetModProfileAsync(GbModId modId, CancellationToken ct = default)
    {
        var cachedModProfile = _cache.Get<ModPageInfo>(modId);

        if (cachedModProfile != null)
            return cachedModProfile;

        var apiGameBananaClient = CreateApiGameBananaClient();

        var apiModProfile = await apiGameBananaClient.GetModProfileAsync(modId, ct).ConfigureAwait(false);

        if (apiModProfile == null)
            return null;


        var modInfo = new ModPageInfo(apiModProfile);

        _cache.Set(modId, modInfo);

        return modInfo;
    }

    /// <summary>
    /// 尝试按 MD5 哈希获取本地已缓存的模组归档。
    /// </summary>
    public async Task<ModArchiveHandle?> GetLocalModArchiveByMd5HashAsync(string md5Hash,
        CancellationToken ct = default) =>
        await _modArchiveRepository.FirstOrDefaultAsync(modFile => modFile.MD5Hash == md5Hash, ct)
            .ConfigureAwait(false);

    /// <summary>
    /// 获取模组的文件信息，并使用缓存减少 API 调用。相比 <see cref="GetModProfileAsync"/> 更轻量。
    /// </summary>
    /// <param name="modId">模组 Id。</param>
    /// <param name="ignoreCache">是否忽略缓存强制请求。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>模组文件信息列表；模组不存在时返回 <c>null</c>。</returns>
    public async Task<IReadOnlyList<ModFileInfo>?> GetModFilesInfoAsync(GbModId modId, bool ignoreCache = false,
        CancellationToken ct = default)
    {
        var apiGameBananaClient = CreateApiGameBananaClient();

        var modFilesInfo = await GetModFilesInfoAsync(apiGameBananaClient, modId, ignoreCache: ignoreCache, ct: ct)
            .ConfigureAwait(false);

        if (modFilesInfo == null)
            return null;

        return new List<ModFileInfo>(modFilesInfo.Files.Select(x => new ModFileInfo(x, modId)));
    }

    /// <summary>
    /// 并行检查多个模组文件是否存在，并缓存结果。
    /// </summary>
    /// <param name="modFileIdentifier">待检查的文件 Id 集合。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>文件 Id 到是否存在的结果映射。</returns>
    public async Task<Dictionary<GbModFileId, bool>> ModFilesExists(
        IEnumerable<GbModFileId> modFileIdentifier, CancellationToken ct = default)
    {
        var apiGameBananaClient = CreateApiGameBananaClient();


        var results = new ConcurrentDictionary<GbModFileId, bool>();

        await Parallel.ForEachAsync(modFileIdentifier, ct, async (i, cancellationToken) =>
        {
            var modFileExists = _cache.Get<ExistsResult>(i.ModFileId);

            if (modFileExists is null)
            {
                var result = await apiGameBananaClient.ModFileExists(i, cancellationToken)
                    .ConfigureAwait(false);

                modFileExists = new ExistsResult { Exists = result };

                _cache.Set(i.ModFileId, modFileExists);
            }

            results[i] = modFileExists.Exists;
        }).ConfigureAwait(false);

        return new Dictionary<GbModFileId, bool>(results);
    }

    // 用于缓存“文件是否存在”查询结果。
    private class ExistsResult
    {
        public required bool Exists { get; init; }
    }

    // 保护下载句柄字典，避免并发发起同一 URL 的重复下载。
    private readonly AsyncLock _downloadLock = new();

    /// <summary>
    /// 从 GameBanana 下载模组。使用缓存减少 API 调用，下载前先检查本地归档缓存，并避免重复下载同一文件。
    /// </summary>
    /// <param name="modFileIdentifier">模组文件标识。</param>
    /// <param name="progress">可选的进度回调，范围 0 到 100。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>下载后归档文件的绝对路径。</returns>
    /// <exception cref="InvalidOperationException">模组或模组文件不存在。</exception>
    public async Task<string> DownloadModAsync(GbModFileIdentifier modFileIdentifier, IProgress<int>? progress = null,
        CancellationToken ct = default)
    {
        var cachedDataUsed = true;
        var modFilesInfo = _cache.Get<ApiModFilesInfo>(modFileIdentifier.ModId);
        var apiGameBananaClient = CreateApiGameBananaClient();

        if (modFilesInfo is null)
        {
            modFilesInfo = await GetModFilesInfoAsync(apiGameBananaClient, modFileIdentifier.ModId, ct: ct)
                .ConfigureAwait(false);

            if (modFilesInfo == null)
                throw new InvalidOperationException($"Mod with id {modFileIdentifier.ModId} not found");

            cachedDataUsed = false;
        }

        var modFileInfo = modFilesInfo.Files.FirstOrDefault(x => x.FileId.ToString() == modFileIdentifier.ModFileId);
        if (modFileInfo is null)
        {
            if (cachedDataUsed)
                // 缓存中未找到该文件，忽略缓存直接从 API 再查一次
                modFileInfo = (await GetModFilesInfoAsync(apiGameBananaClient, modFileIdentifier.ModId, true, ct)
                        .ConfigureAwait(false))
                    ?.Files.FirstOrDefault(x => x.FileId.ToString() == modFileIdentifier.ModFileId);

            if (modFileInfo is null)
                throw new InvalidOperationException($"Mod file with id {modFileIdentifier.ModFileId} not found");
        }


        var modArchiveHandle =
            await GetLocalModArchiveByMd5HashAsync(modFileInfo.Md5Checksum, ct).ConfigureAwait(false);

        if (modArchiveHandle != null)
            // 本地已存在相同内容的归档，直接复用
            return modArchiveHandle.FullName;

        var downloadUri = Uri.TryCreate(modFileInfo.DownloadUrl, UriKind.Absolute, out var parsedDownloadUrl)
            ? parsedDownloadUrl
            : null;
        Task<ModArchiveHandle> downloadTask;

        // 防止同一 URL 被重复下载
        using (var _ = await _downloadLock.LockAsync(cancellationToken: ct).ConfigureAwait(false))
        {
            if (downloadUri is not null && _downloadHandles.TryGetValue(downloadUri, out var downloadHandle))
            {
                // 已有同一 URL 的下载任务在跑，直接复用其结果
                modArchiveHandle = await downloadHandle.DownloadTask.ConfigureAwait(false);
                return modArchiveHandle.FullName;
            }

            downloadTask = _modArchiveRepository.CreateAndTrackModArchiveAsync(
                async (fileStream) =>
                {
                    await apiGameBananaClient.DownloadModAsync(modFileIdentifier.ModFileId, fileStream, progress, ct)
                        .ConfigureAwait(false);
                    return modFileInfo.FileName;
                }, modFileIdentifier, cancellationToken: ct);

            if (downloadUri is not null)
            {
                var handle = new DownloadHandle()
                {
                    DownloadUri = downloadUri,
                    DownloadTask = downloadTask
                };

                _downloadHandles.AddOrUpdate(downloadUri, handle, (_, _) => handle);
            }
        }

        try
        {
            modArchiveHandle = await downloadTask.ConfigureAwait(false);
        }
        finally
        {
            if (downloadUri is not null)
                // 无论成功、取消还是失败，都移除下载句柄，避免残留
                _downloadHandles.TryRemove(downloadUri, out _);
        }


        return modArchiveHandle.FullName;
    }


    // 获取文件信息的内部实现：按需读取缓存，并在请求后写回缓存。
    private async Task<ApiModFilesInfo?> GetModFilesInfoAsync(
        IApiGameBananaClient apiClient, GbModId modId,
        bool ignoreCache = false, CancellationToken ct = default)
    {
        if (!ignoreCache)
        {
            var cachedModFilesInfo = _cache.Get<ApiModFilesInfo>(modId);
            if (cachedModFilesInfo != null)
                return cachedModFilesInfo;
        }


        var modFilesInfo = await apiClient.GetModFilesInfoAsync(modId, ct)
            .ConfigureAwait(false);

        if (modFilesInfo == null)
            return null;

        _cache.Set(modId, modFilesInfo);
        return modFilesInfo;
    }
}

/// <summary>
/// 表示一次进行中的下载任务，用于去重与复用。
/// </summary>
public sealed class DownloadHandle()
{
    /// <summary>下载地址。</summary>
    public required Uri DownloadUri { get; init; }

    /// <summary>返回下载归档的任务。</summary>
    public required Task<ModArchiveHandle> DownloadTask { get; init; }
}