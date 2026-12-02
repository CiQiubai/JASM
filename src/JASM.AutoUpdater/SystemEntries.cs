namespace JASM.AutoUpdater;

/// <summary>
/// 定义安装过程中必须拒绝处理受保护的系统/用户文件夹名称。
/// </summary>
public static class SystemEntries
{
    // 这些名称一旦出现在目标目录中就会中止安装，因为它们属于系统或用户文件/文件夹，
    // 安装器绝不应触碰。
    /// <summary>
    /// 安装器不得删除的受保护文件夹名称集合。
    /// </summary>
    public static string[] WindowsEntries { get; } = new[]
    {
        "Windows",
        "Program Files",
        "Program Files (x86)",
        "ProgramData",
        "System32",
        "SysWOW64",
        "Documents",
        "Desktop",
        "AppData",
        "Music",
        "Videos",
        "Pictures",
        "Downloads",
        "OneDrive"
    };
}