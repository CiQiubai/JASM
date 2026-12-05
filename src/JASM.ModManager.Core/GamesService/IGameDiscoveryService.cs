using JASM.ModManager.Core.GamesService.Models;

namespace JASM.ModManager.Core.GamesService;

/// <summary>
/// 游戏安装位置自动探测入口。所有探测均为只读操作，不会修改任何配置。
/// </summary>
public interface IGameDiscoveryService
{
    /// <summary>
    /// 探测所有受支持游戏。
    /// </summary>
    /// <param name="cancellationToken">取消标记。</param>
    /// <returns>找到的游戏结果；未找到任何结果时返回空集合。</returns>
    Task<IReadOnlyList<GameDiscoveryResult>> DiscoverAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 探测单个游戏。
    /// </summary>
    /// <param name="game">目标游戏。</param>
    /// <param name="configuredImporterRoot">当前已保存的导入器根，作为最高优先级候选。</param>
    /// <param name="cancellationToken">取消标记。</param>
    /// <returns>探测结果；未找到时返回 <c>null</c>。</returns>
    Task<GameDiscoveryResult?> DiscoverGameAsync(SupportedGames game, string? configuredImporterRoot = null,
        CancellationToken cancellationToken = default);
}