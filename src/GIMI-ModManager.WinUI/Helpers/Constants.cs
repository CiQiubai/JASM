namespace GIMI_ModManager.WinUI.Helpers;

/// <summary>
/// 存放应用中使用的外部链接常量。
/// </summary>
public static class Constants
{
    /// <summary>
    /// JASM 项目的 GitHub 仓库地址。
    /// </summary>
    public static Uri JASM_GITHUB { get; } = new("https://github.com/Jorixon/JASM");

    /// <summary>
    /// JASM 在 GameBanana 上的工具页面地址。
    /// </summary>
    public static Uri JASM_GAMEBANANA { get; } = new("https://gamebanana.com/tools/14574");
}