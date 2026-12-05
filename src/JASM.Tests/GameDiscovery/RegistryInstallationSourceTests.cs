using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.GamesService.Models;
using JASM.ModManager.Core.Services.GameDiscovery;
using JASM.ModManager.Core.Services.GameDiscovery.Sources;
using System.Runtime.Versioning;

namespace JASM.Tests;

/// <summary>
/// 验证注册表探测来源：卸载项匹配、<c>DisplayIcon</c> 反推目录、显式键值补充、去重与路径清洗。
/// </summary>
public class RegistryInstallationSourceTests
{
    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
    private const string UninstallKeyWow = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall";

    /// <summary>
    /// 卸载项 <c>DisplayName</c> 命中时应返回 <c>InstallLocation</c>。
    /// </summary>
    [Fact]
    public void GetCandidates_MatchesUninstallEntryByDisplayName()
    {
        var reader = new FakeRegistryReader()
            .WithSubKey(RegistryRoot.LocalMachine, UninstallKey, RegistryViewKind.Registry64, "Genshin")
            .WithValue(RegistryRoot.LocalMachine, UninstallKey + @"\Genshin", RegistryViewKind.Registry64,
                "DisplayName", "Genshin Impact")
            .WithValue(RegistryRoot.LocalMachine, UninstallKey + @"\Genshin", RegistryViewKind.Registry64,
                "InstallLocation", @"C:\Games\Genshin Impact");

        var candidates = new RegistryInstallationSource(reader).GetCandidates(CreateOptions());

        var candidate = Assert.Single(candidates);
        Assert.Equal(GameDiscoverySource.Registry, candidate.Source);
        Assert.Equal(GameInstallationProbe.Normalize(@"C:\Games\Genshin Impact"), candidate.InstallRoot);
        Assert.Null(candidate.ImporterRoot);
    }

