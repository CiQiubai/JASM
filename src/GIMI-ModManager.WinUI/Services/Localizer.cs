using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.Helpers;
using GIMI_ModManager.Core.Services.Localization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using System.Globalization;

namespace GIMI_ModManager.WinUI.Services;

/// <summary>
/// 应用层级的 <see cref="IStringLocalizer"/> 封装：将当前语言写入
/// <see cref="CultureInfo.CurrentUICulture"/>，使每次 <see cref="IStringLocalizer"/> 查询
/// 都按用户选择的语言进行解析。
/// </summary>
public class Localizer : ILanguageLocalizer
{
    private readonly ILogger<Localizer> _logger;
    private readonly IStringLocalizerFactory _stringLocalizerFactory;
    private readonly IResourceCatalog _resourceCatalog;

    /// <summary>创建本地化器。</summary>
    /// <param name="logger">日志记录器。</param>
    /// <param name="stringLocalizerFactory">字符串本地化器工厂。</param>
    /// <param name="resourceCatalog">可用的资源目录。</param>
    public Localizer(ILogger<Localizer> logger, IStringLocalizerFactory stringLocalizerFactory,
        IResourceCatalog resourceCatalog)
    {
        _logger = logger;
        _stringLocalizerFactory = stringLocalizerFactory;
        _resourceCatalog = resourceCatalog;
    }

    private IStringLocalizer? _localizer;
    private List<ILanguage> _availableLanguages = new();

    /// <summary>当前使用的语言。</summary>
    public ILanguage CurrentLanguage { get; private set; } = null!;
    /// <summary>回退语言（资源目录的默认语言）。</summary>
    public ILanguage FallbackLanguage { get; private set; } = null!;

    /// <summary>所有可用语言。</summary>
    public IReadOnlyList<ILanguage> AvailableLanguages => _availableLanguages.AsReadOnly();

    /// <summary>当前语言发生变化时触发。</summary>
    public event EventHandler? LanguageChanged;

    /// <summary>初始化本地化器，并根据系统区域设置确定初始语言。</summary>
    public Task InitializeAsync()
    {
        _localizer = _stringLocalizerFactory.Create(typeof(Localizer));

        _availableLanguages = _resourceCatalog.AvailableLanguages
            .Select(languageCode => (ILanguage)new Language(languageCode))
            .ToList();

        var cultureCode = CultureInfo.CurrentUICulture.Name.ToLowerInvariant();

        _logger.LogInformation("Current culture: {Culture}", cultureCode);

        return SetLanguage(cultureCode);
    }

    // 语言不在可用列表中时回退到资源目录的默认语言（中文）
    private Task SetLanguage(string languageCode)
    {
        var code = _resourceCatalog.AvailableLanguages.Contains(languageCode, StringComparer.OrdinalIgnoreCase)
            ? languageCode.ToLowerInvariant()
            : _resourceCatalog.DefaultLanguage;

        var culture = CultureInfo.GetCultureInfo(code);
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;

        CurrentLanguage = new Language(code);
        FallbackLanguage = new Language(_resourceCatalog.DefaultLanguage);

        _logger.LogDebug("Set language to {Culture}", code);

        LanguageChanged?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    /// <summary>切换到指定语言。</summary>
    /// <param name="language">目标语言。</param>
    public Task SetLanguageAsync(ILanguage language)
    {
        return SetLanguage(language.LanguageCode);
    }

    /// <summary>切换到指定语言代码；若已是当前语言则不做任何处理。</summary>
    /// <param name="languageCode">目标语言代码。</param>
    public Task SetLanguageAsync(string languageCode)
    {
        return CurrentLanguage.LanguageCode == languageCode ? Task.CompletedTask : SetLanguage(languageCode);
    }

    /// <summary>根据资源 UID 获取本地化字符串；未找到时返回 UID 本身。</summary>
    /// <param name="uid">资源唯一标识。</param>
    /// <returns>本地化后的文本，或未找到时的 UID。</returns>
    public string GetLocalizedString(string uid)
    {
        if (_localizer is null)
            return uid;

        var text = _localizer[uid];
        if (!text.ResourceNotFound)
            return text.Value;

        _logger.LogDebug("Uid {Uid} not found", uid);
        return uid;
    }

    /// <summary>根据资源 UID 获取本地化字符串，未找到时返回指定的默认值。</summary>
    /// <param name="uid">资源唯一标识。</param>
    /// <param name="defaultValue">资源未找到时的回退值。</param>
    /// <param name="useUidAsDefaultValue">为 <see langword="true"/> 时以 UID 作为回退值，不能与 <paramref name="defaultValue"/> 同时设置。</param>
    /// <returns>本地化文本，或回退值。</returns>
    public string? GetLocalizedStringOrDefault(string uid, string? defaultValue = null,
        bool? useUidAsDefaultValue = null)
    {
        if (useUidAsDefaultValue == true && !defaultValue.IsNullOrEmpty())
            throw new ArgumentException(
                $"{nameof(defaultValue)} and {nameof(useUidAsDefaultValue)} cannot be set at the same time");

        if (_localizer is null)
            return useUidAsDefaultValue == true ? uid : defaultValue;

        var text = _localizer[uid];
        if (text.ResourceNotFound || string.IsNullOrWhiteSpace(text.Value))
            return useUidAsDefaultValue == true ? uid : defaultValue;

        return text.Value;
    }
}