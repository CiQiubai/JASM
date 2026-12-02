using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.Helpers;
using GIMI_ModManager.Core.Services.Localization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using System.Globalization;

namespace GIMI_ModManager.WinUI.Services;

/// <summary>
/// Application level facade over <see cref="IStringLocalizer"/>: keeps the current language in
/// <see cref="CultureInfo.CurrentUICulture"/> so every <see cref="IStringLocalizer"/> query resolves
/// against the language the user picked.
/// </summary>
public partial class Localizer : ILanguageLocalizer
{
    [Inject]
    public partial ILogger<Localizer> Logger { get; set; }

    [Inject]
    public partial IStringLocalizerFactory StringLocalizerFactory { get; set; }

    [Inject]
    public partial IResourceCatalog ResourceCatalog { get; set; }

    private IStringLocalizer? _localizer;
    private List<ILanguage> _availableLanguages = new();

    public ILanguage CurrentLanguage { get; private set; } = null!;
    public ILanguage FallbackLanguage { get; private set; } = null!;

    public IReadOnlyList<ILanguage> AvailableLanguages => _availableLanguages.AsReadOnly();

    public event EventHandler? LanguageChanged;

    public Task InitializeAsync()
    {
        _localizer = StringLocalizerFactory.Create(typeof(Localizer));

        _availableLanguages = ResourceCatalog.AvailableLanguages
            .Select(languageCode => (ILanguage)new Language(languageCode))
            .ToList();

        var cultureCode = CultureInfo.CurrentUICulture.Name.ToLowerInvariant();

        Logger.LogInformation("Current culture: {Culture}", cultureCode);

        return SetLanguage(cultureCode);
    }

    private Task SetLanguage(string languageCode)
    {
        var code = ResourceCatalog.AvailableLanguages.Contains(languageCode, StringComparer.OrdinalIgnoreCase)
            ? languageCode.ToLowerInvariant()
            : ResourceCatalog.DefaultLanguage;

        var culture = CultureInfo.GetCultureInfo(code);
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;

        CurrentLanguage = new Language(code);
        FallbackLanguage = new Language(ResourceCatalog.DefaultLanguage);

        Logger.LogDebug("Set language to {Culture}", code);

        LanguageChanged?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    public Task SetLanguageAsync(ILanguage language)
    {
        return SetLanguage(language.LanguageCode);
    }

    public Task SetLanguageAsync(string languageCode)
    {
        return CurrentLanguage.LanguageCode == languageCode ? Task.CompletedTask : SetLanguage(languageCode);
    }

    public string GetLocalizedString(string uid)
    {
        if (_localizer is null)
            return uid;

        var text = _localizer[uid];
        if (!text.ResourceNotFound)
            return text.Value;

        Logger.LogDebug("Uid {Uid} not found", uid);
        return uid;
    }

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