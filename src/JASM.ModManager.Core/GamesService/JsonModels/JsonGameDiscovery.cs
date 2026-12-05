namespace JASM.ModManager.Core.GamesService.JsonModels;

/// <summary>
/// <c>game.json</c> 中的可选 <c>GameDiscovery</c> 节点，用于描述本机自动探测所需的线索。
/// 所有字段都可缺省，缺省时由 <c>GameDiscoveryOptions</c> 依据既有元数据补全默认值。
/// </summary>
internal class JsonGameDiscovery
{
    /// <summary>
    /// 游戏可执行文件名列表，用于确认安装根目录。
    /// </summary>
    public string[]? ExecutableNames { get; set; }

    /// <summary>
    /// 游戏安装目录可能使用的文件夹名列表。
    /// </summary>
    public string[]? InstallFolderNames { get; set; }

    /// <summary>
    /// 模型导入器（3Dmigoto）目录可能使用的文件夹名列表。
    /// </summary>
    public string[]? ImporterFolderNames { get; set; }

    /// <summary>
    /// 模组子目录名，缺省为 <c>Mods</c>。
    /// </summary>
    public string? ModsFolderName { get; set; }

    /// <summary>
    /// 在安装根目录下查找可执行文件的最大目录深度，缺省为 4。
    /// </summary>
    public int? ExecutableSearchDepth { get; set; }

    /// <summary>
    /// Steam AppID 列表，用于直接读取 <c>appmanifest_&lt;id&gt;.acf</c> 定位安装目录。
    /// </summary>
    public int[]? SteamAppIds { get; set; }

    /// <summary>
    /// 注册表卸载项 <c>DisplayName</c> 的匹配片段列表。
    /// </summary>
    public string[]? UninstallDisplayNamePatterns { get; set; }

    /// <summary>
    /// 显式声明的注册表键值，作为卸载项之外的补充来源。
    /// </summary>
    public JsonRegistryValueLookup[]? RegistryValues { get; set; }
}

/// <summary>
/// <c>GameDiscovery.RegistryValues</c> 中的单个注册表键值声明。
/// </summary>
internal class JsonRegistryValueLookup
{
    /// <summary>
    /// 注册表根，支持 <c>HKCU</c> / <c>HKLM</c>。
    /// </summary>
    public string? Hive { get; set; }

    /// <summary>
    /// 键路径。
    /// </summary>
    public string? Key { get; set; }

    /// <summary>
    /// 值名；值本身可以是目录或可执行文件路径。
    /// </summary>
    public string? Value { get; set; }
}