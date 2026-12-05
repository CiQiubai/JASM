using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.Services;
using JASM.ModManager.Core.Services.CommandService;
using JASM.ModManager.Core.Services.GameBanana;
using JASM.ModManager.Core.Services.GameDiscovery;
using JASM.ModManager.Core.Services.GameDiscovery.Sources;
using JASM.ModManager.Core.Services.ModPresetService;
using Microsoft.Extensions.Logging;

namespace JASM.Tests;

/// <summary>
/// 守护静态服务定位器的移除：JASM.ModManager.Core 中的每个服务都必须仅依赖显式传入的依赖即可构造，
/// 不需要运行中的宿主或环境容器。
/// </summary>
public class CoreServicesConstructionTests
{
    /// <summary>
    /// 逐个构造核心服务，验证它们不依赖隐式服务定位器。
    /// </summary>
    [Fact]
    public void CoreServices_CanBeConstructedWithoutHost()
    {
        var loggerFactory = new MockLoggerFactory();

        var gameService = new GameService(new MockLocalizer(), loggerFactory);
        var modCrawlerService = new ModCrawlerService(gameService, loggerFactory.CreateLogger<ModCrawlerService>());
        using var skinManagerService = new SkinManagerService(gameService, modCrawlerService, loggerFactory);
        using var modPresetService =
            new ModPresetService(skinManagerService, loggerFactory.CreateLogger<ModPresetService>());
        var modArchiveRepository =
            new ModArchiveRepository(new ArchiveService(), loggerFactory.CreateLogger<ModArchiveRepository>());

        Assert.NotNull(skinManagerService);
        Assert.NotNull(modPresetService);
        Assert.NotNull(modArchiveRepository);
        Assert.NotNull(new UserPreferencesService(skinManagerService,
            loggerFactory.CreateLogger<UserPreferencesService>()));
        Assert.NotNull(new CommandService(loggerFactory.CreateLogger<CommandService>()));

        var discoveryEnvironment = new FakeGameDiscoveryEnvironment();
        var registryReader = new FakeRegistryReader();
        var probe = new GameInstallationProbe(discoveryEnvironment);

        IGameInstallationSource[] sources =
        [
            new ConfiguredPathInstallationSource(null),
            new RegistryInstallationSource(registryReader),
            new KnownFolderInstallationSource(discoveryEnvironment),
            new LauncherConfigInstallationSource(discoveryEnvironment),
            new LauncherLibraryInstallationSource(registryReader, discoveryEnvironment)
        ];

        Assert.NotNull(new GameDiscoveryService(gameService, sources, probe,
            loggerFactory.CreateLogger<GameDiscoveryService>()));
    }
}
