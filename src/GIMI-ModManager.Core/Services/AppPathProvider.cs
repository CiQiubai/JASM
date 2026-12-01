using GIMI_ModManager.Core.Contracts.Services;

namespace GIMI_ModManager.Core.Services;

/// <summary>
/// Default <see cref="IAppPathProvider"/>. Paths are resolved once at construction, so a single
/// instance can be shared for the lifetime of the process.
/// </summary>
public sealed class AppPathProvider : IAppPathProvider
{
    public const string TempFolderName = "JASM_TMP";
    public const string LogFolderName = "logs";

    /// <summary>
    /// Provider for code that cannot take a dependency (static model properties, parameterless
    /// construction). It never carries the debug-build temp suffix; DI consumers receive the
    /// configured singleton from the composition root instead.
    /// </summary>
    public static AppPathProvider Default { get; } = new();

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

    public string RootDirectory { get; }
    public string AssetsDirectory { get; }
    public string StringsDirectory { get; }
    public string TempDirectory { get; }
    public string SystemTempDirectory { get; }
    public string LogsDirectory { get; }
    public string LogFilePath { get; }

    public string GetGameAssetsDirectory(string game) => Path.Combine(AssetsDirectory, "Games", game);

    public DirectoryInfo CreateTempDirectory()
    {
        var directory = new DirectoryInfo(Path.Combine(TempDirectory, Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(directory.FullName);
        return directory;
    }
}
