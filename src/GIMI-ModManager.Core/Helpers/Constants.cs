namespace GIMI_ModManager.Core.Helpers;

/// <summary>
/// 应用内共享的常量。
/// </summary>
public static class Constants
{
    /// <summary>
    /// 支持的预览图扩展名。
    /// </summary>
    public static IReadOnlyCollection<string> SupportedImageExtensions { get; } = new[]
        { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff", ".ico", ".svg", ".webp", ".bitmap" };

    /// <summary>
    /// 支持的压缩包扩展名。
    /// </summary>
    public static IReadOnlyList<string> SupportedArchiveTypes { get; } = [".zip", ".rar", ".7z"];

    /// <summary>
    /// 模组设置文件名。
    /// </summary>
    public static string ModConfigFileName { get; } = ".JASM_ModConfig.json";

    /// <summary>
    /// 着色器修复文件夹名。
    /// </summary>
    public static string ShaderFixesFolderName { get; } = "ShaderFixes";

    /// <summary>
    /// 可能包含按键切换配置的 ini 文件名。
    /// </summary>
    public static string[] ScriptIniNames { get; } = ["Script.ini", "merged.ini", "mod.ini"];

    /// <summary>
    /// 3DMigoto 用户 ini 文件名。
    /// </summary>
    public static string UserIniFileName { get; } = "d3dx_user.ini";
}