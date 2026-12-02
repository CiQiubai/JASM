using GIMI_ModManager.Core.Contracts.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using System.Globalization;
using System.Xml.Linq;

namespace GIMI_ModManager.Core.Services.Localization;

/// <summary>
/// <see cref="IStringLocalizerFactory"/> backed by the loose <c>.resw</c> / <c>.resx</c> files under
/// <see cref="IAppPathProvider.StringsDirectory"/>. Keeping the files loose instead of embedding them
/// is what lets users drop in a new <c>Strings/&lt;culture&gt;</c> folder after deployment.
/// </summary>
/// <remarks>
/// <c>.resw</c> files are a subset of the ResX schema, so one reader handles both formats. The key
/// conventions match the previous implementation: <c>Resources.*</c> keys are used verbatim, other
/// files prefix their keys with <c>/FileName/</c>, and the first <c>.</c> after position 1 splits the
/// Uid from the dependency property suffix.
/// </remarks>
public sealed class ReswStringLocalizerFactory : IStringLocalizerFactory, IResourceCatalog
{
    /// <summary>Culture whose resources are used when the current UI culture has no match.</summary>
    public const string DefaultLanguageCode = "en-us";

    private const string DefaultResourceFileStem = "Resources";
    private static readonly string[] _supportedExtensions = [".resw", ".resx"];

    private static readonly IReadOnlyDictionary<string, IReadOnlyList<LocalizedResourceItem>> _emptyLanguage =
        new Dictionary<string, IReadOnlyList<LocalizedResourceItem>>(StringComparer.Ordinal);

    private readonly IAppPathProvider _pathProvider;
    private readonly ILogger<ReswStringLocalizerFactory> _logger;

    private Snapshot _snapshot;

    public ReswStringLocalizerFactory(IAppPathProvider pathProvider, ILogger<ReswStringLocalizerFactory> logger)
    {
        _pathProvider = pathProvider;
        _logger = logger;
        _snapshot = Load();
    }

    public string DefaultLanguage => DefaultLanguageCode;

    public IReadOnlyList<string> AvailableLanguages => Volatile.Read(ref _snapshot).AvailableLanguages;

    public IStringLocalizer Create(Type resourceSource) => new ReswStringLocalizer(this);

    public IStringLocalizer Create(string baseName, string location) => new ReswStringLocalizer(this);

    public IReadOnlyList<LocalizedResourceItem> GetItems(string uid)
    {
        ArgumentNullException.ThrowIfNull(uid);

        var snapshot = Volatile.Read(ref _snapshot);
        var language = ResolveLanguage(snapshot, includeDefaultLanguage: false);
        if (language is null)
            return Array.Empty<LocalizedResourceItem>();

        return snapshot.Languages[language].TryGetValue(uid, out var items)
            ? items
            : Array.Empty<LocalizedResourceItem>();
    }

    public void Reload() => Volatile.Write(ref _snapshot, Load());

    internal string? GetLocalizedValue(string uid)
    {
        var snapshot = Volatile.Read(ref _snapshot);
        var language = ResolveLanguage(snapshot, includeDefaultLanguage: false);

        if (language is not null &&
            snapshot.Languages[language].TryGetValue(uid, out var items) &&
            items.Count > 0)
        {
            return items[^1].Value;
        }

        return snapshot.Languages.TryGetValue(DefaultLanguageCode, out var defaultLanguage) &&
               defaultLanguage.TryGetValue(uid, out var defaultItems) &&
               defaultItems.Count > 0
            ? defaultItems[^1].Value
            : null;
    }

    internal IReadOnlyList<LocalizedString> GetAllStrings(bool includeParentCultures)
    {
        var snapshot = Volatile.Read(ref _snapshot);
        var language = ResolveLanguage(snapshot, includeDefaultLanguage: true);
        if (language is null)
            return Array.Empty<LocalizedString>();

        var result = new List<LocalizedString>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var pair in snapshot.Languages[language])
        {
            if (pair.Value.Count == 0 || !seen.Add(pair.Key))
                continue;

            result.Add(new LocalizedString(pair.Key, pair.Value[^1].Value));
        }

        if (!includeParentCultures || language == DefaultLanguageCode)
            return result;

        foreach (var pair in snapshot.Languages[DefaultLanguageCode])
        {
            if (pair.Value.Count == 0 || !seen.Add(pair.Key))
                continue;

            result.Add(new LocalizedString(pair.Key, pair.Value[^1].Value));
        }

