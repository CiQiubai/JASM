using System.Text.Json.Serialization;

namespace JASM.ModManager.WinUI.Models.Options;

/// <summary>
/// 更新检查器的配置。
/// </summary>
public class UpdateCheckerOptions
{
    /// <summary>
    /// 该设置在设置存储中使用的键。
    /// </summary>
    [JsonIgnore]
    public const string Key = "UpdateChecker";

    /// <summary>
    /// 用户选择忽略的版本号，该版本及其之前不再提示更新。
    /// </summary>
    public Version? IgnoreNewVersion { get; set; }
}