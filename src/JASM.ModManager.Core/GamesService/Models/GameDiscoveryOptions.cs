using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService.JsonModels;

namespace JASM.ModManager.Core.GamesService.Models;

/// <summary>
/// 已应用默认值的游戏探测配置，来源于 <c>game.json</c> 的可选 <c>GameDiscovery</c> 节点。
/// </summary>
public sealed record GameDiscoveryOptions(
    SupportedGames Game,
    IReadOnlyList<string> ExecutableNames,
    IReadOnlyList<string> InstallFolderNames,
    IReadOnlyList<string> ImporterFolderNames,
    IReadOnlyList<string> ImporterExecutableNames,
    string ModsFolderName,
    int ExecutableSearchDepth,
    IReadOnlyList<string> UninstallDisplayNamePatterns,
    IReadOnlyList<RegistryValueLookup> RegistryValues,
    IReadOnlyList<int> SteamAppIds)
{
    /// <summary>可执行文件查找深度的默认值。</summary>
    public const int DefaultExecutableSearchDepth = 4;

    /// <summary>模组目录名的默认值。</summary>
    public const string DefaultModsFolderName = "Mods";

    /// <summary>
    /// 依据游戏元数据与可选的 <c>GameDiscovery</c> 节点构建配置；缺省字段使用推导出的默认值。
    /// </summary>
    internal static GameDiscoveryOptions Create(SupportedGames game, JsonGame jsonGame)
    {
        var discovery = jsonGame.GameDiscovery;

        var defaultExecutableNames = string.IsNullOrWhiteSpace(jsonGame.GameProcessName)
            ? Array.Empty<string>()
            : [jsonGame.GameProcessName.Trim() + ".exe"];

        return new GameDiscoveryOptions(
            game,
            Normalize(discovery?.ExecutableNames, defaultExecutableNames),
            Normalize(discovery?.InstallFolderNames, Compact(jsonGame.GameName, jsonGame.GameShortName)),
            Normalize(discovery?.ImporterFolderNames,
                Compact(jsonGame.GameModelImporterShortName, jsonGame.GameModelImporterName)),
            (jsonGame.GameModelImporterExeName ?? [])
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Select(name => name.Trim())
                .ToArray(),
            string.IsNullOrWhiteSpace(discovery?.ModsFolderName)
                ? DefaultModsFolderName
                : discovery!.ModsFolderName!.Trim(),
            Math.Clamp(discovery?.ExecutableSearchDepth ?? DefaultExecutableSearchDepth, 1, 12),
            Normalize(discovery?.UninstallDisplayNamePatterns, Compact(jsonGame.GameName, jsonGame.GameShortName)),
            ParseRegistryValues(discovery?.RegistryValues),
            ParseSteamAppIds(discovery?.SteamAppIds));
    }

    // 显式配置优先；未配置或配置为空时回退到默认值。
    private static IReadOnlyList<string> Normalize(string[]? configured, IReadOnlyList<string> fallback)
    {
        var values = (configured ?? [])
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim())
            .ToArray();

        return values.Length > 0 ? values : fallback;
    }

    private static IReadOnlyList<string> Compact(params string?[] values) =>
        values.Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    private static IReadOnlyList<RegistryValueLookup> ParseRegistryValues(JsonRegistryValueLookup[]? lookups)
    {
        if (lookups is null || lookups.Length == 0)
            return [];

        var result = new List<RegistryValueLookup>(lookups.Length);

        foreach (var lookup in lookups)
        {
            if (string.IsNullOrWhiteSpace(lookup.Key) || !TryParseRoot(lookup.Hive, out var root))
                continue;

            result.Add(new RegistryValueLookup(root, lookup.Key.Trim(),
                string.IsNullOrWhiteSpace(lookup.Value) ? null : lookup.Value.Trim()));
        }

        return result;
    }

    private static IReadOnlyList<int> ParseSteamAppIds(int[]? appIds) =>
        appIds is null ? [] : [.. appIds.Where(appId => appId > 0).Distinct()];

    private static bool TryParseRoot(string? hive, out RegistryRoot root)
    {
        switch (hive?.Trim().ToUpperInvariant())
        {
            case "HKCU":
            case "HKEY_CURRENT_USER":
                root = RegistryRoot.CurrentUser;
                return true;
            case "HKLM":
            case "HKEY_LOCAL_MACHINE":
                root = RegistryRoot.LocalMachine;
                return true;
            default:
                root = default;
                return false;
        }
    }
}

/// <summary>
/// 单个显式注册表键值声明。
/// </summary>
/// <param name="Root">注册表根。</param>
/// <param name="KeyPath">键路径。</param>
/// <param name="ValueName">值名；<c>null</c> 表示默认值。</param>
public sealed record RegistryValueLookup(RegistryRoot Root, string KeyPath, string? ValueName);