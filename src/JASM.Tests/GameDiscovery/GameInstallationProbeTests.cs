using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.GamesService.Models;
using JASM.ModManager.Core.Services.GameDiscovery;
using System.Diagnostics;

namespace JASM.Tests;

/// <summary>
/// 验证文件系统探测辅助：有界深度查找可执行文件、定位导入器根与模组目录、路径规范化。
/// </summary>
public class GameInstallationProbeTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    /// <summary>
    /// 应在指定深度内找到可执行文件并返回其所在目录。
    /// </summary>
    [Fact]
    public void FindExecutableDirectory_FindsNestedExecutable()
    {
        var gameRoot = _temp.CreateDirectory("Game");
        var executableDirectory = _temp.CreateDirectory("Game", "bin", "x64");
        _temp.CreateFile(Path.Combine("Game", "bin", "x64", "game.exe"));

        var probe = new GameInstallationProbe(new FakeGameDiscoveryEnvironment());

        Assert.Equal(executableDirectory, probe.FindExecutableDirectory(gameRoot, ["game.exe"], 2));
    }

    /// <summary>
    /// 超出深度限制时不返回结果。
    /// </summary>
    [Fact]
    public void FindExecutableDirectory_RespectsMaxDepth()
    {
        var gameRoot = _temp.CreateDirectory("Game");
        _temp.CreateFile(Path.Combine("Game", "bin", "x64", "game.exe"));

        var probe = new GameInstallationProbe(new FakeGameDiscoveryEnvironment());

        Assert.Null(probe.FindExecutableDirectory(gameRoot, ["game.exe"], 1));
    }

    /// <summary>
    /// 目录预算耗尽后立即停止，避免误配置时长时间扫描。
    /// </summary>
    [Fact]
    public void FindExecutableDirectory_RespectsDirectoryBudget()
    {
        var gameRoot = _temp.CreateDirectory("Game");
        _temp.CreateDirectory("Game", "bin");
        _temp.CreateFile(Path.Combine("Game", "bin", "game.exe"));

        var probe = new GameInstallationProbe(new FakeGameDiscoveryEnvironment());

        Assert.Null(probe.FindExecutableDirectory(gameRoot, ["game.exe"], 4, directoryBudget: 1));
    }

    /// <summary>
    /// 起始目录本身包含可执行文件时应直接命中。
    /// </summary>
    [Fact]
    public void FindExecutableDirectory_ChecksStartDirectory()
    {
        var gameRoot = _temp.CreateDirectory("Game");
        _temp.CreateFile(Path.Combine("Game", "game.exe"));

        var probe = new GameInstallationProbe(new FakeGameDiscoveryEnvironment());

        Assert.Equal(gameRoot, probe.FindExecutableDirectory(gameRoot, ["game.exe"], 0));
    }

    /// <summary>
    /// 文件名比较不区分大小写。
    /// </summary>
    [Fact]
    public void FindExecutableDirectory_MatchesNameCaseInsensitively()
    {
        var gameRoot = _temp.CreateDirectory("Game");
        _temp.CreateFile(Path.Combine("Game", "GAME.EXE"));

        var probe = new GameInstallationProbe(new FakeGameDiscoveryEnvironment());

        Assert.Equal(gameRoot, probe.FindExecutableDirectory(gameRoot, ["game.exe"], 0));
    }

    /// <summary>
    /// 起始目录不存在时返回 <c>null</c>。
    /// </summary>
    [Fact]
    public void FindExecutableDirectory_ReturnsNull_WhenDirectoryMissing()
    {
        var probe = new GameInstallationProbe(new FakeGameDiscoveryEnvironment());

        Assert.Null(probe.FindExecutableDirectory(Path.Combine(_temp.Root, "missing"), ["game.exe"], 4));
        Assert.Null(probe.FindExecutableDirectory("   ", ["game.exe"], 4));
        Assert.Null(probe.FindExecutableDirectory(_temp.Root, [], 4));
    }

    /// <summary>
    /// 联接点会被跳过，避免遍历环路与跨盘扫描。
    /// </summary>
    [Fact]
    public void FindExecutableDirectory_SkipsReparsePoints()
    {
        var target = _temp.CreateDirectory("Target");
        _temp.CreateFile(Path.Combine("Target", "game.exe"));

        var gameRoot = _temp.CreateDirectory("Game");
        var link = Path.Combine(gameRoot, "linked");

        if (!TryCreateJunction(link, target))
            Assert.Skip("This machine does not allow creating junctions.");

        var probe = new GameInstallationProbe(new FakeGameDiscoveryEnvironment());

        Assert.Null(probe.FindExecutableDirectory(gameRoot, ["game.exe"], 2));

        // 联接点必须先删除，避免递归删除跟随到目标目录
        Directory.Delete(link);
    }

    /// <summary>
    /// 导入器与游戏目录相邻时应被找到。
    /// </summary>
    [Fact]
    public void FindImporterRoot_FindsImporterNextToGame()
    {
        var gamesRoot = _temp.CreateDirectory("Games");
        var gameRoot = _temp.CreateDirectory("Games", "Genshin Impact");
        var importerRoot = _temp.CreateDirectory("Games", "3dmigoto");
        _temp.CreateFile(Path.Combine("Games", "3dmigoto", "3DMigoto Loader.exe"));

        var probe = new GameInstallationProbe(new FakeGameDiscoveryEnvironment());
        var options = CreateOptions();

        Assert.Equal(importerRoot, probe.FindImporterRoot(gameRoot, options));
        Assert.Equal(gamesRoot, Path.GetDirectoryName(importerRoot));
    }

    /// <summary>
    /// 导入器位于 <c>%LOCALAPPDATA%\XXMI Launcher</c> 时也应被找到。
    /// </summary>
    [Fact]
    public void FindImporterRoot_FindsImporterInLauncherDirectory()
    {
        var localAppData = _temp.CreateDirectory("LocalAppData");
        var importerRoot = _temp.CreateDirectory("LocalAppData", "XXMI Launcher", "3dmigoto");
        _temp.CreateFile(Path.Combine("LocalAppData", "XXMI Launcher", "3dmigoto", "3DMigoto Loader.exe"));

        var probe = new GameInstallationProbe(new FakeGameDiscoveryEnvironment
        {
            LocalAppDataDirectory = localAppData
        });

        Assert.Equal(importerRoot, probe.FindImporterRoot(null, CreateOptions()));
    }

    /// <summary>
    /// 目录存在但没有导入器可执行文件时不返回结果。
    /// </summary>
    [Fact]
    public void FindImporterRoot_ReturnsNull_WhenExecutableMissing()
    {
        var gameRoot = _temp.CreateDirectory("Games", "Genshin Impact");
        _temp.CreateDirectory("Games", "3dmigoto");

        var probe = new GameInstallationProbe(new FakeGameDiscoveryEnvironment());

        Assert.Null(probe.FindImporterRoot(gameRoot, CreateOptions()));
        Assert.Null(probe.FindImporterRoot(null, CreateOptions()));
    }

    /// <summary>
    /// 只找到导入器时，应能通过其父目录反推游戏安装根。
    /// </summary>
    [Fact]
    public void FindInstallRootFromImporterRoot_FindsSiblingGameDirectory()
    {
        _temp.CreateDirectory("Games");
        var importerRoot = _temp.CreateDirectory("Games", "3dmigoto");
        _temp.CreateFile(Path.Combine("Games", "3dmigoto", "3DMigoto Loader.exe"));
        var gameRoot = _temp.CreateDirectory("Games", "Genshin Impact");
        _temp.CreateFile(Path.Combine("Games", "Genshin Impact", "GenshinImpact.exe"));

        var probe = new GameInstallationProbe(new FakeGameDiscoveryEnvironment());

        Assert.Equal(gameRoot, probe.FindInstallRootFromImporterRoot(importerRoot, CreateOptions()));
    }

    /// <summary>
    /// 导入器与游戏同目录时应直接命中。
    /// </summary>
    [Fact]
    public void FindInstallRootFromImporterRoot_ChecksImporterDirectoryFirst()
    {
        var gameRoot = _temp.CreateDirectory("Games", "Genshin Impact");
        _temp.CreateFile(Path.Combine("Games", "Genshin Impact", "GenshinImpact.exe"));
        _temp.CreateFile(Path.Combine("Games", "Genshin Impact", "3DMigoto Loader.exe"));

        var probe = new GameInstallationProbe(new FakeGameDiscoveryEnvironment());

        Assert.Equal(gameRoot, probe.FindInstallRootFromImporterRoot(gameRoot, CreateOptions()));
        Assert.Null(probe.FindInstallRootFromImporterRoot("   ", CreateOptions()));
    }

    /// <summary>
    /// 模组目录只在其真实存在时返回。
    /// </summary>
    [Fact]
    public void FindModsFolder_RequiresExistingDirectory()
    {
        var importerRoot = _temp.CreateDirectory("3dmigoto");

        Assert.Null(GameInstallationProbe.FindModsFolder(importerRoot, "Mods"));

        var modsFolder = _temp.CreateDirectory("3dmigoto", "Mods");

        Assert.Equal(modsFolder, GameInstallationProbe.FindModsFolder(importerRoot, "Mods"));
        Assert.Null(GameInstallationProbe.FindModsFolder(null, "Mods"));
        Assert.Null(GameInstallationProbe.FindModsFolder(importerRoot, "  "));
    }

    /// <summary>
    /// 规范化应去掉末尾分隔符并解析为绝对路径，无效输入返回 <c>null</c>。
    /// </summary>
    [Fact]
    public void Normalize_TrimsSeparatorAndRejectsInvalidInput()
    {
        var directory = _temp.CreateDirectory("Game");

        Assert.Equal(directory, GameInstallationProbe.Normalize(directory + Path.DirectorySeparatorChar));
        Assert.Equal(Path.GetFullPath("Game"), GameInstallationProbe.Normalize("Game"));
        Assert.Null(GameInstallationProbe.Normalize(null));
        Assert.Null(GameInstallationProbe.Normalize("   "));
    }

    /// <summary>
    /// 目录内文件匹配不区分大小写，空集合视为不匹配。
    /// </summary>
    [Fact]
    public void ContainsAnyFile_MatchesCaseInsensitively()
    {
        var directory = _temp.CreateDirectory("Game");
        _temp.CreateFile(Path.Combine("Game", "Game.exe"));

        Assert.True(GameInstallationProbe.ContainsAnyFile(directory, ["game.EXE"]));
        Assert.False(GameInstallationProbe.ContainsAnyFile(directory, ["other.exe"]));
        Assert.False(GameInstallationProbe.ContainsAnyFile(directory, []));
        Assert.False(GameInstallationProbe.ContainsAnyFile(Path.Combine(_temp.Root, "missing"), ["game.exe"]));
    }

    private static GameDiscoveryOptions CreateOptions() => new(
        SupportedGames.Genshin,
        ["GenshinImpact.exe"],
        ["Genshin Impact"],
        ["3dmigoto"],
        ["3DMigoto Loader.exe"],
        "Mods",
        4,
        ["Genshin Impact"],
        [],
        []);

    private static bool TryCreateJunction(string link, string target)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });

            if (process is null)
                return false;

            process.WaitForExit(10_000);
            return process.ExitCode == 0 && Directory.Exists(link);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }
}