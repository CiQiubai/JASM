using GIMI_ModManager.Core.Contracts.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using System.Globalization;
using System.Xml.Linq;

namespace GIMI_ModManager.Core.Services.Localization;

/// <summary>
/// 基于 <see cref="IAppPathProvider.StringsDirectory"/> 下松散 <c>.resw</c> / <c>.resx</c> 文件的
/// <see cref="IStringLocalizerFactory"/>。文件保持松散而非嵌入资源，使用户可在部署后直接放入新的
/// <c>Strings/&lt;culture&gt;</c> 目录。
/// </summary>
/// <remarks>
/// <c>.resw</c> 是 ResX 架构的子集，因此同一个读取器即可处理两种格式。键约定沿用旧实现：
/// <c>Resources.*</c> 的键原样使用，其他文件会给键加上 <c>/FileName/</c> 前缀，
/// 并在位置 1 之后的第一个 <c>.</c> 处将 Uid 与依赖属性后缀分开。
/// </remarks>
public sealed class ReswStringLocalizerFactory : IStringLocalizerFactory, IResourceCatalog
{
    /// <summary>当当前 UI 区域性没有匹配资源时使用的默认区域性代码。</summary>
    public const string DefaultLanguageCode = "en-us";

    /// <summary>当前 UI 区域性缺少条目时优先回退的语言代码（中文）。</summary>
    public const string PreferredFallbackLanguageCode = "zh-cn";

    private const string DefaultResourceFileStem = "Resources";
    private static readonly string[] _supportedExtensions = [".resw", ".resx"];

    private static readonly IReadOnlyDictionary<string, IReadOnlyList<LocalizedResourceItem>> _emptyLanguage =
        new Dictionary<string, IReadOnlyList<LocalizedResourceItem>>(StringComparer.Ordinal);

    private readonly IAppPathProvider _pathProvider;
    private readonly ILogger<ReswStringLocalizerFactory> _logger;

    private Snapshot _snapshot;

    /// <summary>
    /// 创建工厂并在构造时加载一次资源快照。
    /// </summary>
    /// <param name="pathProvider">提供 Strings 目录路径的路径提供者。</param>
    /// <param name="logger">日志记录器。</param>
    public ReswStringLocalizerFactory(IAppPathProvider pathProvider, ILogger<ReswStringLocalizerFactory> logger)
    {
        _pathProvider = pathProvider;
        _logger = logger;
        _snapshot = Load();
    }

    /// <summary>默认语言代码。</summary>
    public string DefaultLanguage => DefaultLanguageCode;

    /// <summary>当前快照中可用的语言代码。</summary>
    public IReadOnlyList<string> AvailableLanguages => Volatile.Read(ref _snapshot).AvailableLanguages;

    /// <summary>创建基于本工厂快照的本地化器。</summary>
    public IStringLocalizer Create(Type resourceSource) => new ReswStringLocalizer(this);

    /// <summary>创建基于本工厂快照的本地化器。</summary>
    public IStringLocalizer Create(string baseName, string location) => new ReswStringLocalizer(this);

    /// <summary>
    /// 获取当前 UI 区域性下指定 Uid 的资源条目（不回退默认语言）。
    /// </summary>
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

    /// <summary>
    /// 重新加载资源并原子地替换快照。
    /// </summary>
    public void Reload() => Volatile.Write(ref _snapshot, Load());

    /// <summary>
    /// 获取指定 Uid 的本地化值；当前语言缺失时回退到默认语言，仍缺失则返回 <c>null</c>。
    /// 同一 Uid 有多个条目时取最后一个。
    /// </summary>
    internal string? GetLocalizedValue(string uid)
    {
        var snapshot = Volatile.Read(ref _snapshot);

        // 当前 UI 语言优先；缺失时先回退到首选语言（中文），最后回退到默认语言（英文）。
        if (ResolveLanguage(snapshot, includeDefaultLanguage: false) is { } language &&
            TryGetValue(snapshot, language, uid, out var value))
        {
            return value;
        }

        if (TryGetValue(snapshot, PreferredFallbackLanguageCode, uid, out value))
            return value;

        return TryGetValue(snapshot, DefaultLanguageCode, uid, out value) ? value : null;
    }

    // 尝试读取指定语言下 Uid 的最后一个条目。
    private static bool TryGetValue(Snapshot snapshot, string language, string uid, out string value)
    {
        if (snapshot.Languages.TryGetValue(language, out var items) &&
            items.TryGetValue(uid, out var localizedItems) &&
            localizedItems.Count > 0)
        {
            value = localizedItems[^1].Value;
            return true;
        }

        value = string.Empty;
        return false;
    }

    /// <summary>
    /// 获取全部本地化字符串；可选择是否合并默认语言中尚未覆盖的键。
    /// </summary>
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

        // 当前语言即默认语言时无需再补充，避免重复。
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

    // 依次尝试当前 UI 区域性及其父级区域性，找到第一个存在的语言；可选地回退到默认语言。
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

    // 从当前区域性逐级向上遍历父区域性，生成小写的候选语言代码（去重）。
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

    // 扫描 Strings 目录下的所有语言子目录，构建资源快照；确保默认语言始终存在。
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

    // 加载单个语言目录下的所有资源文件，按 Uid 聚合条目；读取失败的文件会被跳过并记录警告。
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

    // 仅枚举受支持的扩展名（.resw/.resx），并按文件名排序以保证加载顺序稳定。
    private static IEnumerable<string> EnumerateResourceFiles(string languageDirectory) =>
        Directory.EnumerateFiles(languageDirectory)
            .Where(file => _supportedExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
            .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase);

    // 解析单个 resw/resx 文件：Resources.* 文件的键不加前缀，其他文件加 /文件名/ 前缀。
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

    // 位置 0 的 '.' 可能是路径前缀的一部分，因此只有位置大于 1 的 '.' 才被视为 Uid 与属性名分隔符。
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

    /// <summary>
    /// 不可变的资源快照；重新加载时整体替换，通过 <see cref="Volatile"/> 读写保证并发安全。
    /// </summary>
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
