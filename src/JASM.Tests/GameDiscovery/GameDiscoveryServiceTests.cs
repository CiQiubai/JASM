using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.GamesService.Models;
using JASM.ModManager.Core.Services;
using JASM.ModManager.Core.Services.GameDiscovery;
using Microsoft.Extensions.Logging;

namespace JASM.Tests;

/// <summary>
/// 验证探测编排：来源排序、结果合并、去重、来源异常隔离、缺失元数据、取消与并发重入。
/// </summary>
public class GameDiscoveryServiceTests : IDisposable
{
    private const string GameJson = """
                                    {
                                      "GameName": "Genshin Impact",
                                      "GameShortName": "Genshin",
                                      "GameProcessName": "GenshinImpact",
                                      "GameModelImporterName": "3DMigoto Loader",
                                      "GameModelImporterShortName": "GIMI",
                                      "GameModelImporterExeName": [ "3DMigoto Loader.exe" ],
                                      "GameDiscovery": {
                                        "ExecutableNames": [ "GenshinImpact.exe" ],
                                        "InstallFolderNames": [ "Genshin Impact" ],
                                        "ImporterFolderNames": [ "GIMI" ],
                                        "ModsFolderName": "Mods",
                                        "ExecutableSearchDepth": 4,
                                        "UninstallDisplayNamePatterns": [ "Genshin Impact" ]
                                      }
                                    }
                                    """;

    private readonly TempDirectory _temp = new();
    private readonly MockLoggerFactory _loggerFactory = new();

    public void Dispose() => _temp.Dispose();

