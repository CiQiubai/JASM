using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService.Models;

namespace JASM.ModManager.Core.Services.GameDiscovery;

/// <summary>
/// 文件系统层面的探测辅助：定位可执行文件、导入器根与模组目录。
/// 所有操作均为只读，并且对可预期的 IO 异常保持沉默。
/// </summary>
public sealed class GameInstallationProbe(IGameDiscoveryEnvironment environment)
{
    /// <summary>单次目录遍历最多访问的目录数，防止误指向磁盘根时长时间扫描。</summary>
    public const int DefaultDirectoryBudget = 2000;

    /// <summary>
    /// 在 <paramref name="directory"/> 下按层序遍历查找任一可执行文件，返回其所在目录。
    /// </summary>
    /// <param name="directory">起始目录。</param>
    /// <param name="executableNames">可执行文件名集合。</param>
    /// <param name="maxDepth">最大子目录层级；0 表示仅检查起始目录。</param>
    /// <param name="directoryBudget">最多访问的目录数。</param>
    /// <returns>找到时返回包含该文件的目录；否则返回 <c>null</c>。</returns>
    public string? FindExecutableDirectory(string directory, IReadOnlyList<string> executableNames,
        int maxDepth, int directoryBudget = DefaultDirectoryBudget)
    {
        if (string.IsNullOrWhiteSpace(directory) || executableNames.Count == 0 || !Directory.Exists(directory))
            return null;

        var names = new HashSet<string>(executableNames, StringComparer.OrdinalIgnoreCase);
        var pending = new Queue<(string Path, int Depth)>();
        pending.Enqueue((directory, 0));
        var visited = 0;

        while (pending.Count > 0 && visited < directoryBudget)
        {
            var (current, depth) = pending.Dequeue();
            visited++;

            if (ContainsAnyFile(current, names))
                return current;

            if (depth >= maxDepth)
                continue;

            foreach (var child in EnumerateSubDirectories(current))
                pending.Enqueue((child, depth + 1));
        }

        return null;
    }

    /// <summary>
    /// 判断目录（不含子目录）中是否存在任一名称为 <paramref name="fileNames"/> 的文件。
    /// </summary>
    public static bool ContainsAnyFile(string directory, IReadOnlyCollection<string> fileNames)
    {
        if (fileNames.Count == 0 || string.IsNullOrWhiteSpace(directory))
            return false;

        try
        {
            if (!Directory.Exists(directory))
                return false;

            foreach (var file in Directory.EnumerateFiles(directory))
            {
                var name = Path.GetFileName(file);
                foreach (var expected in fileNames)
                {
                    if (string.Equals(name, expected, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // 无权限或路径失效的目录视为不包含目标文件。
        }

        return false;
    }

    /// <summary>
    /// 在安装根、其父级/祖父级以及 <c>XXMI Launcher</c> 目录中查找模型导入器根。
    /// </summary>
    /// <param name="installRoot">已确认的游戏安装根；可为 <c>null</c>。</param>
    /// <param name="options">目标游戏的探测配置。</param>
    /// <returns>导入器根目录；未找到时返回 <c>null</c>。</returns>
    public string? FindImporterRoot(string? installRoot, GameDiscoveryOptions options)
    {
        foreach (var candidate in EnumerateImporterCandidates(installRoot, options))
        {
            if (ContainsAnyFile(candidate, options.ImporterExecutableNames))
                return Normalize(candidate);
        }

        return null;
    }

    /// <summary>
    /// 当只找到导入器根时，尝试在其自身及父级附近定位游戏安装根。
    /// </summary>
    /// <param name="importerRoot">已确认的导入器根。</param>
    /// <param name="options">目标游戏的探测配置。</param>
    /// <returns>安装根目录；未找到时返回 <c>null</c>。</returns>
    public string? FindInstallRootFromImporterRoot(string importerRoot, GameDiscoveryOptions options)
    {
        var root = Normalize(importerRoot);
        if (root is null)
            return null;

        var depth = Math.Min(options.ExecutableSearchDepth, 2);

        if (FindExecutableDirectory(root, options.ExecutableNames, 0) is { } sameDirectory)
            return sameDirectory;

        var parent = GetParent(root);
        if (parent is null)
            return null;

        return FindExecutableDirectory(parent, options.ExecutableNames, depth, 500);
    }

    /// <summary>
    /// 返回导入器根下的模组目录；不存在时返回 <c>null</c>。
    /// </summary>
    public static string? FindModsFolder(string? importerRoot, string modsFolderName)
    {
        if (string.IsNullOrWhiteSpace(importerRoot) || string.IsNullOrWhiteSpace(modsFolderName))
            return null;

        try
        {
            var path = Path.Combine(importerRoot, modsFolderName);
            return Directory.Exists(path) ? Normalize(path) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// 规范化路径用于去重比较；无效路径返回 <c>null</c>。
    /// </summary>
    public static string? Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or IOException)
        {
            return null;
        }
    }

    private static string? GetParent(string path)
    {
        try
        {
            return Path.GetDirectoryName(path);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException)
        {
            return null;
        }
    }

    private IEnumerable<string> EnumerateImporterCandidates(string? installRoot, GameDiscoveryOptions options)
    {
        var root = Normalize(installRoot);

        if (root is not null)
        {
            yield return root;

            var parent = GetParent(root);
            if (parent is not null)
            {
                yield return parent;

                foreach (var name in options.ImporterFolderNames)
                    yield return Path.Combine(parent, name);

                var grandParent = GetParent(parent);
                if (grandParent is not null)
                {
                    foreach (var name in options.ImporterFolderNames)
                        yield return Path.Combine(grandParent, name);
                }
            }

            foreach (var name in options.ImporterFolderNames)
                yield return Path.Combine(root, name);
        }

        if (string.IsNullOrWhiteSpace(environment.LocalAppDataDirectory))
            yield break;

        var launcherRoot = Path.Combine(environment.LocalAppDataDirectory, "XXMI Launcher");
        foreach (var name in options.ImporterFolderNames)
            yield return Path.Combine(launcherRoot, name);
    }

    private static List<string> EnumerateSubDirectories(string directory)
    {
        var result = new List<string>();
        string[] children;

        try
        {
            children = [.. Directory.EnumerateDirectories(directory)];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return result;
        }

        foreach (var child in children)
        {
            // 跳过符号链接/联接点，避免遍历环路与跨盘扫描。
            FileAttributes attributes;

            try
            {
                attributes = File.GetAttributes(child);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                continue;
            }

            if ((attributes & FileAttributes.ReparsePoint) == 0)
                result.Add(child);
        }

        return result;
    }
}