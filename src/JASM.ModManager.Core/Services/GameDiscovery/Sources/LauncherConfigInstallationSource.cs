using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.GamesService.Models;

namespace JASM.ModManager.Core.Services.GameDiscovery.Sources;

/// <summary>
/// 读取启动器自身记录的安装信息：HoYoPlay 的 <c>gamedata.dat</c> 与 Kuro 的 <c>kr_starter_game.json</c>。
/// 这些文件在游戏被移动或卸载后仍可能残留，因此结果同样要经过可执行文件校验。
/// </summary>
public sealed class LauncherConfigInstallationSource(IGameDiscoveryEnvironment environment) : IGameInstallationSource
{
    /// <summary>来源权重。</summary>
    public const int Weight = 280;

    private const int MaxSearchDepth = 4;
    private const int DirectoryBudget = 500;

    private static readonly LauncherConfigFile[] _configFiles =
    [
        new(@"Cognosphere\HYP", "gamedata.dat", ["installPath", "persistentInstallPath"]),
        new("KRLauncher", "kr_starter_game.json", ["path", "gamePath"])
    ];

    /// <inheritdoc />
    public string Name => nameof(LauncherConfigInstallationSource);

    /// <inheritdoc />
    public IReadOnlyList<GameInstallationCandidate> GetCandidates(GameDiscoveryOptions options)
    {
        var candidates = new List<GameInstallationCandidate>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var config in _configFiles)
        {
            foreach (var file in EnumerateConfigFiles(config))
            {
                string content;

                try
                {
                    content = File.ReadAllText(file);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    continue;
                }

                foreach (var path in LauncherConfigParser.ExtractInstallPaths(content,
                             config.InstallPathPropertyNames))
                    Add(path);
            }
        }

        return candidates;

        void Add(string directory)
        {
            var path = GameInstallationProbe.Normalize(directory);
            if (path is null || !Directory.Exists(path) || !seen.Add(path))
                return;

            candidates.Add(new GameInstallationCandidate(path, null, GameDiscoverySource.LauncherConfig));
        }
    }

    private List<string> EnumerateConfigFiles(LauncherConfigFile config)
    {
        var files = new List<string>();

        if (string.IsNullOrWhiteSpace(environment.RoamingAppDataDirectory))
            return files;

        var root = Path.Combine(environment.RoamingAppDataDirectory, config.RelativeDirectory);

        if (!Directory.Exists(root))
            return files;

        var pending = new Queue<(string Path, int Depth)>();
        pending.Enqueue((root, 0));
        var visited = 0;

        while (pending.Count > 0 && visited < DirectoryBudget)
        {
            var (current, depth) = pending.Dequeue();
            visited++;

            try
            {
                files.AddRange(Directory.EnumerateFiles(current, config.FileName));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // 单个目录不可读时跳过
            }

            if (depth >= MaxSearchDepth)
                continue;

            string[] children;

            try
            {
                children = [.. Directory.EnumerateDirectories(current)];
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                continue;
            }

            foreach (var child in children)
            {
                if (!IsReparsePoint(child))
                    pending.Enqueue((child, depth + 1));
            }
        }

        return files;
    }

    private static bool IsReparsePoint(string directory)
    {
        try
        {
            return (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return true;
        }
    }

    /// <summary>
    /// 启动器安装信息文件的位置与路径属性名。
    /// </summary>
    /// <param name="RelativeDirectory">相对 <c>%APPDATA%</c> 的目录。</param>
    /// <param name="FileName">文件名。</param>
    /// <param name="InstallPathPropertyNames">可能保存安装路径的 JSON 属性名。</param>
    private sealed record LauncherConfigFile(string RelativeDirectory, string FileName,
        IReadOnlyList<string> InstallPathPropertyNames);
}