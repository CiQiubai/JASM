using System.Text.Json.Serialization;

namespace GIMI_ModManager.WinUI.Models.Options;

/// <summary>
/// 外部进程路径配置（原神与 3DMigoto 的可执行文件）。
/// </summary>
public class ProcessOptions : ISettingsModel
{
    /// <summary>
    /// 该设置在设置存储中使用的键。
    /// </summary>
    [JsonIgnore]
    public string Key { get; } = "ProcessOptions";

    /// <summary>
    /// 原神可执行文件路径。
    /// </summary>
    public string? GenshinExePath { get; set; }

    /// <summary>
    /// 3DMigoto 可执行文件路径。
    /// </summary>
    public string? MigotoExePath { get; set; }
}

/// <summary>
/// 外部进程配置的基类，包含进程路径与工作目录。
/// </summary>
public abstract class ProcessOptionsBase : ISettingsModel
{
    /// <summary>
    /// 该设置在设置存储中使用的键，由派生类提供。
    /// </summary>
    [JsonIgnore]
    public abstract string Key { get; }

    /// <summary>
    /// 进程可执行文件路径。
    /// </summary>
    public string? ProcessPath { get; set; }

    /// <summary>
    /// 进程启动时的工作目录。
    /// </summary>
    public string? WorkingDirectory { get; set; }
}

/// <summary>
/// 原神进程的配置。
/// </summary>
public class GenshinProcessOptions : ProcessOptionsBase
{
    /// <summary>
    /// 设置键常量。
    /// </summary>
    [JsonIgnore]
    public const string KeyConst = "GenshinProcessOptions";

    /// <summary>
    /// 该设置在设置存储中使用的键。
    /// </summary>
    [JsonIgnore]
    public override string Key { get; } = KeyConst;
}

/// <summary>
/// 3DMigoto 进程的配置。
/// </summary>
public class MigotoProcessOptions : ProcessOptionsBase
{
    /// <summary>
    /// 设置键常量。
    /// </summary>
    [JsonIgnore]
    public const string KeyConst = "MigotoProcessOptions";

    /// <summary>
    /// 该设置在设置存储中使用的键。
    /// </summary>
    [JsonIgnore]
    public override string Key { get; } = KeyConst;
}