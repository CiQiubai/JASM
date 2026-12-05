using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.GamesService.Models;
using JASM.ModManager.Core.Services.GameDiscovery.Sources;

namespace JASM.Tests;

/// <summary>
/// 验证启动器配置探测来源：HoYoPlay <c>gamedata.dat</c>、Kuro <c>kr_starter_game.json</c>，
/// 以及缺失目录、畸形文件与失效路径的降级行为。
/// </summary>
public class LauncherConfigInstallationSourceTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    /// <summary>
    /// 应从 HoYoPlay 的 <c>gamedata.dat</c> 读取安装路径。
    /// </summary>
    [Fact]
    public void GetCandidates_ReadsHoYoPlayGameData()
    {
        var install = _temp.CreateDirectory("Games", "Genshin Impact Game");

        _temp.CreateFile(Path.Combine("Roaming", "Cognosphere", "HYP", "1_0", "gamedata.dat"),
            $$"""
              {
                "game_info": { "installPath": "{{install.Replace("\\", "\\\\")}}" },
                "persistentInstallPath": "{{install.Replace("\\", "\\\\")}}"
              }
              """);

        var candidates = CreateSource().GetCandidates(CreateOptions());

        Assert.Equal(install, Assert.Single(candidates).InstallRoot);
        Assert.Equal(GameDiscoverySource.LauncherConfig, candidates[0].Source);
    }

    /// <summary>
    /// 应从 Kuro 的 <c>kr_starter_game.json</c> 读取安装路径。
    /// </summary>
    [Fact]
    public void GetCandidates_ReadsKuroStarterConfig()
    {
        var install = _temp.CreateDirectory("Games", "Wuthering Waves");

        _temp.CreateFile(Path.Combine("Roaming", "KRLauncher", "kr_starter_game.json"),
            $$"""{ "path": "{{install.Replace("\\", "\\\\")}}" }""");

        Assert.Equal(install, Assert.Single(CreateSource().GetCandidates(CreateOptions())).InstallRoot);
    }

    /// <summary>
    /// 畸形配置与已不存在的安装目录都应被跳过。
    /// </summary>
    [Fact]
    public void GetCandidates_SkipsMalformedConfigAndMissingDirectory()
    {
        var missing = Path.Combine(_temp.Root, "missing");

        _temp.CreateFile(Path.Combine("Roaming", "Cognosphere", "HYP", "gamedata.dat"), "{ not json");
        _temp.CreateFile(Path.Combine("Roaming", "KRLauncher", "kr_starter_game.json"),
            $$"""{ "path": "{{missing.Replace("\\", "\\\\")}}" }""");

        Assert.Empty(CreateSource().GetCandidates(CreateOptions()));
    }

    /// <summary>
    /// 未配置 <c>%APPDATA%</c> 时不应产生候选。
    /// </summary>
    [Fact]
    public void GetCandidates_ReturnsEmpty_WhenRoamingDirectoryMissing()
    {
        var source = new LauncherConfigInstallationSource(new FakeGameDiscoveryEnvironment());

        Assert.Empty(source.GetCandidates(CreateOptions()));
    }

    private LauncherConfigInstallationSource CreateSource() =>
        new(new FakeGameDiscoveryEnvironment
        {
            RoamingAppDataDirectory = _temp.CreateDirectory("Roaming")
        });

    private static GameDiscoveryOptions CreateOptions() => new(
        SupportedGames.Genshin,
        ["GenshinImpact.exe"],
        ["Genshin Impact Game"],
        ["GIMI"],
        ["3DMigoto Loader.exe"],
        "Mods",
        4,
        ["Genshin Impact"],
        [],
        []);
}