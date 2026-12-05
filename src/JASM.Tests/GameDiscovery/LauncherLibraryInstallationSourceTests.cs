using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.GamesService.Models;
using JASM.ModManager.Core.Services.GameDiscovery.Sources;

namespace JASM.Tests;

/// <summary>
/// 验证启动器库探测来源：Steam 库配置、Epic 清单，以及缺失/损坏配置时的降级行为。
/// </summary>
public class LauncherLibraryInstallationSourceTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    /// <summary>
    /// 应通过 <c>libraryfolders.vdf</c> 找到附加库中的游戏。
    /// </summary>
    [Fact]
    public void GetCandidates_FindsSteamLibraryInstall()
    {
        var steamRoot = _temp.CreateDirectory("Steam");
        var secondLibrary = _temp.CreateDirectory("SteamLibrary2");
        var install = _temp.CreateDirectory("SteamLibrary2", "steamapps", "common", "Genshin Impact");

        _temp.CreateFile(Path.Combine("Steam", "steamapps", "libraryfolders.vdf"), BuildVdf(steamRoot, secondLibrary));

        var candidates = CreateSource(steamRoot).GetCandidates(CreateOptions());

        Assert.Equal(install, Assert.Single(candidates).InstallRoot);
        Assert.Equal(GameDiscoverySource.LauncherLibrary, candidates[0].Source);
    }

    /// <summary>
    /// 配置 Steam AppID 后应通过 <c>appmanifest_&lt;id&gt;.acf</c> 的 <c>installdir</c> 定位安装目录。
    /// </summary>
    [Fact]
    public void GetCandidates_FindsSteamInstallByAppId()
    {
        var steamRoot = _temp.CreateDirectory("Steam");
        var install = _temp.CreateDirectory("Steam", "steamapps", "common", "ZenlessZoneZero");

        _temp.CreateFile(Path.Combine("Steam", "steamapps", "appmanifest_4162040.acf"), """
                                                                                      "AppState"
                                                                                      {
                                                                                          "appid"      "4162040"
                                                                                          "installdir" "ZenlessZoneZero"
                                                                                      }
                                                                                      """);

        var candidates = CreateSource(steamRoot).GetCandidates(CreateOptions([4162040]));

        Assert.Equal(install, Assert.Single(candidates).InstallRoot);
    }

    /// <summary>
    /// 清单缺少 <c>installdir</c> 时不应退化成 <c>steamapps\common</c> 候选。
    /// </summary>
    [Fact]
    public void GetCandidates_IgnoresAppIdWithoutInstallDirectory()
    {
        var steamRoot = _temp.CreateDirectory("Steam");
        _temp.CreateDirectory("Steam", "steamapps", "common");
        _temp.CreateFile(Path.Combine("Steam", "steamapps", "appmanifest_1.acf"),
            "\"AppState\" { \"appid\" \"1\" }");

        Assert.Empty(CreateSource(steamRoot).GetCandidates(CreateOptions([1])));
    }

    /// <summary>
    /// 未配置 Steam 且没有 Epic 清单时应返回空集合。
    /// </summary>
    [Fact]
    public void GetCandidates_ReturnsEmpty_WhenNoLauncherConfigured()
    {
        var source = new LauncherLibraryInstallationSource(new FakeRegistryReader(),
            new FakeGameDiscoveryEnvironment());

        Assert.Empty(source.GetCandidates(CreateOptions()));
    }

    /// <summary>
    /// Epic 清单的安装目录名与配置一致时应成为候选。
    /// </summary>
    [Fact]
    public void GetCandidates_FindsEpicInstallByFolderName()
    {
        var install = _temp.CreateDirectory("EpicGames", "Genshin Impact");
        CreateEpicManifest("genshin.item", "Genshin Impact", install);

        var candidates = CreateSource(steamRoot: null).GetCandidates(CreateOptions());

        Assert.Equal(install, Assert.Single(candidates).InstallRoot);
    }

    /// <summary>
    /// 目录名不一致时可用显示名匹配。
    /// </summary>
    [Fact]
    public void GetCandidates_MatchesEpicDisplayName()
    {
        var install = _temp.CreateDirectory("EpicGames", "Genshin_9f2a");
        CreateEpicManifest("genshin.item", "Genshin Impact", install);

        Assert.Equal(install, Assert.Single(CreateSource(steamRoot: null).GetCandidates(CreateOptions())).InstallRoot);
    }

    /// <summary>
    /// 损坏或无关的清单应被跳过而不影响其它清单。
    /// </summary>
    [Fact]
    public void GetCandidates_SkipsMalformedEpicManifests()
    {
        var install = _temp.CreateDirectory("EpicGames", "Genshin Impact");
        CreateEpicManifest("broken.item", null, null, "{ not json");
        CreateEpicManifest("other.item", "Some Other Game", _temp.CreateDirectory("EpicGames", "Other"));
        CreateEpicManifest("genshin.item", "Genshin Impact", install);

        Assert.Equal(install, Assert.Single(CreateSource(steamRoot: null).GetCandidates(CreateOptions())).InstallRoot);
    }

    /// <summary>
    /// 不存在的 Steam 根目录应被忽略。
    /// </summary>
    [Fact]
    public void GetCandidates_IgnoresMissingSteamRoot()
    {
        var source = new LauncherLibraryInstallationSource(
            new FakeRegistryReader().WithValue(RegistryRoot.CurrentUser, @"Software\Valve\Steam",
                RegistryViewKind.Default, "SteamPath", Path.Combine(_temp.Root, "missing").Replace('\\', '/')),
            new FakeGameDiscoveryEnvironment());

        Assert.Empty(source.GetCandidates(CreateOptions()));
    }

    private LauncherLibraryInstallationSource CreateSource(string? steamRoot)
    {
        var reader = new FakeRegistryReader();

        if (steamRoot is not null)
            reader.WithValue(RegistryRoot.CurrentUser, @"Software\Valve\Steam", RegistryViewKind.Default, "SteamPath",
                steamRoot);

        return new LauncherLibraryInstallationSource(reader, new FakeGameDiscoveryEnvironment
        {
            ProgramDataDirectory = _temp.Root
        });
    }

    private void CreateEpicManifest(string fileName, string? displayName, string? installLocation, string? raw = null)
    {
        var content = raw ?? $$"""
                                {
                                  "DisplayName": "{{displayName}}",
                                  "InstallLocation": "{{installLocation?.Replace("\\", "\\\\")}}"
                                }
                                """;

        _temp.CreateFile(Path.Combine("Epic", "EpicGamesLauncher", "Data", "Manifests", fileName), content);
    }

    private static string BuildVdf(string firstLibrary, string secondLibrary) => $$"""
                                                                                  "libraryfolders"
                                                                                  {
                                                                                    "0"
                                                                                    {
                                                                                        "path"		"{{firstLibrary.Replace("\\", "\\\\")}}"
                                                                                    }
                                                                                    "1"
                                                                                    {
                                                                                        "path"		"{{secondLibrary.Replace("\\", "\\\\")}}"
                                                                                    }
                                                                                  }
                                                                                  """;

    private static GameDiscoveryOptions CreateOptions(IReadOnlyList<int>? steamAppIds = null) => new(
        SupportedGames.Genshin,
        ["GenshinImpact.exe"],
        ["Genshin Impact"],
        ["GIMI"],
        ["3DMigoto Loader.exe"],
        "Mods",
        4,
        ["Genshin Impact"],
        [],
        steamAppIds ?? []);
}