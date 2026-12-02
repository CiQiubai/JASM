namespace GIMI_ModManager.Core.Helpers;

/// <summary>
/// 模组文件夹名辅助方法：处理启用/禁用前缀与名称比较。
/// </summary>
public static class ModFolderHelpers
{
    /// <summary>
    /// 禁用模组使用的标准文件夹名前缀。
    /// </summary>
    public const string DISABLED_PREFIX = "DISABLED_";

    /// <summary>
    /// 兼容旧版本的备用禁用前缀。
    /// </summary>
    public const string ALT_DISABLED_PREFIX = "DISABLED";


    /// <summary>
    /// 去掉文件夹名的禁用前缀；没有前缀时原样返回。
    /// </summary>
    /// <param name="folderName">文件夹名。</param>
    /// <returns>去掉禁用前缀后的名称。</returns>
    public static string GetFolderNameWithoutDisabledPrefix(string folderName)
    {
        if (folderName.StartsWith(DISABLED_PREFIX, StringComparison.CurrentCultureIgnoreCase))
            return folderName.Replace(DISABLED_PREFIX, string.Empty);

        if (folderName.StartsWith(ALT_DISABLED_PREFIX, StringComparison.CurrentCultureIgnoreCase))
            return folderName.Replace(ALT_DISABLED_PREFIX, string.Empty);

        return folderName;
    }

    /// <summary>
    /// 为文件夹名添加禁用前缀。已带标准前缀时原样返回；带备用前缀时替换为标准前缀。
    /// </summary>
    /// <param name="folderName">文件夹名。</param>
    /// <returns>带禁用前缀的名称。</returns>
    public static string GetFolderNameWithDisabledPrefix(string folderName)
    {
        if (folderName.StartsWith(DISABLED_PREFIX, StringComparison.CurrentCultureIgnoreCase))
            return folderName;

        if (folderName.StartsWith(ALT_DISABLED_PREFIX, StringComparison.CurrentCultureIgnoreCase))
            return folderName.Replace(ALT_DISABLED_PREFIX, DISABLED_PREFIX);

        return DISABLED_PREFIX + folderName;
    }

    /// <summary>
    /// 比较两个文件夹名，忽略大小写与禁用前缀。
    /// </summary>
    /// <param name="folderName1">第一个名称。</param>
    /// <param name="folderName2">第二个名称。</param>
    /// <param name="absolutePaths">为 <c>true</c> 时参数被视为绝对路径，只比较末级目录名。</param>
    public static bool FolderNameEquals(string folderName1, string folderName2, bool absolutePaths = false)
    {
        if (absolutePaths)
        {
            folderName1 = new DirectoryInfo(folderName1).Name;
            folderName2 = new DirectoryInfo(folderName2).Name;
        }

        return GetFolderNameWithoutDisabledPrefix(folderName1).Equals(GetFolderNameWithoutDisabledPrefix(folderName2),
            StringComparison.CurrentCultureIgnoreCase);
    }

    /// <summary>
    /// 比较两个绝对路径：忽略大小写与末尾分隔符，且末级文件夹名比较时忽略禁用前缀。
    /// </summary>
    public static bool AbsModFolderCompare(string absPath, string absOtherPath)
    {
        absPath = absPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).ToLower();
        absOtherPath = absOtherPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).ToLower();

        var folderName = new DirectoryInfo(absPath).Name.ToLower();
        var otherFolderName = new DirectoryInfo(absOtherPath).Name.ToLower();


        if (absPath.Replace(folderName, "") != absOtherPath.Replace(otherFolderName, ""))
            return false;

        return FolderNameEquals(folderName, otherFolderName);
    }

    /// <summary>
    /// 判断文件夹名是否带有任一禁用前缀。
    /// </summary>
    /// <param name="folderName">文件夹名或绝对路径。</param>
    /// <param name="absolutePath">为 <c>true</c> 时从绝对路径中取末级目录名。</param>
    public static bool FolderHasDisabledPrefix(string folderName, bool absolutePath = false)
    {
        if (absolutePath)
            folderName = new DirectoryInfo(folderName).Name;

        return folderName.StartsWith(DISABLED_PREFIX, StringComparison.CurrentCultureIgnoreCase) ||
               folderName.StartsWith(ALT_DISABLED_PREFIX, StringComparison.CurrentCultureIgnoreCase);
    }


    /// <summary>
    /// 判断条目名称是否为 JASM 生成的文件（以 <c>.JASM_</c> 开头）。
    /// </summary>
    public static bool IsJASMFileEntry(string entry)
    {
        return entry.StartsWith(".JASM_", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 判断文件系统条目是否为 JASM 生成的文件（以 <c>.JASM_</c> 开头）。
    /// </summary>
    public static bool IsJASMFileEntry(FileSystemInfo entry)
    {
        return entry.Name.StartsWith(".JASM_", StringComparison.OrdinalIgnoreCase);
    }
}