using JASM.ModManager.Core.GamesService.Models;

namespace JASM.ModManager.Core.GamesService.Interfaces;

/// <summary>
/// 单个游戏安装位置探测来源。实现必须是只读、无副作用的。
/// </summary>
public interface IGameInstallationSource
{
    /// <summary>
    /// 来源名称，用于日志。
    /// </summary>
    string Name { get; }

    /// <summary>
    /// 获取指定游戏的候选位置。实现应吞掉自身可预期的 IO / 注册表异常。
    /// </summary>
    /// <param name="options">目标游戏的探测配置。</param>
    /// <returns>候选位置集合；未找到时返回空集合。</returns>
    IReadOnlyList<GameInstallationCandidate> GetCandidates(GameDiscoveryOptions options);
}