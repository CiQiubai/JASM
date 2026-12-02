namespace GIMI_ModManager.Core.Services.Localization;

/// <summary>
/// One entry from a language resource file. <see cref="Uid"/> is the key with the property suffix
/// removed, and <see cref="DependencyPropertyName"/> is the XAML dependency property the value is
/// applied to (for example <c>TextProperty</c> for a key named <c>Title.Text</c>). It is empty when
/// the key has no property suffix.
/// </summary>
public sealed record LocalizedResourceItem(string Uid, string DependencyPropertyName, string Value);
