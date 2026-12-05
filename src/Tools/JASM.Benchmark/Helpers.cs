using JASM.ModManager.Core.Services;

namespace JASM.Benchmark;

/// <summary>
/// 基准测试项目使用的路径查找辅助方法。
/// </summary>
public static class Helpers
{
    private const string SolutionFile = "JASM.ModManager.sln";


    /// <summary>
    /// 从当前工作目录逐级向上查找包含解决方案文件的目录，即开发项目根目录。
    /// </summary>
    /// <exception cref="DirectoryNotFoundException">已到达根目录仍未找到解决方案文件时抛出。</exception>
    public static DirectoryInfo GetDevProjectSrcFolder()
    {
        DirectoryInfo currentDir = new DirectoryInfo(Directory.GetCurrentDirectory());

        DirectoryInfo? devProjectFolder = null;

        while (true)
        {
            if (currentDir.GetFiles(SolutionFile).Length != 0)
            {
                devProjectFolder = currentDir;
                break;
            }

            currentDir = currentDir.Parent ?? throw new DirectoryNotFoundException("Could not find the project folder.");
        }

        return devProjectFolder;
    }

    /// <summary>
    /// 获取指定游戏的资源目录（位于 WinUI 项目的 Assets\Games 下）。
    /// </summary>
    /// <param name="game">游戏名称，用作目录名。</param>
    /// <exception cref="DirectoryNotFoundException">资源目录不存在时抛出。</exception>
    public static DirectoryInfo GetGamesFolder(string game)
    {
        var devProjectFolder = GetDevProjectSrcFolder();

        var assetsFolder = new DirectoryInfo(Path.Combine(devProjectFolder.FullName, "JASM.ModManager.WinUI", "Assets",
            "Games", game));

        if (!assetsFolder.Exists)
            throw new DirectoryNotFoundException($"Could not find the game folder for {game}");

        return assetsFolder;
    }

    /// <summary>
    /// 在系统临时目录下创建一个新的临时文件夹。
    /// </summary>
    public static DirectoryInfo GetTmpFolder()
    {
        return AppPathProvider.Default.CreateTempDirectory();
    }
}