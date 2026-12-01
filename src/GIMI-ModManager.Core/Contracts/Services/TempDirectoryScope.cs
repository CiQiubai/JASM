namespace GIMI_ModManager.Core.Contracts.Services;

/// <summary>
/// A scratch directory returned by <see cref="IAppPathProvider.CreateTempDirectory"/>. Disposing it
/// deletes the directory and everything under it, so scoped work can write
/// <c>using var scratch = pathProvider.CreateTempDirectory();</c>. The members call sites use most
/// are forwarded from <see cref="DirectoryInfo"/>, and the scope converts to one implicitly.
/// </summary>
public sealed class TempDirectoryScope : IDisposable
{
    private int _disposed;

    internal TempDirectoryScope(string path)
    {
        DirectoryInfo = new DirectoryInfo(path);
        DirectoryInfo.Create();
    }

    public DirectoryInfo DirectoryInfo { get; }

    public string FullName => DirectoryInfo.FullName;

    public string Name => DirectoryInfo.Name;

    public DirectoryInfo? Parent => DirectoryInfo.Parent;

    public bool Exists => DirectoryInfo.Exists;

    public static implicit operator DirectoryInfo(TempDirectoryScope scope) => scope.DirectoryInfo;

    /// <summary>
    /// Deletes the directory and everything under it. Deletion is best effort: files may still be
    /// locked by another process, and the temp root is cleaned up on shutdown anyway.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
            return;

        try
        {
            if (Directory.Exists(FullName))
                DirectoryInfo.Delete(recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
