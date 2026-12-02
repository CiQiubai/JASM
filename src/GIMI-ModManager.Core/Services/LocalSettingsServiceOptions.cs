namespace GIMI_ModManager.Core.Services;

/// <summary>
/// <see cref="LocalSettingsService"/> 的目录布局配置。测试可传入临时的
/// <see cref="ApplicationDataRoot"/>，从而避免读写真实的用户配置目录。
/// </summary>
public sealed class LocalSettingsServiceOptions
{
    /// <summary>
    /// JASM 应用数据根目录，默认为 <c>%LocalAppData%\JASM</c>。
    /// </summary>
    public string ApplicationDataRoot { get; init; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JASM");

    /// <summary>
    /// 追加到数据目录名与应用级设置文件名后的后缀。调试版本会传入 <c>_Debug</c>，
    /// 以免开发构建与已安装版本共享状态。
    /// </summary>
    public string FolderSuffix { get; init; } = string.Empty;
}
