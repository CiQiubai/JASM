using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.GamesService.Models;
using JASM.ModManager.Core.Services.GameDiscovery.Sources;
using Microsoft.Extensions.Logging;

namespace JASM.ModManager.Core.Services.GameDiscovery;

/// <summary>
/// 编排各探测来源：并行调度、校验、去重、打分，并为每个游戏产出唯一结果。
/// </summary>
public sealed class GameDiscoveryService : IGameDiscoveryService
{
    /// <summary>整体探测的超时时间。</summary>
    public static TimeSpan DiscoveryTimeout { get; } = TimeSpan.FromSeconds(20);

    private const int ImporterBonus = 50;
    private const int ModsBonus = 25;

    private readonly IGameService _gameService;
    private readonly IGameInstallationSource[] _sources;
    private readonly GameInstallationProbe _probe;
    private readonly ILogger<GameDiscoveryService> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    /// 创建游戏探测服务。
    /// </summary>
    /// <param name="gameService">用于读取各游戏元数据的服务。</param>
    /// <param name="sources">除"已配置路径"外的探测来源。</param>
    /// <param name="probe">文件系统探测辅助。</param>
    /// <param name="logger">日志。</param>
    public GameDiscoveryService(
        IGameService gameService,
        IEnumerable<IGameInstallationSource> sources,
        GameInstallationProbe probe,
        ILogger<GameDiscoveryService> logger)
    {
        _gameService = gameService;
        _sources = [.. sources];
        _probe = probe;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GameDiscoveryResult>> DiscoverAsync(CancellationToken cancellationToken = default)
    {
        var tasks = Enum.GetValues<SupportedGames>()
            .Select(game => DiscoverGameAsync(game, null, cancellationToken))
            .ToArray();

        var results = await Task.WhenAll(tasks);

        return [.. results.Where(result => result is not null).Select(result => result!)];
    }

    /// <inheritdoc />
    public async Task<GameDiscoveryResult?> DiscoverGameAsync(SupportedGames game,
        string? configuredImporterRoot = null, CancellationToken cancellationToken = default)
    {
        try
        {
            await _gate.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return null;
        }

        try
        {
            var gameInfo = await _gameService.GetGameInfoAsync(game);

            if (gameInfo is null)
            {
                _logger.LogWarning("Skipping discovery for {Game}: game info unavailable", game);
                return null;
            }

            using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutSource.CancelAfter(DiscoveryTimeout);

            return await Task.Run(
                () => DiscoverBest(gameInfo.GameDiscovery, configuredImporterRoot, timeoutSource.Token),
                timeoutSource.Token);
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Discovery for {Game} was cancelled or timed out", game);
            return null;
        }
        finally
        {
            _gate.Release();
        }
    }

    private GameDiscoveryResult? DiscoverBest(GameDiscoveryOptions options, string? configuredImporterRoot,
        CancellationToken cancellationToken)
    {
        var candidates = new List<GameInstallationCandidate>();
        var configured = new ConfiguredPathInstallationSource(configuredImporterRoot);

        foreach (var source in new IGameInstallationSource[] { configured }.Concat(_sources))
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                candidates.AddRange(source.GetCandidates(options));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // 单个来源失败不影响其它来源
                _logger.LogWarning(ex, "Discovery source {Source} failed for {Game}", source.Name, options.Game);
            }
        }

        var results = new List<GameDiscoveryResult>();

