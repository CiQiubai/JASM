using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.GamesService.Models;

namespace JASM.ModManager.Core.Services.GameDiscovery.Sources;

/// <summary>
/// 在常见安装目录（程序目录、各固定盘、ProgramData、LocalAppData）中按文件夹名猜测位置。
/// </summary>
public sealed class KnownFolderInstallationSource(IGameDiscoveryEnvironment environment) : IGameInstallationSource
{
    /// <summary>来源权重。</summary>
    public const int Weight = 100;

    private const string LauncherFolderName = "XXMI Launcher";

    /// <inheritdoc />
    public string Name => nameof(KnownFolderInstallationSource);

    /// <inheritdoc />
    public IReadOnlyList<GameInstallationCandidate> GetCandidates(GameDiscoveryOptions options)
    {
        var candidates = new List<GameInstallationCandidate>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var bases = EnumerateBaseDirectories().ToList();

        foreach (var name in options.InstallFolderNames)
        {
            foreach (var directory in bases)
                AddInstall(Path.Combine(directory, name));
        }

        var launcherDirectories = EnumerateLauncherDirectories().ToList();

        foreach (var name in options.ImporterFolderNames)
        {
            foreach (var directory in bases)
                AddImporter(Path.Combine(directory, name));

            foreach (var launcher in launcherDirectories)
                AddImporter(Path.Combine(launcher, name));
        }

        return candidates;

        void AddInstall(string directory)
        {
            var path = GameInstallationProbe.Normalize(directory);
            if (path is null || !Directory.Exists(path) || !seen.Add(path))
                return;

            candidates.Add(new GameInstallationCandidate(path, null, GameDiscoverySource.KnownFolder));
        }

        void AddImporter(string directory)
        {
            var path = GameInstallationProbe.Normalize(directory);
            if (path is null || !Directory.Exists(path) || !seen.Add(path))
                return;

            candidates.Add(new GameInstallationCandidate(null, path, GameDiscoverySource.KnownFolder));
        }
    }

    private IEnumerable<string> EnumerateBaseDirectories()
    {
        foreach (var directory in environment.ProgramFilesDirectories)
        {
            yield return directory;
            yield return Path.Combine(directory, "HoYoPlay", "games");
            yield return Path.Combine(directory, "GRYPHLINK", "games");
        }

        foreach (var drive in environment.DriveRoots)
        {
            yield return drive;
            yield return Path.Combine(drive, "Games");
            yield return Path.Combine(drive, "Program Files");
            yield return Path.Combine(drive, "Program Files (x86)");
            yield return Path.Combine(drive, "SteamLibrary", "steamapps", "common");
            yield return Path.Combine(drive, "HoYoPlay", "games");
            yield return Path.Combine(drive, "Program Files", "HoYoPlay", "games");
            yield return Path.Combine(drive, "GRYPHLINK", "games");
            yield return Path.Combine(drive, "Program Files", "GRYPHLINK", "games");
        }

        if (!string.IsNullOrWhiteSpace(environment.LocalAppDataDirectory))
            yield return environment.LocalAppDataDirectory;

        if (!string.IsNullOrWhiteSpace(environment.ProgramDataDirectory))
            yield return environment.ProgramDataDirectory;
    }

    private IEnumerable<string> EnumerateLauncherDirectories()
    {
        foreach (var directory in EnumerateBaseDirectories())
            yield return Path.Combine(directory, LauncherFolderName);
    }
}