using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.GamesService.Models;
using JASM.ModManager.Core.Services.GameDiscovery.Sources;

namespace JASM.Tests;

/// <summary>
/// 验证常见目录探测来源：按文件夹名猜测安装根、定位导入器、忽略不存在的目录并去重。
/// </summary>
public class KnownFolderInstallationSourceTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    /// <summary>
    /// 程序目录与固定盘下的同名文件夹都应成为候选。
    /// </summary>
    [Fact]
    public void GetCandidates_FindsInstallDirectories()
    {
        var programFiles = _temp.CreateDirectory("Program Files");
        var drive = _temp.CreateDirectory("DriveD");

        var programFilesInstall = _temp.CreateDirectory("Program Files", "Genshin Impact");
        var driveInstall = _temp.CreateDirectory("DriveD", "Games", "Genshin Impact");

        var candidates = CreateSource(programFiles, drive).GetCandidates(CreateOptions());

        var installs = candidates.Where(candidate => candidate.InstallRoot is not null)
            .Select(candidate => candidate.InstallRoot!)
            .ToArray();

        Assert.Contains(programFilesInstall, installs);
        Assert.Contains(driveInstall, installs);
        Assert.All(candidates, candidate => Assert.Equal(GameDiscoverySource.KnownFolder, candidate.Source));
    }

    /// <summary>
    /// 不存在的目录不应产生候选。
    /// </summary>
    [Fact]
    public void GetCandidates_IgnoresMissingDirectories()
    {
        var programFiles = _temp.CreateDirectory("Program Files");
        var drive = _temp.CreateDirectory("DriveD");

        Assert.Empty(CreateSource(programFiles, drive).GetCandidates(CreateOptions()));
    }

    /// <summary>
    /// 导入器目录既可能位于常见目录，也可能位于 <c>XXMI Launcher</c> 下。
    /// </summary>
    [Fact]
    public void GetCandidates_FindsImporterDirectories()
    {
        var programFiles = _temp.CreateDirectory("Program Files");
        var drive = _temp.CreateDirectory("DriveD");

        var importer = _temp.CreateDirectory("Program Files", "GIMI");
        var launcherImporter = _temp.CreateDirectory("DriveD", "XXMI Launcher", "GIMI");

        var candidates = CreateSource(programFiles, drive).GetCandidates(CreateOptions());

        var importers = candidates.Where(candidate => candidate.ImporterRoot is not null)
            .Select(candidate => candidate.ImporterRoot!)
            .ToArray();

        Assert.Contains(importer, importers);
        Assert.Contains(launcherImporter, importers);
        Assert.All(candidates, candidate => Assert.True(
            candidate.InstallRoot is not null ^ candidate.ImporterRoot is not null));
    }

    /// <summary>
    /// 同一路径只应出现一次（例如盘根下的 <c>Program Files</c> 与程序目录重复时）。
    /// </summary>
    [Fact]
    public void GetCandidates_DeduplicatesRepeatedPaths()
    {
        var drive = _temp.CreateDirectory("DriveD");
        var programFiles = _temp.CreateDirectory("DriveD", "Program Files");
        _temp.CreateDirectory("DriveD", "Program Files", "Genshin Impact");

        var candidates = CreateSource(programFiles, drive).GetCandidates(CreateOptions());

        Assert.Single(candidates, candidate => candidate.InstallRoot is not null);
    }

    /// <summary>
    /// 未配置的本地目录不应影响结果。
    /// </summary>
    [Fact]
    public void GetCandidates_ToleratesEmptyEnvironment()
    {
        var source = new KnownFolderInstallationSource(new FakeGameDiscoveryEnvironment());

        Assert.Empty(source.GetCandidates(CreateOptions()));
    }

    private KnownFolderInstallationSource CreateSource(string programFiles, string drive) =>
        new(new FakeGameDiscoveryEnvironment
        {
            ProgramFilesDirectories = [programFiles],
            DriveRoots = [drive],
            LocalAppDataDirectory = _temp.CreateDirectory("LocalAppData"),
            ProgramDataDirectory = _temp.CreateDirectory("ProgramData")
        });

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