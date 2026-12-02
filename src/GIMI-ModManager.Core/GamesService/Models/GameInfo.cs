using GIMI_ModManager.Core.GamesService.JsonModels;

namespace GIMI_ModManager.Core.GamesService.Models;

/// <summary>
/// 游戏的元信息，包含名称、图标、GameBanana 链接与模型导入工具信息。
/// </summary>
public record GameInfo
{
    /// <summary>
    /// 从 JSON 配置与资源目录构建游戏元信息。
    /// </summary>
    /// <param name="jsonGame">游戏 JSON 配置。</param>
    /// <param name="assetsDirectoryInfo">资源根目录，用于定位图标文件。</param>
    internal GameInfo(JsonGame jsonGame, DirectoryInfo assetsDirectoryInfo)
    {
        GameName = jsonGame.GameName?.Trim() ?? "";
        GameShortName = jsonGame.GameShortName?.Trim() ?? "";
        // 未配置图标时回退到默认图标文件
        GameIcon = Path.Combine(assetsDirectoryInfo.FullName, "Images", jsonGame.GameIcon?.Trim() ?? "Start_Game.png");
        // 链接无效时回退到默认站点
        GameBananaUrl = Uri.TryCreate(jsonGame.GameBananaUrl, UriKind.Absolute, out var gameBananaUrl)
            ? gameBananaUrl
            : new Uri("https://gamebanana.com/");
        GameModelImporterUrl =
            Uri.TryCreate(jsonGame.GameModelImporterUrl, UriKind.Absolute, out var gameModelImporterUrl)
                ? gameModelImporterUrl
                : new Uri("https://github.com/SilentNightSound");

        GameModelImporterName = jsonGame.GameModelImporterName ?? "";
        GameModelImporterShortName = jsonGame.GameModelImporterShortName ?? "";
        GameModelImporterExeNames = jsonGame.GameModelImporterExeName.ToList() ?? [];
    }

    /// <summary>
    /// 游戏全名。
    /// </summary>
    public string GameName { get; }

    /// <summary>
    /// 游戏简称。
    /// </summary>
    public string GameShortName { get; }

    /// <summary>
    /// 游戏图标的完整文件路径。
    /// </summary>
    public string GameIcon { get; }

    /// <summary>
    /// GameBanana 页面地址。
    /// </summary>
    public Uri GameBananaUrl { get; }

    /// <summary>
    /// 游戏模型导入工具的下载地址。
    /// </summary>
    public Uri GameModelImporterUrl { get; }

    /// <summary>
    /// 游戏模型导入工具名称。
    /// </summary>
    public string GameModelImporterName { get; }

    /// <summary>
    /// 游戏模型导入工具简称。
    /// </summary>
    public string GameModelImporterShortName { get; }

    /// <summary>
    /// 游戏模型导入工具的可执行文件名列表。
    /// </summary>
    public IReadOnlyList<string> GameModelImporterExeNames { get; }
}