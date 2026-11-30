namespace GIMI_ModManager.Core.Services;

/// <summary>
/// Folder layout for <see cref="LocalSettingsService"/>. Tests supply a temporary
/// <see cref="ApplicationDataRoot"/> so they never read or write the real user profile.
/// </summary>
public sealed class LocalSettingsServiceOptions
{
    /// <summary>
    /// Root of the JASM application data. Defaults to <c>%LocalAppData%\JASM</c>.
    /// </summary>
    public string ApplicationDataRoot { get; init; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JASM");

    /// <summary>
    /// Appended to the data folder and to the app-scoped settings file name. Debug builds pass
    /// <c>_Debug</c> so a development build never shares state with an installed copy.
    /// </summary>
    public string FolderSuffix { get; init; } = string.Empty;
}
