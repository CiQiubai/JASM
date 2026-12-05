namespace JASM.ModManager.Core.GamesService.Models;

/// <summary>
/// 单个游戏的探测结果。
/// </summary>
/// <param name="Game">目标游戏。</param>
/// <param name="InstallPath">游戏安装根目录；未找到时为 <c>null</c>。</param>
/// <param name="ImporterRootPath">模型导入器根目录；未找到时为 <c>null</c>。</param>
/// <param name="ModsFolderPath">模组目录；未找到时为 <c>null</c>。</param>
/// <param name="Source">贡献最高分候选的来源。</param>
/// <param name="Score">候选得分，用于在多个来源间排序。</param>
public sealed record GameDiscoveryResult(
    SupportedGames Game,
    string? InstallPath,
    string? ImporterRootPath,
    string? ModsFolderPath,
    GameDiscoverySource Source,
    int Score)
{
    /// <summary>
    /// 是否找到了游戏本体。
    /// </summary>
    public bool IsGameInstalled => InstallPath is not null;

    /// <summary>
    /// 是否找到了模型导入器。
    /// </summary>
    public bool HasImporter => ImporterRootPath is not null;
}