using JASM.ModManager.Core.Contracts.Services;

namespace JASM.ModManager.Core.Services;

/// <summary>
/// <see cref="IAppPathProvider"/> 的默认实现。所有路径在构造时一次性解析完成，
/// 因此单个实例可在整个进程生命周期内共享。
/// </summary>
public sealed class AppPathProvider : IAppPathProvider
{
    public const string TempFolderName = "JASM_TMP";
    public const string LogFolderName = "logs";

    /// <summary>
    /// 供无法接收依赖注入的代码（静态模型属性、无参构造等）使用的默认提供者。
    /// 它不会附加调试版本的临时目录后缀；通过依赖注入使用的调用方应从组合根获取已配置的单例。
    /// </summary>
    public static AppPathProvider Default { get; } = new();

    /// <summary>
    /// 创建路径提供者。未显式指定时，根目录取应用基目录，临时目录取系统临时目录下的 <see cref="TempFolderName"/>。
    /// </summary>
    /// <param name="rootDirectory">可选的程序根目录，默认为 <see cref="AppContext.BaseDirectory"/>。</param>
    /// <param name="tempDirectory">可选的临时目录，默认为系统临时目录下的 JASM_TMP 子目录。</param>
    public AppPathProvider(string? rootDirectory = null, string? tempDirectory = null)
    {
        RootDirectory = rootDirectory ?? AppContext.BaseDirectory;
        AssetsDirectory = Path.Combine(RootDirectory, "Assets");
        StringsDirectory = Path.Combine(RootDirectory, "Strings");
        SystemTempDirectory = Path.GetTempPath();
        TempDirectory = tempDirectory ?? Path.Combine(SystemTempDirectory, TempFolderName);
        LogsDirectory = Path.Combine(RootDirectory, LogFolderName);
        LogFilePath = Path.Combine(LogsDirectory, "log.txt");
    }

    /// <summary>程序根目录。</summary>
    public string RootDirectory { get; }

    /// <summary>资源文件目录（根目录下的 Assets）。</summary>
    public string AssetsDirectory { get; }

    /// <summary>字符串资源目录（根目录下的 Strings）。</summary>
    public string StringsDirectory { get; }

    /// <summary>本应用使用的临时文件目录。</summary>
    public string TempDirectory { get; }

    /// <summary>操作系统临时目录。</summary>
    public string SystemTempDirectory { get; }

    /// <summary>日志目录（根目录下的 logs）。</summary>
    public string LogsDirectory { get; }

    /// <summary>日志文件完整路径（logs 目录下的 log.txt）。</summary>
    public string LogFilePath { get; }

    /// <summary>获取指定游戏对应的资源目录。</summary>
    /// <param name="game">游戏标识。</param>
    public string GetGameAssetsDirectory(string game) => Path.Combine(AssetsDirectory, "Games", game);

    /// <summary>
    /// 在临时目录下创建一个以随机 GUID 命名的子目录，并返回可自动清理的作用域对象。
    /// </summary>
    public TempDirectoryScope CreateTempDirectory() =>
        new(Path.Combine(TempDirectory, Guid.NewGuid().ToString("N")));
}
