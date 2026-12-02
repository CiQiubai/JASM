namespace GIMI_ModManager.Core.Contracts.Services;

/// <summary>
/// 解析 JASM 运行时读写的各类目录。在组合根中注册一次，
/// 以便测试和调试版本可以指向自己的根目录，而不是安装布局。
/// </summary>
public interface IAppPathProvider
{
    /// <summary>应用程序二进制文件所在目录。</summary>
    string RootDirectory { get; }

    /// <summary>随可执行文件一同发布的静态资源目录。</summary>
    string AssetsDirectory { get; }

    /// <summary>供 <see cref="ILanguageLocalizer"/> 使用的语言词典目录。</summary>
    string StringsDirectory { get; }

    /// <summary>JASM 创建的所有临时目录的根目录，程序关闭时会被删除。</summary>
    string TempDirectory { get; }

    /// <summary>操作系统临时目录。7-Zip 先将拖入的压缩包解压到这里，再由 JASM 复制。</summary>
    string SystemTempDirectory { get; }

    /// <summary>文件日志输出的目录。</summary>
    string LogsDirectory { get; }

    /// <summary>日志与通知窗口共用的日志文件路径。</summary>
    string LogFilePath { get; }

    /// <summary>包含 <paramref name="game"/> 对应 <c>game.json</c> 与游戏资源的目录。</summary>
    string GetGameAssetsDirectory(string game);

    /// <summary>
    /// 在 <see cref="TempDirectory"/> 下创建并返回一个新的空目录。返回的
    /// <see cref="TempDirectoryScope"/> 释放时会自动删除该目录，因此可使用
    /// <c>using var scratch = pathProvider.CreateTempDirectory();</c> 限定临时目录的生命周期。
    /// </summary>
    TempDirectoryScope CreateTempDirectory();
}
