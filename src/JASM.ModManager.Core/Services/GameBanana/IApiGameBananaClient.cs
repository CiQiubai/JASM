using JASM.ModManager.Core.Services.GameBanana.ApiModels;
using JASM.ModManager.Core.Services.GameBanana.Models;

namespace JASM.ModManager.Core.Services.GameBanana;

/// <summary>
/// GameBanana API 客户端接口。
/// </summary>
public interface IApiGameBananaClient
{
    /// <summary>
    /// 检查 GameBanana API 是否可访问。
    /// </summary>
    public Task<bool> HealthCheckAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 从 GameBanana API 获取模组资料。
    /// </summary>
    /// <param name="modId">GameBanana 的模组 Id。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>模组存在时返回 <see cref="ApiModProfile"/>，否则返回 <c>null</c>。</returns>
    public Task<ApiModProfile?> GetModProfileAsync(GbModId modId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 从 GameBanana API 获取模组文件信息。
    /// </summary>
    /// <param name="modId">GameBanana 的模组 Id。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>模组存在时返回 <see cref="ApiModFilesInfo"/>，否则返回 <c>null</c>。</returns>
    public Task<ApiModFilesInfo?> GetModFilesInfoAsync(GbModId modId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 检查模组文件是否存在于 GameBanana。
    /// </summary>
    public Task<bool> ModFileExists(GbModFileId modFileId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 从 GameBanana 下载模组文件。
    /// </summary>
    /// <param name="modFileId">GameBanana 的模组文件 Id。</param>
    /// <param name="destinationFile">用于写入内容的目标文件流。</param>
    /// <param name="progress">以 0 到 100 的百分比报告下载进度。</param>
    /// <param name="cancellationToken">取消下载，但不会删除目标文件。</param>
    /// <exception cref="InvalidOperationException">未找到模组。</exception>
    /// <exception cref="HttpRequestException">HTTP 请求失败。</exception>
    public Task DownloadModAsync(GbModFileId modFileId, FileStream destinationFile, IProgress<int>? progress,
        CancellationToken cancellationToken = default);
}