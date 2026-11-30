using GIMI_ModManager.Core.GamesService;
using GIMI_ModManager.Core.Services;
using GIMI_ModManager.Core.Services.CommandService;
using GIMI_ModManager.Core.Services.GameBanana;
using GIMI_ModManager.Core.Services.ModPresetService;
using Microsoft.Extensions.Logging;

namespace JASM.Tests;

/// <summary>
/// Guards the removal of the static service locator: every GIMI-ModManager.Core service must be
/// constructible from explicit dependencies alone, without a running host or ambient container.
/// </summary>
public class CoreServicesConstructionTests
{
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
    }
}
