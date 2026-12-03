using JASM.ModManager.Core.Services.GameBanana.ApiModels;
using JASM.ModManager.Core.Services.GameBanana.Models;
using Polly;
using Polly.RateLimiting;
using Polly.Registry;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Net;
using System.Text.Json;

namespace JASM.ModManager.Core.Services.GameBanana;

/// <summary>
/// 基于 HTTP 的 GameBanana API 客户端实现，使用 Polly 弹性管道处理限流与重试。
/// </summary>
public sealed class ApiGameBananaClient(
    HttpClient httpClient,
    ResiliencePipelineProvider<string> resiliencePipelineProvider,
    ILogger<ApiGameBananaClient> logger,
    TimeProvider timeProvider)
    : IApiGameBananaClient
{
    private readonly ILogger<ApiGameBananaClient> _logger = logger;

    private readonly HttpClient _httpClient = httpClient;
    private readonly ResiliencePipeline _resiliencePipeline = resiliencePipelineProvider.GetPipeline(HttpClientName);
    private readonly TimeProvider _timeProvider = timeProvider;

    /// <summary>注册到 DI 的 HttpClient 名称。</summary>
    public const string HttpClientName = nameof(IApiGameBananaClient);

    private const string DownloadUrl = "https://gamebanana.com/dl/";
    private const string ApiUrl = "https://gamebanana.com/apiv11/Mod/";
    private const string HealthCheckUrl = "https://gamebanana.com/apiv11";

    /// <summary>
    /// 检查 GameBanana API 是否可用；同时检测响应头中是否出现弃用标记。
    /// </summary>
    /// <returns>API 返回 200 OK 时返回 <c>true</c>。</returns>
    public async Task<bool> HealthCheckAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _httpClient.GetAsync(HealthCheckUrl, cancellationToken).ConfigureAwait(false);

        // 若响应头提示 API 已弃用，记录警告并在调试器下断点，提醒尽快迁移。
        foreach (var (key, value) in response.Headers)
        {
            if (key.Contains("Deprecation", StringComparison.OrdinalIgnoreCase) ||
                key.Contains("Deprecated", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning("GameBanana API is deprecated: {Key}={Value}", key, value);
                Debugger.Break();
                break;
            }
        }

        return response.StatusCode == HttpStatusCode.OK;
    }

    /// <summary>
    /// 获取模组资料；反序列化失败时抛出异常。
    /// </summary>
    /// <param name="modId">模组 Id。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <exception cref="HttpRequestException">响应无法反序列化。</exception>
    public async Task<ApiModProfile?> GetModProfileAsync(GbModId modId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(modId);

        var modPageApiUrl = GetModInfoUrl(modId);

        using var response = await SendRequest(modPageApiUrl, cancellationToken).ConfigureAwait(false);

        _logger.LogDebug("Got response from GameBanana: {response}", response.StatusCode);
        await using var contentStream =
            await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);

        var apiResponse =
            await JsonSerializer.DeserializeAsync<ApiModProfile>(contentStream,
                cancellationToken: cancellationToken).ConfigureAwait(false);


        if (apiResponse == null)
        {
            _logger.LogError("Failed to deserialize GameBanana response: {content}", contentStream);
            throw new HttpRequestException(
                $"Failed to deserialize GameBanana response. Reason: {response?.ReasonPhrase}");
        }

        return apiResponse;
    }

    /// <summary>
    /// 获取模组文件信息；反序列化失败时抛出异常。
    /// </summary>
    /// <param name="modId">模组 Id。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <exception cref="HttpRequestException">响应无法反序列化。</exception>
    public async Task<ApiModFilesInfo?> GetModFilesInfoAsync(GbModId modId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(modId);

        var requestUrl = GetModFilesInfoUrl(modId);

        using var response = await SendRequest(requestUrl, cancellationToken).ConfigureAwait(false);

        _logger.LogDebug("Got response from GameBanana: {response}", response.StatusCode);
        await using var contentStream =
            await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);

        var apiResponse =
            await JsonSerializer.DeserializeAsync<ApiModFilesInfo>(contentStream,
                cancellationToken: cancellationToken).ConfigureAwait(false);


        if (apiResponse == null)
        {
            _logger.LogError("Failed to deserialize GameBanana response: {content}", contentStream);
            throw new HttpRequestException(
                $"Failed to deserialize GameBanana response. Reason: {response?.ReasonPhrase}");
        }

        return apiResponse;
    }

    /// <summary>
    /// 通过备用接口检查模组文件是否存在；响应内容不含 "error:" 即视为存在。
    /// </summary>
    public async Task<bool> ModFileExists(GbModFileId modFileId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(modFileId);

        var requestUrl = GetAltUrlForModInfo(modFileId);

        using var response = await SendRequest(requestUrl, cancellationToken).ConfigureAwait(false);

        var content = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        return !content.Contains("error:", StringComparison.OrdinalIgnoreCase);
    }

    // 使用旧版 api.gamebanana.com 的 Item/Data 接口查询文件是否存在。
    private static Uri GetAltUrlForModInfo(GbModFileId modFileId)
    {
        return new Uri(
            $"https://api.gamebanana.com/Core/Item/Data?itemid={modFileId}&itemtype=File&fields=file");
    }

    /// <summary>
    /// 下载模组文件到指定文件流，并可选地按百分比报告进度。
    /// </summary>
    /// <param name="modFileId">模组文件 Id。</param>
    /// <param name="destinationFile">写入目标文件流。</param>
    /// <param name="progress">进度回调（0-100），为 <c>null</c> 时不报告。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <exception cref="InvalidOperationException">模组不存在（404）。</exception>
    /// <exception cref="HttpRequestException">响应状态非 200。</exception>
    public async Task DownloadModAsync(GbModFileId modFileId, FileStream destinationFile, IProgress<int>? progress,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modFileId, nameof(modFileId));
        ArgumentNullException.ThrowIfNull(destinationFile);
        var downloadUrl = DownloadUrl + modFileId;


        using var response = await _httpClient
            .GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new InvalidOperationException("Mod not found.");

        if (response.StatusCode != HttpStatusCode.OK)
            throw new HttpRequestException(
                $"Failed to download mod from GameBanana. Reason: {response?.ReasonPhrase}");

        var contentLength = response.Content.Headers.ContentLength;

        await using var downloadStream =
            await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);

        // 已知总长度且提供了进度回调时，后台轮询目标文件大小来估算进度。
        if (contentLength is not null && progress is not null)
            _ = Task.Run(() => DownloadMonitor(contentLength.Value, destinationFile.Name, progress, cancellationToken),
                cancellationToken);

        await downloadStream.CopyToAsync(destinationFile, cancellationToken).ConfigureAwait(false);
    }

    // 每 200ms 读取一次目标文件大小并换算为百分比；调试版本会向上抛出异常，发布版本静默忽略。
    private async Task DownloadMonitor(long totalSizeBytes, string downloadFilePath, IProgress<int> progress,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var file = new FileInfo(downloadFilePath);
            while (!cancellationToken.IsCancellationRequested && file.Length < totalSizeBytes)
            {
                file.Refresh();
                await Task.Delay(TimeSpan.FromMilliseconds(200), _timeProvider, cancellationToken).ConfigureAwait(false);
                var fileSize = file.Length;
                progress.Report((int)Math.Round((decimal)fileSize / (decimal)totalSizeBytes * 100));
            }
        }
        catch (Exception)
        {
#if DEBUG
            throw;
#endif
        }
    }

    private Uri GetModFilesInfoUrl(GbModId gbModId)
    {
        return new Uri(ApiUrl + gbModId + "/DownloadPage");
    }

    private Uri GetModInfoUrl(GbModId gbModId)
    {
        return new Uri(ApiUrl + gbModId + "/ProfilePage");
    }

    // 发送 GET 请求：默认走 Polly 弹性管道；若处于忽略限流作用域则直接请求。
    private async Task<HttpResponseMessage> SendRequest(Uri downloadsApiUrl, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        retry:
        try
        {
            // 主动延迟 200ms，降低触发 GameBanana 限流的概率。
            await Task.Delay(TimeSpan.FromMilliseconds(200), _timeProvider, cancellationToken).ConfigureAwait(false);

            if (IgnorePollyLimiterScope.IsIgnored)
            {
                response = await _httpClient.GetAsync(downloadsApiUrl, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                // 使用匿名状态对象，避免闭包分配
                var state = new { url = downloadsApiUrl, httpClient = _httpClient };

                response = await _resiliencePipeline.ExecuteAsync(
                        async (context, token) => await context.httpClient.GetAsync(context.url, token)
                            .ConfigureAwait(false),
                        state, cancellationToken)
                    .ConfigureAwait(false);
            }
        }
        catch (RateLimiterRejectedException e)
        {
            // 被本地令牌桶拒绝：RetryAfter 取自限流器的补充周期（1 秒），并非服务端建议值；
            // 若为空则退化为 2 秒。
            _logger.LogDebug("Rate limit exceeded, retrying after {retryAfter}", e.RetryAfter);
            var delay = e.RetryAfter ?? TimeSpan.FromSeconds(2);

            await Task.Delay(delay, _timeProvider, cancellationToken).ConfigureAwait(false);
            goto retry;
        }


        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError("Failed to get mod info from GameBanana: {response} | Url: {Url}", response,
                downloadsApiUrl);
            throw new HttpRequestException(
                $"Failed to get mod info from GameBanana. Reason: {response?.ReasonPhrase ?? "Unknown"} | Url: {downloadsApiUrl}");
        }

        _logger.LogDebug("Response received {Time} | {Url}", _timeProvider.GetLocalNow(), downloadsApiUrl);

        return response;
    }
}