        foreach (var candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var result = Evaluate(candidate, options);
                if (result is not null)
                    results.Add(result);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                           or System.Security.SecurityException)
            {
                _logger.LogDebug(ex, "Skipped candidate {InstallRoot} / {ImporterRoot} for {Game}",
                    candidate.InstallRoot, candidate.ImporterRoot, options.Game);
            }
        }

        var distinct = Deduplicate(results);

        if (distinct.Count == 0)
            return null;

        var best = distinct[0];
        var installPath = best.InstallPath ?? distinct.FirstOrDefault(r => r.InstallPath is not null)?.InstallPath;
        var importerRoot = best.ImporterRootPath ?? distinct.FirstOrDefault(r => r.ImporterRootPath is not null)?.ImporterRootPath;

        // 合并后的导入器根可能与最佳候选不同，需重新定位模组目录
        var modsFolder = string.Equals(importerRoot, best.ImporterRootPath, StringComparison.OrdinalIgnoreCase)
            ? best.ModsFolderPath
            : GameInstallationProbe.FindModsFolder(importerRoot, options.ModsFolderName);

        return best with
        {
            InstallPath = installPath,
            ImporterRootPath = importerRoot,
            ModsFolderPath = modsFolder
        };
    }

    private GameDiscoveryResult? Evaluate(GameInstallationCandidate candidate, GameDiscoveryOptions options)
    {
        var installPath = candidate.InstallRoot is null
            ? null
            : _probe.FindExecutableDirectory(candidate.InstallRoot, options.ExecutableNames,
                options.ExecutableSearchDepth);

        var importerRoot = candidate.ImporterRoot is not null &&
                           GameInstallationProbe.ContainsAnyFile(candidate.ImporterRoot, options.ImporterExecutableNames)
            ? GameInstallationProbe.Normalize(candidate.ImporterRoot)
            : null;

        if (installPath is null && importerRoot is null)
            return null;

        importerRoot ??= _probe.FindImporterRoot(installPath, options);

        if (installPath is null && importerRoot is not null)
            installPath = _probe.FindInstallRootFromImporterRoot(importerRoot, options);

        if (installPath is null && importerRoot is null)
            return null;

        var modsFolder = GameInstallationProbe.FindModsFolder(importerRoot, options.ModsFolderName);
        var score = GetWeight(candidate.Source)
                    + (importerRoot is null ? 0 : ImporterBonus)
                    + (modsFolder is null ? 0 : ModsBonus)
                    - GetDepth(installPath ?? importerRoot!);

        return new GameDiscoveryResult(options.Game, installPath, importerRoot, modsFolder,
            candidate.Source, score);
    }

    private static List<GameDiscoveryResult> Deduplicate(List<GameDiscoveryResult> results)
    {
        var byKey = new Dictionary<string, GameDiscoveryResult>(StringComparer.OrdinalIgnoreCase);

        foreach (var result in results)
        {
            var key = (result.InstallPath ?? "") + "|" + (result.ImporterRootPath ?? "");

            if (!byKey.TryGetValue(key, out var existing) || IsBetter(result, existing))
                byKey[key] = result;
        }

        return [.. byKey.Values
            .OrderByDescending(result => result.Score)
            .ThenBy(result => result.InstallPath?.Length ?? int.MaxValue)
            .ThenBy(result => result.InstallPath, StringComparer.Ordinal)];
    }

    private static bool IsBetter(GameDiscoveryResult candidate, GameDiscoveryResult existing)
    {
        if (candidate.Score != existing.Score)
            return candidate.Score > existing.Score;

        var candidateLength = candidate.InstallPath?.Length ?? int.MaxValue;
        var existingLength = existing.InstallPath?.Length ?? int.MaxValue;

        if (candidateLength != existingLength)
            return candidateLength < existingLength;

        return string.CompareOrdinal(candidate.InstallPath, existing.InstallPath) < 0;
    }

    private static int GetWeight(GameDiscoverySource source) => source switch
    {
        GameDiscoverySource.ConfiguredPath => ConfiguredPathInstallationSource.Weight,
        GameDiscoverySource.Registry => RegistryInstallationSource.Weight,
        GameDiscoverySource.LauncherConfig => LauncherConfigInstallationSource.Weight,
        GameDiscoverySource.LauncherLibrary => LauncherLibraryInstallationSource.Weight,
        _ => KnownFolderInstallationSource.Weight
    };

    private static int GetDepth(string path) => path.Count(character => character == '\\');
}