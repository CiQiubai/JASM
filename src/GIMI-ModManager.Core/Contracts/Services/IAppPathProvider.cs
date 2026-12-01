namespace GIMI_ModManager.Core.Contracts.Services;

/// <summary>
/// Resolves the directories JASM reads and writes at runtime. Registered once in the composition root
/// so tests and debug builds can point at their own roots instead of the installed layout.
/// </summary>
public interface IAppPathProvider
{
    /// <summary>Directory the application binaries live in.</summary>
    string RootDirectory { get; }

    /// <summary>Static assets shipped next to the executable.</summary>
    string AssetsDirectory { get; }

    /// <summary>Language dictionaries consumed by <see cref="ILanguageLocalizer"/>.</summary>
    string StringsDirectory { get; }

    /// <summary>Root of every scratch directory JASM creates. Deleted on shutdown.</summary>
    string TempDirectory { get; }

    /// <summary>OS temp directory. 7-Zip extracts dragged archives here before JASM copies them.</summary>
    string SystemTempDirectory { get; }

    /// <summary>Directory the file logger writes to.</summary>
    string LogsDirectory { get; }

    /// <summary>Path of the file the logger and the notification window use.</summary>
    string LogFilePath { get; }

    /// <summary>Directory holding <c>game.json</c> and the game assets for <paramref name="game"/>.</summary>
    string GetGameAssetsDirectory(string game);

    /// <summary>
    /// Creates and returns a new, empty directory under <see cref="TempDirectory"/>. The result is a
    /// <see cref="DirectoryInfo"/> that deletes itself when disposed, so scoped work can write
    /// <c>using var scratch = pathProvider.CreateTempDirectory();</c>.
    /// </summary>
    TempDirectoryScope CreateTempDirectory();
}