    /// <summary>
    /// 来源权重高的候选应胜出（注册表高于常见目录）。
    /// </summary>
    [Fact]
    public async Task DiscoverGameAsync_PrefersHigherWeightSource()
    {
        var knownFolderRoot = CreateGameInstall("Known");
        var registryRoot = CreateGameInstall("Registry");

        var result = await CreateService(
                new FakeInstallationSource("Known", _ =>
                    [new GameInstallationCandidate(knownFolderRoot, null, GameDiscoverySource.KnownFolder)]),
                new FakeInstallationSource("Registry", _ =>
                    [new GameInstallationCandidate(registryRoot, null, GameDiscoverySource.Registry)]))
            .DiscoverGameAsync(SupportedGames.Genshin, cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.Equal(registryRoot, result.InstallPath);
        Assert.Equal(GameDiscoverySource.Registry, result.Source);
        Assert.True(result.IsGameInstalled);
    }

    /// <summary>
    /// 已保存的导入器根优先级最高，且只有导入器时也能返回结果。
    /// </summary>
    [Fact]
    public async Task DiscoverGameAsync_PrefersConfiguredImporterRoot()
    {
        var importerRoot = _temp.CreateDirectory("Configured", "GIMI");
        _temp.CreateFile(Path.Combine("Configured", "GIMI", "3DMigoto Loader.exe"));

        var result = await CreateService().DiscoverGameAsync(SupportedGames.Genshin, importerRoot,
            TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.Equal(importerRoot, result.ImporterRootPath);
        Assert.Equal(GameDiscoverySource.ConfiguredPath, result.Source);
        Assert.True(result.HasImporter);
        Assert.False(result.IsGameInstalled);
    }

    /// <summary>
    /// 安装根与导入器根来自不同候选时应合并为一条结果，并带出模组目录。
    /// </summary>
    [Fact]
    public async Task DiscoverGameAsync_MergesInstallAndImporterCandidates()
    {
        var installRoot = CreateGameInstall("Games");
        var importerRoot = _temp.CreateDirectory("Games", "GIMI");
        _temp.CreateFile(Path.Combine("Games", "GIMI", "3DMigoto Loader.exe"));
        var modsFolder = _temp.CreateDirectory("Games", "GIMI", "Mods");

        var result = await CreateService(new FakeInstallationSource("Both", _ =>
            [
                new GameInstallationCandidate(installRoot, null, GameDiscoverySource.KnownFolder),
                new GameInstallationCandidate(null, importerRoot, GameDiscoverySource.LauncherLibrary)
            ])).DiscoverGameAsync(SupportedGames.Genshin, cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.Equal(installRoot, result.InstallPath);
        Assert.Equal(importerRoot, result.ImporterRootPath);
        Assert.Equal(modsFolder, result.ModsFolderPath);
    }

    /// <summary>
    /// 同一位置的重复候选只应保留一条结果。
    /// </summary>
    [Fact]
    public async Task DiscoverGameAsync_DeduplicatesSameLocation()
    {
        var installRoot = CreateGameInstall("Duplicate");

        var result = await CreateService(
                new FakeInstallationSource("First", _ =>
                    [new GameInstallationCandidate(installRoot, null, GameDiscoverySource.KnownFolder)]),
                new FakeInstallationSource("Second", _ =>
                    [new GameInstallationCandidate(installRoot, null, GameDiscoverySource.Registry)]))
            .DiscoverGameAsync(SupportedGames.Genshin, cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.Equal(installRoot, result.InstallPath);
        // 去重后保留得分更高的来源
        Assert.Equal(GameDiscoverySource.Registry, result.Source);
    }

    /// <summary>
    /// 单个来源抛出异常不应影响其它来源，并需记录警告。
    /// </summary>
    [Fact]
    public async Task DiscoverGameAsync_IsolatesFailingSource()
    {
        var installRoot = CreateGameInstall("Working");

        var result = await CreateService(
                FakeInstallationSource.Throwing("Broken"),
                new FakeInstallationSource("Working", _ =>
                    [new GameInstallationCandidate(installRoot, null, GameDiscoverySource.KnownFolder)]))
            .DiscoverGameAsync(SupportedGames.Genshin, cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.Equal(installRoot, result.InstallPath);
        Assert.Contains(_loggerFactory.LogEntries,
            entry => entry.Level == LogLevel.Warning && entry.Message.Contains("Broken"));
    }

    /// <summary>
    /// 游戏缺少 <c>game.json</c> 时返回 <c>null</c>，并记录警告。
    /// </summary>
    [Fact]
    public async Task DiscoverGameAsync_ReturnsNull_WhenGameMetadataMissing()
    {
        var result = await CreateService().DiscoverGameAsync(SupportedGames.WuWa,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result);
        Assert.Contains(_loggerFactory.LogEntries,
            entry => entry.Level == LogLevel.Warning && entry.Message.Contains(nameof(SupportedGames.WuWa)));
    }

    /// <summary>
    /// 已取消的令牌应安静地返回 <c>null</c>。
    /// </summary>
    [Fact]
    public async Task DiscoverGameAsync_ReturnsNull_WhenCancelled()
    {
        CreateGameInstall("Cancelled");

        var result = await CreateService().DiscoverGameAsync(SupportedGames.Genshin,
            cancellationToken: new CancellationToken(canceled: true));

        Assert.Null(result);
    }

    /// <summary>
    /// 并发调用应被串行化且都返回结果。
    /// </summary>
    [Fact]
    public async Task DiscoverGameAsync_SupportsConcurrentCalls()
    {
        var installRoot = CreateGameInstall("Concurrent");
        var service = CreateService(new FakeInstallationSource("Known", _ =>
            [new GameInstallationCandidate(installRoot, null, GameDiscoverySource.KnownFolder)]));

        var results = await Task.WhenAll(
            service.DiscoverGameAsync(SupportedGames.Genshin, cancellationToken: TestContext.Current.CancellationToken),
            service.DiscoverGameAsync(SupportedGames.Genshin, cancellationToken: TestContext.Current.CancellationToken));

        Assert.All(results, result => Assert.Equal(installRoot, result?.InstallPath ?? "<missing>"));
    }

    /// <summary>
    /// 全量探测只返回找到的游戏。
    /// </summary>
    [Fact]
    public async Task DiscoverAsync_ReturnsOnlyDetectedGames()
    {
        var installRoot = CreateGameInstall("All");

        var results = await CreateService(new FakeInstallationSource("Known", _ =>
                [new GameInstallationCandidate(installRoot, null, GameDiscoverySource.KnownFolder)]))
            .DiscoverAsync(TestContext.Current.CancellationToken);

        var result = Assert.Single(results);
        Assert.Equal(SupportedGames.Genshin, result.Game);
        Assert.Equal(installRoot, result.InstallPath);
    }

    /// <summary>
    /// 既没有可执行文件也没有导入器的候选应被丢弃。
    /// </summary>
    [Fact]
    public async Task DiscoverGameAsync_IgnoresCandidatesWithoutExecutable()
    {
        var emptyRoot = _temp.CreateDirectory("Empty", "Genshin Impact");

        var result = await CreateService(new FakeInstallationSource("Empty", _ =>
                [new GameInstallationCandidate(emptyRoot, null, GameDiscoverySource.KnownFolder)]))
            .DiscoverGameAsync(SupportedGames.Genshin, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result);
    }

    private string CreateGameInstall(params string[] segments)
    {
        var directory = _temp.CreateDirectory([.. segments, "Genshin Impact"]);
        _temp.CreateFile(Path.Combine([.. segments, "Genshin Impact", "GenshinImpact.exe"]));
        return directory;
    }

    private GameDiscoveryService CreateService(params FakeInstallationSource[] sources)
    {
        var assetsDirectory = _temp.CreateDirectory("Assets", "Games", nameof(SupportedGames.Genshin));
        File.WriteAllText(Path.Combine(assetsDirectory, "game.json"), GameJson);

        var pathProvider = new AppPathProvider(_temp.Root, _temp.CreateDirectory("tmp"));
        var gameService = new GameService(new MockLocalizer(), _loggerFactory, pathProvider);
        var probe = new GameInstallationProbe(new FakeGameDiscoveryEnvironment());

        return new GameDiscoveryService(gameService, sources, probe,
            new MockLogger<GameDiscoveryService>(_loggerFactory));
    }
}