using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.GamesService.Models;

namespace JASM.ModManager.Core.Services.GameDiscovery.Sources;

/// <summary>
/// 通过 Steam 库配置与 Epic 清单定位安装目录。
/// </summary>
public sealed class LauncherLibraryInstallationSource(
    IRegistryReader registryReader,
    IGameDiscoveryEnvironment environment) : IGameInstallationSource
{
    /// <summary>来源权重。</summary>
    public const int Weight = 250;

    private const string EpicManifestRelativePath = @"Epic\EpicGamesLauncher\Data\Manifests";

    /// <inheritdoc />
    public string Name => nameof(LauncherLibraryInstallationSource);

    /// <inheritdoc />
    public IReadOnlyList<GameInstallationCandidate> GetCandidates(GameDiscoveryOptions options)
    {
        var candidates = new List<GameInstallationCandidate>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var library in EnumerateSteamLibraries())
        {
            foreach (var appId in options.SteamAppIds)
            {
                if (FindSteamInstallDirectory(library, appId) is { } installDirectory)
                    Add(Path.Combine(library, "steamapps", "common", installDirectory));
            }

            foreach (var name in options.InstallFolderNames)
                Add(Path.Combine(library, "steamapps", "common", name));
        }

        foreach (var manifest in EnumerateEpicManifests())
        {
            if (manifest.InstallLocation is null || !MatchesEpicManifest(manifest, options))
                continue;

            Add(manifest.InstallLocation);
        }

        return candidates;

        void Add(string directory)
        {
            var path = GameInstallationProbe.Normalize(directory);
            if (path is null || !Directory.Exists(path) || !seen.Add(path))
                return;

            candidates.Add(new GameInstallationCandidate(path, null, GameDiscoverySource.LauncherLibrary));
        }
    }

    private IEnumerable<string> EnumerateSteamLibraries()
    {
        foreach (var steamRoot in EnumerateSteamRoots())
        {
            yield return steamRoot;

            var libraryFile = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
            string content;

            try
            {
                if (!File.Exists(libraryFile))
                    continue;

                content = File.ReadAllText(libraryFile);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var library in SteamLibraryVdfParser.ParseLibraryPaths(content))
            {
                var path = GameInstallationProbe.Normalize(library);
                if (path is not null)
                    yield return path;
            }
        }
    }

    /// <summary>
    /// 读取 <c>appmanifest_&lt;appId&gt;.acf</c> 的 <c>installdir</c>；缺失或不可读时返回 <c>null</c>。
    /// </summary>
    private static string? FindSteamInstallDirectory(string library, int appId)
    {
        var manifest = Path.Combine(library, "steamapps", $"appmanifest_{appId}.acf");

        try
        {
            return File.Exists(manifest) ? SteamLibraryVdfParser.ParseInstallDirectory(File.ReadAllText(manifest)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private IEnumerable<string> EnumerateSteamRoots()
    {
        var lookups = new (RegistryRoot Root, string KeyPath, string ValueName)[]
        {
            (RegistryRoot.CurrentUser, @"Software\Valve\Steam", "SteamPath"),
            (RegistryRoot.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
            (RegistryRoot.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath")
        };

        foreach (var (root, keyPath, valueName) in lookups)
        {
            var value = registryReader.GetValue(root, keyPath, valueName);
            var path = GameInstallationProbe.Normalize(value?.Replace('/', '\\'));

            if (path is not null && Directory.Exists(path))
                yield return path;
        }
    }

    private IEnumerable<EpicManifestEntry> EnumerateEpicManifests()
    {
        if (string.IsNullOrWhiteSpace(environment.ProgramDataDirectory))
            yield break;

        var directory = Path.Combine(environment.ProgramDataDirectory, EpicManifestRelativePath);
        string[] files;

        try
        {
            if (!Directory.Exists(directory))
                yield break;

            files = [.. Directory.EnumerateFiles(directory, "*.item")];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            yield break;
        }

        foreach (var file in files)
        {
            EpicManifestEntry? entry = null;

            try
            {
                entry = EpicManifestParser.Parse(File.ReadAllText(file));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 单个清单不可读时跳过
            }

            if (entry is not null)
                yield return entry;
        }
    }

    private static bool MatchesEpicManifest(EpicManifestEntry manifest, GameDiscoveryOptions options)
    {
        var folderName = GameInstallationProbe.Normalize(manifest.InstallLocation) is { } normalized
            ? Path.GetFileName(normalized)
            : null;

        if (folderName is not null &&
            options.InstallFolderNames.Contains(folderName, StringComparer.OrdinalIgnoreCase))
            return true;

        if (string.IsNullOrWhiteSpace(manifest.DisplayName))
            return false;

        foreach (var pattern in options.UninstallDisplayNamePatterns)
        {
            if (manifest.DisplayName.Contains(pattern, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
}