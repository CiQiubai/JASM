using Microsoft.Extensions.Localization;
using System.Globalization;

namespace GIMI_ModManager.Core.Services.Localization;

/// <summary>
/// <see cref="IStringLocalizer"/> that resolves names against the snapshot owned by
/// <see cref="ReswStringLocalizerFactory"/>.
/// </summary>
public sealed class ReswStringLocalizer : IStringLocalizer
{
    private readonly ReswStringLocalizerFactory _factory;

    internal ReswStringLocalizer(ReswStringLocalizerFactory factory) => _factory = factory;

    public LocalizedString this[string name]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(name);

            return _factory.GetLocalizedValue(name) is { } value
                ? new LocalizedString(name, value)
                : new LocalizedString(name, name, resourceNotFound: true);
        }
    }

    public LocalizedString this[string name, params object[] arguments]
    {
        get
        {
            var localized = this[name];
            return localized.ResourceNotFound
                ? localized
                : new LocalizedString(name, string.Format(CultureInfo.CurrentCulture, localized.Value, arguments));
        }
    }

    public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) =>
        _factory.GetAllStrings(includeParentCultures);
}
