using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.Services.GameBanana;
using GIMI_ModManager.Core.Services.GameBanana.Models;
using Microsoft.Extensions.Logging;
using System.Text.Json.Serialization;

namespace GIMI_ModManager.WinUI.Services.ModHandling;

/// <summary>GameBanana 服务：将模组与其 GameBanana 页面信息、可用文件列表关联起来。</summary>
public partial class GameBananaService(
    ISkinManagerService skinManagerService,
    GameBananaCoreService gameBananaCoreService)
{
    /// <summary>日志记录器。</summary>
    [Inject]
    public partial ILogger<GameBananaService> Logger { get; set; }

    private readonly ISkinManagerService _skinManagerService = skinManagerService;
    private readonly GameBananaCoreService _gameBananaCoreService = gameBananaCoreService;


    /// <summary>根据模组标识获取其 GameBanana 页面信息。</summary>
    /// <param name="modId">模组标识。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>GameBanana 页面信息。</returns>
    public async Task<ModPageInfo> GetModInfoAsync(Guid modId, CancellationToken cancellationToken = default)
    {
        var mod = _skinManagerService.GetModById(modId);
        if (mod is null)
            throw new InvalidOperationException($"Mod with id {modId} not found");

        var modSettings = await mod.Settings.ReadSettingsAsync(useCache: true, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        if (modSettings.ModUrl is null)
            throw new InvalidOperationException("Mod url is null");


        return await GetModInfoAsync(modSettings.ModUrl, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>根据 GameBanana 页面地址获取页面信息。</summary>
    /// <param name="modUrl">GameBanana 模组页面地址。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>GameBanana 页面信息。</returns>
    public async Task<ModPageInfo> GetModInfoAsync(Uri modUrl, CancellationToken cancellationToken = default)
    {
        var modGbId = GetModIdFromUri(modUrl);

        if (modGbId is null)
            throw new InvalidGameBananaUrlException($"Invalid GameBanana url: {modUrl}");

        var result = await _gameBananaCoreService.GetModProfileAsync(new GbModId(modGbId), cancellationToken)
            .ConfigureAwait(false);

        if (result is null)
            throw new InvalidOperationException($"Mod with id {modGbId} not found");

        return result;
    }

    /// <summary>获取指定模组在 GameBanana 上的可用文件列表。</summary>
    /// <param name="modId">模组标识。</param>
    /// <param name="ignoreCache">是否忽略缓存强制重新拉取。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>检索结果，包含文件列表与检查时间。</returns>
    public async Task<ModsRetrievedResult> GetAvailableModFiles(Guid modId, bool ignoreCache = false,
        CancellationToken cancellationToken = default)
    {
        var mod = _skinManagerService.GetModById(modId);
        if (mod is null)
            throw new InvalidOperationException($"Mod with id {modId} not found");


        var modSettings = await mod.Settings.ReadSettingsAsync(useCache: true, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        if (modSettings.ModUrl is null)
            throw new InvalidOperationException("Mod url is null");

        var modGbId = GetModIdFromUri(modSettings.ModUrl);

        if (modGbId is null)
            throw new InvalidGameBananaUrlException(
                $"Invalid GameBanana url: {modSettings.ModUrl} | For mod {mod.FullPath}");

        var result = await _gameBananaCoreService
            .GetModFilesInfoAsync(new GbModId(modGbId), ignoreCache: ignoreCache, ct: cancellationToken)
            .ConfigureAwait(false);

        if (result is null)
            throw new InvalidOperationException($"Mod with id {modGbId} not found");


        return new ModsRetrievedResult()
        {
            ModId = modGbId,
            LastCheck = modSettings.LastChecked ?? modSettings.DateAdded ?? DateTime.MinValue,
            CheckTime = DateTime.Now,
            ModFiles = result,
            SitePageUrl = modSettings.ModUrl
        };
    }

    // 从 https://gamebanana.com/.../<id> 形式的地址中取出末尾的数字 ID
    private string? GetModIdFromUri(Uri modUrl)
    {
        var segments = modUrl.Segments;
        if (segments.Length < 2)
            return null;


        if (!modUrl.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) ||
            !modUrl.Host.Equals("gamebanana.com", StringComparison.OrdinalIgnoreCase))
            return null;


        var modId = segments.Last();
        return modId;
    }
}

/// <summary>从 GameBanana 检索到的模组文件结果。</summary>
public record ModsRetrievedResult
{
    /// <summary>GameBanana 上的模组 ID。</summary>
    public required string ModId { get; init; }

    /// <summary>本次检查时间。</summary>
    public required DateTime CheckTime { get; init; }
    /// <summary>上一次检查时间，用于判断是否有新文件。</summary>
    public required DateTime LastCheck { get; init; }
    /// <summary>模组的 GameBanana 页面地址。</summary>
    public required Uri SitePageUrl { get; init; } = null!;
    /// <summary>是否存在上次检查之后新增的文件。</summary>
    [JsonIgnore]
    public bool AnyNewMods => ModFiles.Any(m => m.DateAdded > LastCheck);
    /// <summary>模组的可用文件列表。</summary>
    public required IReadOnlyList<ModFileInfo> ModFiles { get; init; }
}