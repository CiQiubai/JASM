namespace GIMI_ModManager.Core.Helpers;

public static class Constants
{
    public static IReadOnlyCollection<string> SupportedImageExtensions { get; } = new[]
        { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff", ".ico", ".svg", ".webp", ".bitmap" };

    public static IReadOnlyList<string> SupportedArchiveTypes { get; } = [".zip", ".rar", ".7z"];

    public static string ModConfigFileName { get; } = ".JASM_ModConfig.json";
    public static string ShaderFixesFolderName { get; } = "ShaderFixes";
    public static string[] ScriptIniNames { get; } = ["Script.ini", "merged.ini", "mod.ini"];
    public static string UserIniFileName { get; } = "d3dx_user.ini";
}