    /// <summary>
    /// 缺少 <c>InstallLocation</c> 时应从 <c>DisplayIcon</c> 反推目录。
    /// </summary>
    [Fact]
    public void GetCandidates_FallsBackToDisplayIcon()
    {
        var reader = new FakeRegistryReader()
            .WithSubKey(RegistryRoot.CurrentUser, UninstallKeyWow, RegistryViewKind.Registry64, "Genshin")
            .WithValue(RegistryRoot.CurrentUser, UninstallKeyWow + @"\Genshin", RegistryViewKind.Registry64,
                "DisplayName", "Genshin Impact")
            .WithValue(RegistryRoot.CurrentUser, UninstallKeyWow + @"\Genshin", RegistryViewKind.Registry64,
                "DisplayIcon", @"""C:\Games\Genshin Impact\GenshinImpact.exe"",0");

        var candidates = new RegistryInstallationSource(reader).GetCandidates(CreateOptions());

        Assert.Equal(GameInstallationProbe.Normalize(@"C:\Games\Genshin Impact"),
            Assert.Single(candidates).InstallRoot);
    }

    /// <summary>
    /// 显示名不匹配的卸载项应被忽略。
    /// </summary>
    [Fact]
    public void GetCandidates_IgnoresNonMatchingDisplayName()
    {
        var reader = new FakeRegistryReader()
            .WithSubKey(RegistryRoot.LocalMachine, UninstallKey, RegistryViewKind.Registry64, "Other")
            .WithValue(RegistryRoot.LocalMachine, UninstallKey + @"\Other", RegistryViewKind.Registry64,
                "DisplayName", "Some Other Game")
            .WithValue(RegistryRoot.LocalMachine, UninstallKey + @"\Other", RegistryViewKind.Registry64,
                "InstallLocation", @"C:\Games\Other");

        Assert.Empty(new RegistryInstallationSource(reader).GetCandidates(CreateOptions()));
    }

    /// <summary>
    /// <c>game.json</c> 声明的显式键值应作为补充来源，且同样会清洗可执行文件路径。
    /// </summary>
    [Fact]
    public void GetCandidates_UsesExplicitRegistryValues()
    {
        var reader = new FakeRegistryReader()
            .WithValue(RegistryRoot.CurrentUser, @"Software\miHoYo\Genshin Impact", RegistryViewKind.Default,
                "GamePath", @"C:\Games\Genshin Impact\GenshinImpact.exe");

        var options = CreateOptions() with
        {
            RegistryValues =
            [
                new RegistryValueLookup(RegistryRoot.CurrentUser, @"Software\miHoYo\Genshin Impact", "GamePath")
            ]
        };

        var candidates = new RegistryInstallationSource(reader).GetCandidates(options);

        Assert.Equal(GameInstallationProbe.Normalize(@"C:\Games\Genshin Impact"),
            Assert.Single(candidates).InstallRoot);
    }

    /// <summary>
    /// 同一目录被多个来源命中时只应返回一次。
    /// </summary>
    [Fact]
    public void GetCandidates_DeduplicatesSameDirectory()
    {
        var reader = new FakeRegistryReader()
            .WithSubKey(RegistryRoot.LocalMachine, UninstallKey, RegistryViewKind.Registry64, "Genshin")
            .WithValue(RegistryRoot.LocalMachine, UninstallKey + @"\Genshin", RegistryViewKind.Registry64,
                "DisplayName", "Genshin Impact")
            .WithValue(RegistryRoot.LocalMachine, UninstallKey + @"\Genshin", RegistryViewKind.Registry64,
                "InstallLocation", @"C:\Games\Genshin Impact\")
            .WithValue(RegistryRoot.CurrentUser, @"Software\miHoYo\Genshin Impact", RegistryViewKind.Default,
                "GamePath", @"c:\games\genshin impact");

        var options = CreateOptions() with
        {
            RegistryValues =
            [
                new RegistryValueLookup(RegistryRoot.CurrentUser, @"Software\miHoYo\Genshin Impact", "GamePath")
            ]
        };

        Assert.Single(new RegistryInstallationSource(reader).GetCandidates(options));
    }

    /// <summary>
    /// 注册表值需要剥离引号、图标索引与可执行文件名。
    /// </summary>
    [Theory]
    [InlineData(@"C:\Games\Genshin Impact", @"C:\Games\Genshin Impact")]
    [InlineData(@"  ""C:\Games\Genshin Impact""  ", @"C:\Games\Genshin Impact")]
    [InlineData(@"C:\Games\Genshin Impact\GenshinImpact.exe", @"C:\Games\Genshin Impact")]
    [InlineData(@"""C:\Games\Genshin Impact\GenshinImpact.exe"",0", @"C:\Games\Genshin Impact")]
    public void ToDirectory_NormalizesRegistryValues(string value, string expected)
    {
        Assert.Equal(GameInstallationProbe.Normalize(expected), RegistryInstallationSource.ToDirectory(value));
    }

    /// <summary>
    /// 空值与无效值应返回 <c>null</c>。
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\"\"")]
    public void ToDirectory_ReturnsNull_ForEmptyValues(string? value)
    {
        Assert.Null(RegistryInstallationSource.ToDirectory(value));
    }

    /// <summary>
    /// 真实注册表读取器在键不存在时应安静地返回空结果，而不是抛出异常。
    /// </summary>
    [Fact]
    public void RegistryReader_ReturnsEmpty_ForMissingKeys()
    {
        if (OperatingSystem.IsWindows())
            AssertMissingKeyIsEmpty();
        else
            Assert.Skip("The registry is only available on Windows.");
    }

    [SupportedOSPlatform("windows")]
    private static void AssertMissingKeyIsEmpty()
    {
        var reader = new RegistryReader();
        const string missingKey = @"Software\JASM\Tests\DefinitelyMissingKey";

        Assert.Null(reader.GetValue(RegistryRoot.CurrentUser, missingKey, "Value"));
        Assert.Empty(reader.EnumerateSubKeyNames(RegistryRoot.CurrentUser, missingKey));
    }

    private static GameDiscoveryOptions CreateOptions() => new(
        SupportedGames.Genshin,
        ["GenshinImpact.exe"],
        ["Genshin Impact"],
        ["GIMI"],
        ["3DMigoto Loader.exe"],
        "Mods",
        4,
        ["Genshin Impact"],
        [],
        []);
}