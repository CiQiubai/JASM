namespace JASM.ModManager.Core.GamesService.Models;

/// <summary>
/// 探测来源标识，用于打分与日志。
/// </summary>
public enum GameDiscoverySource
{
    /// <summary>用户已保存的配置路径。</summary>
    ConfiguredPath,

    /// <summary>注册表卸载项或显式键值。</summary>
    Registry,

    /// <summary>Steam / Epic 等启动器库。</summary>
    LauncherLibrary,

    /// <summary>启动器保存的安装信息文件（HoYoPlay <c>gamedata.dat</c>、Kuro <c>kr_starter_game.json</c>）。</summary>
    LauncherConfig,

    /// <summary>常见安装目录。</summary>
    KnownFolder
}

/// <summary>
/// 探测来源返回的候选位置。安装根与导入器根至少有一个非空。
/// </summary>
/// <param name="InstallRoot">游戏安装根目录候选。</param>
/// <param name="ImporterRoot">模型导入器（3Dmigoto）根目录候选。</param>
/// <param name="Source">候选来源。</param>
public sealed record GameInstallationCandidate(
    string? InstallRoot,
    string? ImporterRoot,
    GameDiscoverySource Source);