using JASM.ModManager.Core.GamesService.JsonModels;
using System.Text.Json;

namespace JASM.ModManager.Core.GamesService.Models;

/// <summary>
/// 游戏的元信息，包含名称、图标、GameBanana 链接与模型导入工具信息。
/// </summary>
public record GameInfo
{
    /// <summary>
    /// 从指定游戏资源目录的 game.json 读取游戏进程名，供无法持有
    /// <c>IGameService</c> 的调用方（如 Elevator 服务）使用。
    /// </summary>
    /// <param name="gameAssetsDirectory">包含 game.json 的游戏资源目录。</param>
    /// <returns>游戏进程名（不含 .exe）；文件缺失或未配置时返回空字符串。</returns>
    public static async Task<string> ReadGameProcessNameAsync(string gameAssetsDirectory)
    {
        var gameFilePath = Path.Combine(gameAssetsDirectory, "game.json");
        if (!File.Exists(gameFilePath))
            return string.Empty;

        var jsonGame = JsonSerializer.Deserialize<JsonGame>(await File.ReadAllTextAsync(gameFilePath)
            .ConfigureAwait(false));

        return jsonGame?.GameProcessName?.Trim() ?? string.Empty;
    }
    /// <summary>
    /// 从 JSON 配置与资源目录构建游戏元信息。
    /// </summary>
    /// <param name="jsonGame">游戏 JSON 配置。</param>
    /// <param name="assetsDirectoryInfo">资源根目录，用于定位图标文件。</param>
    internal GameInfo(JsonGame jsonGame, DirectoryInfo assetsDirectoryInfo)
    {
        GameName = jsonGame.GameName?.Trim() ?? "";
        GameShortName = jsonGame.GameShortName?.Trim() ?? "";
        GameProcessName = jsonGame.GameProcessName?.Trim() ?? "";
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

        var game = Enum.TryParse<SupportedGames>(GameShortName, out var parsed)
            ? parsed
            : default;
        GameDiscovery = GameDiscoveryOptions.Create(game, jsonGame);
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
    /// 游戏进程名（不含 .exe）。未配置时为空字符串。
    /// </summary>
    public string GameProcessName { get; }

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

    /// <summary>
    /// 自动探测配置（已应用默认值）。
    /// </summary>
    public GameDiscoveryOptions GameDiscovery { get; }
}