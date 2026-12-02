using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.Services.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Documents;
using System.Reflection;

namespace GIMI_ModManager.WinUI.Localization;

/// <summary>
/// Applies the values of <see cref="Uids.UidProperty"/> to the targeted dependency property and
/// replays every tracked element when the language changes.
/// </summary>
public sealed class UidLocalizer : IDisposable
{
    private static readonly Dictionary<Type, Action<DependencyObject, string>> _defaultActions = new()
    {
        [typeof(Run)] = (target, value) => ((Run)target).Text = value,
        [typeof(Span)] = (target, value) => SetInlineText((Span)target, value),
        [typeof(Bold)] = (target, value) => SetInlineText((Bold)target, value),
        [typeof(Hyperlink)] = (target, value) => SetInlineText((Hyperlink)target, value)
    };

    private readonly IResourceCatalog _resourceCatalog;
    private readonly ILanguageLocalizer _languageLocalizer;
    private readonly ILogger<UidLocalizer> _logger;
    private readonly DependencyObjectWeakReferences _references = new();

    public UidLocalizer(
        IResourceCatalog resourceCatalog,
        ILanguageLocalizer languageLocalizer,
        ILogger<UidLocalizer> logger)
    {
        _resourceCatalog = resourceCatalog;
        _languageLocalizer = languageLocalizer;
        _logger = logger;

        Uids.DependencyObjectUidSet += OnDependencyObjectUidSet;
        _languageLocalizer.LanguageChanged += OnLanguageChanged;
    }

    public int TrackedObjectsCount => _references.Count;

    private void OnDependencyObjectUidSet(object? sender, DependencyObject dependencyObject)
    {
        _references.Add(dependencyObject);
        LocalizeDependencyObject(dependencyObject);
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        foreach (var dependencyObject in _references.GetAliveDependencyObjects())
            LocalizeDependencyObject(dependencyObject);
    }

    private void LocalizeDependencyObject(DependencyObject dependencyObject)
    {
        if (Uids.GetUid(dependencyObject) is not { Length: > 0 } uidSource)
        {
            _logger.LogWarning("DependencyObject does not have Uid. [Type: {Type}]", dependencyObject.GetType());
            return;
        }

        var uid = uidSource;
        string? uidDependencyPropertyName = null;

        if (uidSource.Split('.') is { Length: 2 } splitResult)
        {
            uid = splitResult[0];
            uidDependencyPropertyName = splitResult[1] + "Property";
        }

        var items = _resourceCatalog.GetItems(uid);
        if (items.Count == 0)
        {
            _logger.LogWarning(
                "DependencyObject does not have Uid in the dictionary. [Type: {Type} Uid: {Uid}]",
                dependencyObject.GetType(),
                uid);
            return;
        }

        foreach (var item in items)
        {
            LocalizeDependencyObject(
                dependencyObject,
                uidDependencyPropertyName ?? item.DependencyPropertyName,
                item.Value);
        }
    }

    private void LocalizeDependencyObject(
        DependencyObject dependencyObject,
        string dependencyPropertyName,
        string value)
    {
        if (GetDependencyProperty(dependencyObject, dependencyPropertyName) is { } dependencyProperty)
        {
            SetDependencyPropertyValue(dependencyObject, dependencyProperty, value);
            return;
        }

        if (_defaultActions.TryGetValue(dependencyObject.GetType(), out var action))
            action(dependencyObject, value);
    }

    private static void SetDependencyPropertyValue(
        DependencyObject dependencyObject,
        DependencyProperty dependencyProperty,
        string value)
    {
        if (dependencyObject.GetValue(dependencyProperty)?.GetType() is { IsEnum: true } propertyType &&
            Enum.TryParse(propertyType, value, out var enumValue))
        {
            dependencyObject.SetValue(dependencyProperty, enumValue);
            return;
        }

        dependencyObject.SetValue(dependencyProperty, value);
    }

    private static DependencyProperty? GetDependencyProperty(
        DependencyObject dependencyObject,
        string dependencyPropertyName)
    {
        var type = dependencyObject.GetType();

        if (type.GetProperty(
                dependencyPropertyName,
                BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy) is { } propertyInfo &&
            propertyInfo.GetValue(null) is DependencyProperty property)
        {
            return property;
        }

        if (type.GetField(
                dependencyPropertyName,
                BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy) is { } fieldInfo &&
            fieldInfo.GetValue(null) is DependencyProperty field)
        {
            return field;
        }

        if (dependencyPropertyName.Split('.') is not { Length: 2 } splitResult)
            return null;

        var attachedPropertyName = splitResult[1];

        foreach (var attachedPropertyType in GetTypesFromName(splitResult[0]))
        {
            if (attachedPropertyType.GetProperty(attachedPropertyName)?.GetValue(null) is DependencyProperty
                dependencyProperty)
            {
                return dependencyProperty;
            }
        }

        return null;
    }

    private static IReadOnlyList<Type> GetTypesFromName(string name)
    {
        var result = new List<Type>();

        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type[] types;

            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException exception)
            {
                types = exception.Types.OfType<Type>().ToArray();
            }
            catch (Exception)
            {
                continue;
            }

            foreach (var type in types)
            {
                if (type.Name == name)
                    result.Add(type);
            }
        }

        return result;
    }

    private static void SetInlineText(Span span, string value)
    {
        span.Inlines.Clear();
        span.Inlines.Add(new Run { Text = value });
    }

    public void Dispose()
    {
        Uids.DependencyObjectUidSet -= OnDependencyObjectUidSet;
        _languageLocalizer.LanguageChanged -= OnLanguageChanged;
    }
}
