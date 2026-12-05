using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.GamesService.JsonModels;
using JASM.ModManager.Core.GamesService.Models;
using System.Text.Json;

namespace JASM.Tests;

/// <summary>
/// 验证 <c>game.json</c> 的 <c>GameDiscovery</c> 节点能被解析、默认值按既有元数据推导、
/// 并且六个随包游戏都声明了可用的探测线索。
/// </summary>
public class GameDiscoveryOptionsTests
{
    private const string GameAssetsPath = @"..\..\..\..\JASM.ModManager.WinUI\Assets\Games";

    public static IEnumerable<object[]> GetGameFolderNames
    {
        get
        {
            var gameDirs = new DirectoryInfo(GameAssetsPath);

            foreach (var gameDir in gameDirs.EnumerateDirectories())
                yield return [gameDir.Name];
        }
    }

    /// <summary>
    /// 每个随包游戏都必须声明完整的探测线索，否则自动探测对它无效。
    /// </summary>
    [Theory]
    [MemberData(nameof(GetGameFolderNames))]
    public async Task GameJson_DeclaresUsableDiscoveryMetadata(string gameName)
    {
        var jsonGame = await ReadJsonGameAsync(gameName);

        Assert.NotNull(jsonGame.GameDiscovery);
        Assert.True(Enum.TryParse<SupportedGames>(jsonGame.GameShortName, out var game));

        var options = GameDiscoveryOptions.Create(game, jsonGame);

        Assert.Equal(game, options.Game);
        Assert.NotEmpty(options.ExecutableNames);
        Assert.All(options.ExecutableNames, name => Assert.EndsWith(".exe", name, StringComparison.OrdinalIgnoreCase));
        Assert.NotEmpty(options.InstallFolderNames);
        Assert.NotEmpty(options.ImporterFolderNames);
        Assert.NotEmpty(options.ImporterExecutableNames);
        Assert.NotEmpty(options.UninstallDisplayNamePatterns);
        Assert.False(string.IsNullOrWhiteSpace(options.ModsFolderName));
        Assert.InRange(options.ExecutableSearchDepth, 1, 12);
    }

    /// <summary>
    /// 缺少 <c>GameDiscovery</c> 节点时回退到既有元数据推导出的默认值。
    /// </summary>
    [Fact]
    public void Create_FallsBackToExistingMetadata_WhenDiscoveryNodeIsMissing()
    {
        var jsonGame = new JsonGame
        {
            GameName = "Genshin Impact",
            GameShortName = nameof(SupportedGames.Genshin),
            GameProcessName = "GenshinImpact",
            GameModelImporterName = "3DMigoto Loader",
            GameModelImporterShortName = "3dmigoto",
            GameModelImporterExeName = ["3DMigoto Loader.exe"]
        };

        var options = GameDiscoveryOptions.Create(SupportedGames.Genshin, jsonGame);

        Assert.Equal<string>(["GenshinImpact.exe"], options.ExecutableNames);
        Assert.Equal<string>(["Genshin Impact", "Genshin"], options.InstallFolderNames);
        Assert.Equal<string>(["3dmigoto", "3DMigoto Loader"], options.ImporterFolderNames);
        Assert.Equal<string>(["3DMigoto Loader.exe"], options.ImporterExecutableNames);
        Assert.Equal(GameDiscoveryOptions.DefaultModsFolderName, options.ModsFolderName);
        Assert.Equal(GameDiscoveryOptions.DefaultExecutableSearchDepth, options.ExecutableSearchDepth);
        Assert.Empty(options.RegistryValues);
        Assert.Empty(options.SteamAppIds);
    }

    /// <summary>
    /// Steam AppID 只保留正数并去重。
    /// </summary>
    [Fact]
    public void Create_ParsesSteamAppIds()
    {
        var jsonGame = new JsonGame
        {
            GameName = "Zenless Zone Zero",
            GameShortName = nameof(SupportedGames.ZZZ),
            GameProcessName = "ZenlessZoneZero",
            GameDiscovery = new JsonGameDiscovery { SteamAppIds = [4162040, 0, -1, 4162040] }
        };

        var options = GameDiscoveryOptions.Create(SupportedGames.ZZZ, jsonGame);

        Assert.Equal<int>([4162040], options.SteamAppIds);
    }