        return result;
    }

    private static string? ResolveLanguage(Snapshot snapshot, bool includeDefaultLanguage)
    {
        foreach (var candidate in GetCultureCandidates(CultureInfo.CurrentUICulture))
        {
            if (snapshot.Languages.ContainsKey(candidate))
                return candidate;
        }

        if (includeDefaultLanguage && snapshot.Languages.ContainsKey(DefaultLanguageCode))
            return DefaultLanguageCode;

        return null;
    }

    private static IEnumerable<string> GetCultureCandidates(CultureInfo culture)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var current = culture;

        while (current is not null && !string.IsNullOrEmpty(current.Name))
        {
            var name = current.Name.ToLowerInvariant();
            if (!seen.Add(name))
                yield break;

            yield return name;
            current = current.Parent;
        }
    }

    private Snapshot Load()
    {
        var stringsDirectory = _pathProvider.StringsDirectory;
        var languages = new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<LocalizedResourceItem>>>(
            StringComparer.OrdinalIgnoreCase);
        var languageOrder = new List<string>();

        if (!Directory.Exists(stringsDirectory))
        {
            _logger.LogWarning(
                "Strings directory {Directory} does not exist; only the default language will be available",
                stringsDirectory);
        }
        else
        {
            foreach (var languageDirectory in Directory.EnumerateDirectories(stringsDirectory))
            {
                var languageCode = Path.GetFileName(languageDirectory).ToLowerInvariant();
                if (string.IsNullOrWhiteSpace(languageCode))
                    continue;

                languages[languageCode] = LoadLanguage(languageCode, languageDirectory);
                if (!languageOrder.Contains(languageCode, StringComparer.OrdinalIgnoreCase))
                    languageOrder.Add(languageCode);
            }
        }

        if (!languages.ContainsKey(DefaultLanguageCode))
        {
            languages[DefaultLanguageCode] = _emptyLanguage;
            languageOrder.Insert(0, DefaultLanguageCode);
        }

        return new Snapshot(languages, languageOrder.AsReadOnly());
    }

    private IReadOnlyDictionary<string, IReadOnlyList<LocalizedResourceItem>> LoadLanguage(
        string languageCode,
        string languageDirectory)
    {
        var itemsByUid = new Dictionary<string, List<LocalizedResourceItem>>(StringComparer.Ordinal);

        foreach (var filePath in EnumerateResourceFiles(languageDirectory))
        {
            try
            {
                foreach (var item in ReadItems(filePath))
                {
                    if (!itemsByUid.TryGetValue(item.Uid, out var items))
                        itemsByUid[item.Uid] = items = new List<LocalizedResourceItem>();

                    items.Add(item);
                }
            }
            catch (Exception exception)
            {
                _logger.LogWarning(
                    exception,
                    "Skipping unreadable localization file {File} in language {Language}",
                    filePath,
                    languageCode);
            }
        }

        var result = new Dictionary<string, IReadOnlyList<LocalizedResourceItem>>(
            itemsByUid.Count,
            StringComparer.Ordinal);

        foreach (var pair in itemsByUid)
            result[pair.Key] = pair.Value.AsReadOnly();

        return result;
    }

    private static IEnumerable<string> EnumerateResourceFiles(string languageDirectory) =>
        Directory.EnumerateFiles(languageDirectory)
            .Where(file => _supportedExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
            .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase);

    private static IEnumerable<LocalizedResourceItem> ReadItems(string filePath)
    {
        var document = XDocument.Load(filePath, LoadOptions.PreserveWhitespace);
        if (document.Root is null)
            yield break;

        var sourceName = Path.GetFileNameWithoutExtension(filePath);
        var prefix = string.Equals(sourceName, DefaultResourceFileStem, StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : $"/{sourceName}/";

        foreach (var data in document.Root.Elements("data"))
        {
            if (data.Attribute("name")?.Value is not { Length: > 0 } name)
                continue;

            var value = data.Element("value")?.Value ?? string.Empty;
            yield return CreateItem(prefix + name, value);
        }
    }

    internal static LocalizedResourceItem CreateItem(string name, string value)
    {
        var separatorIndex = name.IndexOf('.');
        return separatorIndex > 1
            ? new LocalizedResourceItem(
                name[..separatorIndex],
                string.Concat(name.AsSpan(separatorIndex + 1), "Property"),
                value)
            : new LocalizedResourceItem(name, string.Empty, value);
    }

    private sealed class Snapshot
    {
        public Snapshot(
            IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<LocalizedResourceItem>>> languages,
            IReadOnlyList<string> availableLanguages)
        {
            Languages = languages;
            AvailableLanguages = availableLanguages;
        }

        public IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<LocalizedResourceItem>>> Languages
        {
            get;
        }

        public IReadOnlyList<string> AvailableLanguages { get; }
    }
}
