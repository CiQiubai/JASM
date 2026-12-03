using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Engines;
using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.Services;
using Microsoft.Extensions.Logging;

namespace JASM.Benchmark;

/// <summary>
/// 基准测试：每次迭代重建服务后，测量 <see cref="SkinManagerService"/> 启动（初始化）的耗时。
/// </summary>
[SimpleJob(RunStrategy.ColdStart, iterationCount: 100)]
[GcServer(false)]
public class SkinManagerService_Benchmarks
{
    private DirectoryInfo _tmpFolder = null!;
    private ISkinManagerService _skinManagerService = null!;
    private string _assetDir = Helpers.GetGamesFolder("Genshin").FullName;


    /// <summary>
    /// 创建本次基准测试使用的临时目录，并输出相关路径。
    /// </summary>
    [GlobalSetup]
    public void SetupFolders()
    {
        _tmpFolder = Helpers.GetTmpFolder();


        Console.WriteLine("AssetDir: " + _assetDir);
        Console.WriteLine("ActiveModsFolderPath: " + Values.ActiveModsFolderPath);
        Console.WriteLine("ThreeMigotoRootfolder: " + Values.ThreeMigotoRootfolder);
        Console.WriteLine("TmpFolder: " + _tmpFolder.FullName);
    }

    /// <summary>
    /// 每次迭代前构建全新的游戏服务、爬虫服务与 SkinManagerService，避免复用状态。
    /// </summary>
    [IterationSetup]
    public void Setup()
    {
        var loggerFactory = new MockLoggerFactory();
        var gameService = new GameService(new MockLocalizer(), loggerFactory);

        gameService.InitializeAsync(new InitializationOptions
        {
            AssetsDirectory = _assetDir,
            LocalSettingsDirectory = _tmpFolder.FullName
        }).GetAwaiter().GetResult();

        var crawlerService = new ModCrawlerService(gameService, loggerFactory.CreateLogger<ModCrawlerService>());

        _skinManagerService = new SkinManagerService(gameService, crawlerService, loggerFactory);
    }


    //[Benchmark(Baseline = true)]
    //public async Task BaseInitializeAsync()
    //{
    //    await _skinManagerService.InitializeAsync(Values.ActiveModsFolderPath, null, Values.ThreeMigotoRootfolder, true).ConfigureAwait(false);
    //}

    /// <summary>
    /// 基准方法：以冷启动方式初始化 SkinManagerService。
    /// </summary>
    [Benchmark]
    public async Task InitializeAsync()
    {
        await _skinManagerService.InitializeAsync(Values.ActiveModsFolderPath, null, Values.ThreeMigotoRootfolder).ConfigureAwait(false);
    }

    /// <summary>
    /// 每次迭代结束后删除临时目录。
    /// </summary>
    [IterationCleanup]
    public void Cleanup()
    {
        _tmpFolder.Delete(true);
    }
}

/// <summary>
/// 基准测试的另一种实现：把服务的创建也纳入测量范围，以反映完整的启动开销。
/// </summary>
[SimpleJob(RunStrategy.ColdStart, iterationCount: 10, invocationCount: 10)]
[GcServer(false)]
public class SkinManagerService_Benchmarks_Alternative
{
    private DirectoryInfo _tmpFolder = null!;
    private ISkinManagerService _skinManagerService = null!;
    private string _assetDir = Helpers.GetGamesFolder("Genshin").FullName;

    private GameService _gameService = null!;
    private ModCrawlerService _crawlerService = null!;
    private readonly MockLoggerFactory _loggerFactory = new();


    /// <summary>
    /// 创建本次基准测试使用的临时目录，并输出相关路径。
    /// </summary>
    [GlobalSetup]
    public void SetupFolders()
    {
        _tmpFolder = Helpers.GetTmpFolder();


        Console.WriteLine("AssetDir: " + _assetDir);
        Console.WriteLine("ActiveModsFolderPath: " + Values.ActiveModsFolderPath);
        Console.WriteLine("ThreeMigotoRootfolder: " + Values.ThreeMigotoRootfolder);
        Console.WriteLine("TmpFolder: " + _tmpFolder.FullName);
    }

    /// <summary>
    /// 每次迭代前初始化游戏服务与爬虫服务；服务实例在基准方法中创建。
    /// </summary>
    [IterationSetup]
    public void Setup()
    {
        _gameService = new GameService(new MockLocalizer(), _loggerFactory);

        _gameService.InitializeAsync(new InitializationOptions
        {
            AssetsDirectory = _assetDir,
            LocalSettingsDirectory = _tmpFolder.FullName
        }).GetAwaiter().GetResult();

        _crawlerService = new ModCrawlerService(_gameService, _loggerFactory.CreateLogger<ModCrawlerService>());
    }


    //[Benchmark(Baseline = true)]
    //public async Task BaseInitializeAsync()
    //{
    //    _skinManagerService = new SkinManagerService(_gameService, _logger, _crawlerService);
    //    await _skinManagerService.InitializeAsync(Values.ActiveModsFolderPath, null, Values.ThreeMigotoRootfolder, true).ConfigureAwait(false);
    //    _skinManagerService.Dispose();
    //}

    /// <summary>
    /// 基准方法：创建 SkinManagerService、初始化并在测量后释放。
    /// </summary>
    [Benchmark]
    public async Task InitializeAsync()
    {
        _skinManagerService = new SkinManagerService(_gameService, _crawlerService, _loggerFactory);
        await _skinManagerService.InitializeAsync(Values.ActiveModsFolderPath, null, Values.ThreeMigotoRootfolder).ConfigureAwait(false);
        _skinManagerService.Dispose();
    }

    /// <summary>
    /// 每次迭代结束后删除临时目录。
    /// </summary>
    [IterationCleanup]
    public void Cleanup()
    {
        _tmpFolder.Delete(true);
    }
}