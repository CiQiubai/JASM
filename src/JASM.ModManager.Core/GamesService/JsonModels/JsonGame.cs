namespace JASM.ModManager.Core.GamesService.JsonModels;

/// <summary>
/// 游戏元信息的 JSON 配置模型，对应 game.json。
/// </summary>
internal class JsonGame
{
    /// <summary>
    /// 游戏全名。
    /// </summary>
    public string GameName { get; set; } = string.Empty;

    /// <summary>
    /// 游戏简称。
    /// </summary>
    public string GameShortName { get; set; } = string.Empty;

    /// <summary>
    /// 游戏进程名（不含 .exe），用于运行状态判定与 Elevator 刷新目标。
    /// </summary>
    public string GameProcessName { get; set; } = string.Empty;

    /// <summary>
    /// 游戏图标文件名。
    /// </summary>
    public string GameIcon { get; set; } = string.Empty;

    /// <summary>
    /// 稀有度单位的显示名。
    /// </summary>
    public string RarityName { get; set; } = string.Empty;

    /// <summary>
    /// GameBanana 页面地址。
    /// </summary>
    public string GameBananaUrl { get; set; } = string.Empty;

    /// <summary>
    /// 游戏模型导入工具的下载地址。
    /// </summary>
    public string GameModelImporterUrl { get; set; } = string.Empty;

    /// <summary>
    /// 游戏模型导入工具名称。
    /// </summary>
    public string GameModelImporterName { get; set; } = string.Empty;

    /// <summary>
    /// 游戏模型导入工具简称。
    /// </summary>
    public string GameModelImporterShortName { get; set; } = string.Empty;

    /// <summary>
    /// 游戏模型导入工具的可执行文件名列表。
    /// </summary>
    public string[] GameModelImporterExeName { get; set; } = [];

    /// <summary>
    /// 可选的自动探测配置；缺省时使用基于其它字段推导的默认值。
    /// </summary>
    public JsonGameDiscovery? GameDiscovery { get; set; }
}