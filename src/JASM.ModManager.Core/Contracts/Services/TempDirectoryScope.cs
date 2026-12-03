namespace JASM.ModManager.Core.Contracts.Services;

/// <summary>
/// 由 <see cref="IAppPathProvider.CreateTempDirectory"/> 返回的临时目录作用域。释放时会删除该目录及其下所有内容，
/// 因此可使用 <c>using var scratch = pathProvider.CreateTempDirectory();</c> 限定临时目录的生命周期。
/// 常用成员直接转发到 <see cref="DirectoryInfo"/>，并支持隐式转换。
/// </summary>
public sealed class TempDirectoryScope : IDisposable
{
    private int _disposed;

    /// <summary>
    /// 创建并立即创建磁盘上的临时目录。
    /// </summary>
    /// <param name="path">临时目录路径。</param>
    internal TempDirectoryScope(string path)
    {
        DirectoryInfo = new DirectoryInfo(path);
        DirectoryInfo.Create();
    }

    /// <summary>
    /// 底层目录信息。
    /// </summary>
    public DirectoryInfo DirectoryInfo { get; }

    /// <summary>
    /// 目录完整路径。
    /// </summary>
    public string FullName => DirectoryInfo.FullName;

    /// <summary>
    /// 目录名。
    /// </summary>
    public string Name => DirectoryInfo.Name;

    /// <summary>
    /// 父目录。
    /// </summary>
    public DirectoryInfo? Parent => DirectoryInfo.Parent;

    /// <summary>
    /// 目录是否存在。
    /// </summary>
    public bool Exists => DirectoryInfo.Exists;

    /// <summary>
    /// 隐式转换为底层的 <see cref="DirectoryInfo"/>。
    /// </summary>
    public static implicit operator DirectoryInfo(TempDirectoryScope scope) => scope.DirectoryInfo;

    /// <summary>
    /// 删除目录及其下所有内容。删除为尽力而为：文件可能仍被其他进程占用，
    /// 且临时根目录在程序关闭时也会被清理。
    /// </summary>
    public void Dispose()
    {
        // 原子地将状态置为已释放，保证重复 Dispose 时只删除一次。
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
            return;

        try
        {
            if (Directory.Exists(FullName))
                DirectoryInfo.Delete(recursive: true);
        }
        catch (IOException)
        {
            // 文件仍被占用：忽略，交由退出时的临时目录清理。
        }
        catch (UnauthorizedAccessException)
        {
            // 无权限删除：忽略，交由退出时的临时目录清理。
        }
    }
}
