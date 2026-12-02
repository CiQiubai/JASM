using Microsoft.UI.Xaml;

namespace GIMI_ModManager.WinUI.Localization;

/// <summary>
/// Attached property that declares the resource key of a XAML element,
/// e.g. <c>l:Uids.Uid="/Settings/LanguageSelectorTitle.Text"</c>.
/// </summary>
public static class Uids
{
    public static readonly DependencyProperty UidProperty = DependencyProperty.RegisterAttached(
        "Uid",
        typeof(string),
        typeof(Uids),
        new PropertyMetadata(default(string)));

    /// <summary>
    /// Raised whenever XAML assigns <see cref="UidProperty"/> so <see cref="UidLocalizer"/> can track
    /// the element and localize it immediately.
    /// </summary>
    internal static event EventHandler<DependencyObject>? DependencyObjectUidSet;

    public static string GetUid(DependencyObject dependencyObject)
    {
        return (string)dependencyObject.GetValue(UidProperty);
    }

    public static void SetUid(DependencyObject dependencyObject, string uid)
    {
        dependencyObject.SetValue(UidProperty, uid);
        DependencyObjectUidSet?.Invoke(null, dependencyObject);
    }
}
