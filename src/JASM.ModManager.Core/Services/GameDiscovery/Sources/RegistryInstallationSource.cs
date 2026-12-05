using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.GamesService.Models;

namespace JASM.ModManager.Core.Services.GameDiscovery.Sources;

/// <summary>
/// 通过卸载项与显式注册表键值定位安装目录。
/// </summary>
public sealed class RegistryInstallationSource(IRegistryReader registryReader) : IGameInstallationSource
{
    /// <summary>来源权重。</summary>
    public const int Weight = 300;

    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
    private const string UninstallKeyWow = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall";

    private static readonly (RegistryRoot Root, string KeyPath, RegistryViewKind View)[] _uninstallLocations =
    [
        (RegistryRoot.LocalMachine, UninstallKey, RegistryViewKind.Registry64),
        (RegistryRoot.LocalMachine, UninstallKeyWow, RegistryViewKind.Registry64),
        (RegistryRoot.LocalMachine, UninstallKey, RegistryViewKind.Registry32),
        (RegistryRoot.CurrentUser, UninstallKey, RegistryViewKind.Registry64),
        (RegistryRoot.CurrentUser, UninstallKeyWow, RegistryViewKind.Registry64),
        (RegistryRoot.CurrentUser, UninstallKey, RegistryViewKind.Registry32)
    ];

    /// <inheritdoc />
    public string Name => nameof(RegistryInstallationSource);

    /// <inheritdoc />
    public IReadOnlyList<GameInstallationCandidate> GetCandidates(GameDiscoveryOptions options)
    {
        var candidates = new List<GameInstallationCandidate>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (root, keyPath, view) in _uninstallLocations)
        {
            foreach (var subKeyName in registryReader.EnumerateSubKeyNames(root, keyPath, view))
            {
                var subKeyPath = keyPath + "\\" + subKeyName;
                var displayName = registryReader.GetValue(root, subKeyPath, "DisplayName", view);

                if (!MatchesDisplayName(displayName, options.UninstallDisplayNamePatterns))
                    continue;

                var installLocation = ToDirectory(registryReader.GetValue(root, subKeyPath, "InstallLocation", view));
                if (installLocation is not null)
                {
                    Add(installLocation);
                    continue;
                }

                // InstallLocation 缺失时回退到 DisplayIcon 反推目录
                Add(ToDirectory(registryReader.GetValue(root, subKeyPath, "DisplayIcon", view)));
            }
        }

        foreach (var lookup in options.RegistryValues)
            Add(ToDirectory(registryReader.GetValue(lookup.Root, lookup.KeyPath, lookup.ValueName)));

        return candidates;

        void Add(string? path)
        {
            if (path is null)
                return;

            if (!seen.Add(path))
                return;

            candidates.Add(new GameInstallationCandidate(path, null, GameDiscoverySource.Registry));
        }
    }

    /// <summary>
    /// 把注册表值转换为目录：剥离引号、<c>,0</c> 图标索引与可执行文件名。
    /// </summary>
    /// <param name="value">注册表原始值。</param>
    /// <returns>目录路径；无法解析时返回 <c>null</c>。</returns>
    public static string? ToDirectory(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var path = value.Trim();

        // 先剥离图标索引（",0"），再剥离引号，否则尾部引号会残留
        var commaIndex = path.LastIndexOf(',');
        if (commaIndex > 2 && int.TryParse(path[(commaIndex + 1)..].Trim(), out _))
            path = path[..commaIndex].Trim();

        path = path.Trim('"').Trim();

        if (path.Length == 0)
            return null;

        if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            path = Path.GetDirectoryName(path) ?? path;

        return GameInstallationProbe.Normalize(path);
    }

    private static bool MatchesDisplayName(string? displayName, IReadOnlyList<string> patterns)
    {
        if (string.IsNullOrWhiteSpace(displayName))
            return false;

        foreach (var pattern in patterns)
        {
            if (displayName.Contains(pattern, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
}