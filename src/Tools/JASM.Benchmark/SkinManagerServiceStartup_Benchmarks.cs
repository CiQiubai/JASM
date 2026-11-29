using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Engines;
using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.GamesService;
using GIMI_ModManager.Core.Services;

namespace JASM.Benchmark;

[SimpleJob(RunStrategy.ColdStart, iterationCount: 100)]
[GcServer(false)]
public class SkinManagerService_Benchmarks
{
    private DirectoryInfo _tmpFolder = null!;
    private ISkinManagerService _skinManagerService = null!;
    private string _assetDir = Helpers.GetGamesFolder("Genshin").FullName;


    [GlobalSetup]
    public void SetupFolders()
    {
        _tmpFolder = Helpers.GetTmpFolder();


        Console.WriteLine("AssetDir: " + _assetDir);
        Console.WriteLine("ActiveModsFolderPath: " + Values.ActiveModsFolderPath);
        Console.WriteLine("ThreeMigotoRootfolder: " + Values.ThreeMigotoRootfolder);
        Console.WriteLine("TmpFolder: " + _tmpFolder.FullName);
    }

    [IterationSetup]
    public void Setup()
    {
        var gameService = new GameService(new MockLocalizer());

        gameService.InitializeAsync(new InitializationOptions
        {
            AssetsDirectory = _assetDir,
            LocalSettingsDirectory = _tmpFolder.FullName
        }).GetAwaiter().GetResult();

        var crawlerService = new ModCrawlerService(gameService);

        _skinManagerService = new SkinManagerService(gameService, crawlerService);
    }


    //[Benchmark(Baseline = true)]
    //public async Task BaseInitializeAsync()
    //{
    //    await _skinManagerService.InitializeAsync(Values.ActiveModsFolderPath, null, Values.ThreeMigotoRootfolder, true).ConfigureAwait(false);
    //}

    [Benchmark]
    public async Task InitializeAsync()
    {
        await _skinManagerService.InitializeAsync(Values.ActiveModsFolderPath, null, Values.ThreeMigotoRootfolder).ConfigureAwait(false);
    }

    [IterationCleanup]
    public void Cleanup()
    {
        _tmpFolder.Delete(true);
    }
}

[SimpleJob(RunStrategy.ColdStart, iterationCount: 10, invocationCount: 10)]
[GcServer(false)]
public class SkinManagerService_Benchmarks_Alternative
{
    private DirectoryInfo _tmpFolder = null!;
    private ISkinManagerService _skinManagerService = null!;
    private string _assetDir = Helpers.GetGamesFolder("Genshin").FullName;

    private GameService _gameService = null!;
    private ModCrawlerService _crawlerService = null!;


    [GlobalSetup]
    public void SetupFolders()
    {
        _tmpFolder = Helpers.GetTmpFolder();


        Console.WriteLine("AssetDir: " + _assetDir);
        Console.WriteLine("ActiveModsFolderPath: " + Values.ActiveModsFolderPath);
        Console.WriteLine("ThreeMigotoRootfolder: " + Values.ThreeMigotoRootfolder);
        Console.WriteLine("TmpFolder: " + _tmpFolder.FullName);
    }

    [IterationSetup]
    public void Setup()
    {
        _gameService = new GameService(new MockLocalizer());

        _gameService.InitializeAsync(new InitializationOptions
        {
            AssetsDirectory = _assetDir,
            LocalSettingsDirectory = _tmpFolder.FullName
        }).GetAwaiter().GetResult();

        _crawlerService = new ModCrawlerService(_gameService);
    }


    //[Benchmark(Baseline = true)]
    //public async Task BaseInitializeAsync()
    //{
    //    _skinManagerService = new SkinManagerService(_gameService, _logger, _crawlerService);
    //    await _skinManagerService.InitializeAsync(Values.ActiveModsFolderPath, null, Values.ThreeMigotoRootfolder, true).ConfigureAwait(false);
    //    _skinManagerService.Dispose();
    //}

    [Benchmark]
    public async Task InitializeAsync()
    {
        _skinManagerService = new SkinManagerService(_gameService, _crawlerService);
        await _skinManagerService.InitializeAsync(Values.ActiveModsFolderPath, null, Values.ThreeMigotoRootfolder).ConfigureAwait(false);
        _skinManagerService.Dispose();
    }

    [IterationCleanup]
    public void Cleanup()
    {
        _tmpFolder.Delete(true);
    }
}