using System.Text.Json.Serialization;

namespace JASM.ModManager.WinUI.Models.Settings;

/// <summary>
/// 模组安装器的持久化设置。
/// </summary>
internal class ModInstallerSettings
{
    /// <summary>
    /// 该设置在设置存储中使用的键。
    /// </summary>
    [JsonIgnore]
    public const string Key = "ModInstallerSettings";

    /// <summary>
    /// 安装完成后是否自动启用模组。
    /// </summary>
    public bool EnableModOnInstall { get; set; }

    /// <summary>
    /// 安装器窗口是否保持在最前。
    /// </summary>
    public bool ModInstallerWindowOnTop { get; set; }
}