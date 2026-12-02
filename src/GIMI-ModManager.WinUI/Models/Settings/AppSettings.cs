namespace GIMI_ModManager.WinUI.Models.Options;

/// <summary>
/// 应用级通用设置。
/// </summary>
public class AppSettings
{
    /// <summary>
    /// 该设置在设置存储中使用的键。
    /// </summary>
    public const string Key = "AppSettings";

    /// <summary>
    /// 界面语言标识。
    /// </summary>
    public string? Language { get; set; }
}