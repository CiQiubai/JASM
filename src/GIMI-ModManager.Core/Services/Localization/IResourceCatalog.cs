namespace GIMI_ModManager.Core.Services.Localization;

/// <summary>
/// Read-only view over the loose resource files under <c>Strings/</c>. The XAML localizer uses it to
/// apply every item that belongs to a Uid, while <see cref="ReswStringLocalizerFactory"/> uses the
/// same snapshot to serve <c>IStringLocalizer</c> lookups.
/// </summary>
public interface IResourceCatalog
{
    /// <summary>Language used when the current UI culture has no resources.</summary>
    string DefaultLanguage { get; }

    /// <summary>
    /// Language codes discovered on disk, lower-case and always containing
    /// <see cref="DefaultLanguage"/>.
    /// </summary>
    IReadOnlyList<string> AvailableLanguages { get; }

    /// <summary>
    /// Items registered for <paramref name="uid"/> in the current UI culture. Unlike
    /// <c>IStringLocalizer</c> this does not fall back to <see cref="DefaultLanguage"/>: a missing key
    /// leaves the XAML literal in place.
    /// </summary>
    IReadOnlyList<LocalizedResourceItem> GetItems(string uid);

    /// <summary>Re-reads every resource file and atomically replaces the cached snapshot.</summary>
    void Reload();
}