    /// <summary>
    /// 空白条目不应覆盖推导出的默认值。
    /// </summary>
    [Fact]
    public void Create_IgnoresBlankConfiguredEntries()
    {
        var jsonGame = new JsonGame
        {
            GameName = "Zenless Zone Zero",
            GameShortName = nameof(SupportedGames.ZZZ),
            GameProcessName = "ZenlessZoneZero",
            GameDiscovery = new JsonGameDiscovery
            {
                ExecutableNames = ["  ", string.Empty],
                InstallFolderNames = [""],
                ModsFolderName = "   ",
                UninstallDisplayNamePatterns = []
            }
        };

        var options = GameDiscoveryOptions.Create(SupportedGames.ZZZ, jsonGame);

        Assert.Equal<string>(["ZenlessZoneZero.exe"], options.ExecutableNames);
        Assert.Equal<string>(["Zenless Zone Zero", "ZZZ"], options.InstallFolderNames);
        Assert.Equal(GameDiscoveryOptions.DefaultModsFolderName, options.ModsFolderName);
        Assert.Equal<string>(["Zenless Zone Zero", "ZZZ"], options.UninstallDisplayNamePatterns);
    }

    /// <summary>
    /// 查找深度必须被限制在安全区间，避免误配置导致全盘扫描。
    /// </summary>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(6, 6)]
    [InlineData(99, 12)]
    public void Create_ClampsSearchDepth(int configured, int expected)
    {
        var jsonGame = new JsonGame
        {
            GameName = "Wuthering Waves",
            GameShortName = nameof(SupportedGames.WuWa),
            GameProcessName = "Client-Win64-Shipping",
            GameDiscovery = new JsonGameDiscovery { ExecutableSearchDepth = configured }
        };

        var options = GameDiscoveryOptions.Create(SupportedGames.WuWa, jsonGame);

        Assert.Equal(expected, options.ExecutableSearchDepth);
    }

    /// <summary>
    /// 显式注册表键值需支持短/长两种根名称，并跳过无效声明。
    /// </summary>
    [Fact]
    public void Create_ParsesRegistryValues()
    {
        var jsonGame = new JsonGame
        {
            GameName = "Honkai: Star Rail",
            GameShortName = nameof(SupportedGames.Honkai),
            GameProcessName = "StarRail",
            GameDiscovery = new JsonGameDiscovery
            {
                RegistryValues =
                [
                    new JsonRegistryValueLookup
                    {
                        Hive = "HKCU",
                        Key = @"Software\miHoYo\Star Rail",
                        Value = "InstallPath"
                    },
                    new JsonRegistryValueLookup
                    {
                        Hive = "HKEY_LOCAL_MACHINE",
                        Key = @"SOFTWARE\Cognosphere\Star Rail",
                        Value = null
                    },
                    new JsonRegistryValueLookup { Hive = "HKCR", Key = @"Software\Invalid" },
                    new JsonRegistryValueLookup { Hive = "HKCU", Key = "  " }
                ]
            }
        };

        var options = GameDiscoveryOptions.Create(SupportedGames.Honkai, jsonGame);

        Assert.Equal(2, options.RegistryValues.Count);
        Assert.Equal(RegistryRoot.CurrentUser, options.RegistryValues[0].Root);
        Assert.Equal(@"Software\miHoYo\Star Rail", options.RegistryValues[0].KeyPath);
        Assert.Equal("InstallPath", options.RegistryValues[0].ValueName);
        Assert.Equal(RegistryRoot.LocalMachine, options.RegistryValues[1].Root);
        Assert.Null(options.RegistryValues[1].ValueName);
    }

    /// <summary>
    /// <see cref="GameInfo"/> 必须把 <c>GameShortName</c> 映射为 <see cref="SupportedGames"/> 并带上探测配置。
    /// </summary>
    [Fact]
    public async Task GameInfo_ExposesDiscoveryOptions()
    {
        var jsonGame = await ReadJsonGameAsync(nameof(SupportedGames.ZZZ));
        using var assets = new TempDirectory();

        var gameInfo = new GameInfo(jsonGame, new DirectoryInfo(assets.Root));

        Assert.Equal(SupportedGames.ZZZ, gameInfo.GameDiscovery.Game);
        Assert.Equal<string>(jsonGame.GameDiscovery!.ExecutableNames, gameInfo.GameDiscovery.ExecutableNames);
    }

    private static async Task<JsonGame> ReadJsonGameAsync(string gameName)
    {
        var path = Path.Combine(GameAssetsPath, gameName, "game.json");

        var jsonGame = JsonSerializer.Deserialize<JsonGame>(
            await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));

        Assert.NotNull(jsonGame);
        return jsonGame;
    }
}