using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.Services.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Documents;
using System.Reflection;

namespace GIMI_ModManager.WinUI.Localization;

/// <summary>
/// 将 <see cref="Uids.UidProperty"/> 指向的资源值应用到目标依赖属性上，
/// 并在语言切换时重新为所有被跟踪的元素应用本地化文本。
/// </summary>
public sealed class UidLocalizer : IDisposable
{
    // 内联元素（Run/Span 等）的文本不是依赖属性，需要用专用赋值方式处理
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

    /// <summary>
    /// 创建本地化器并订阅 Uid 赋值与语言切换事件。
    /// </summary>
    /// <param name="resourceCatalog">提供资源项的资源目录。</param>
    /// <param name="languageLocalizer">语言本地化器，用于感知语言切换。</param>
    /// <param name="logger">日志记录器。</param>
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

    /// <summary>当前被跟踪的元素数量（包含已被回收的弱引用）。</summary>
    public int TrackedObjectsCount => _references.Count;

    // XAML 赋值 Uid 后立即记录该元素并完成本地化
    private void OnDependencyObjectUidSet(object? sender, DependencyObject dependencyObject)
    {
        _references.Add(dependencyObject);
        LocalizeDependencyObject(dependencyObject);
    }

    // 语言切换后，对所有仍然存活的已跟踪元素重新应用本地化文本
    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        foreach (var dependencyObject in _references.GetAliveDependencyObjects())
            LocalizeDependencyObject(dependencyObject);
    }

    /// <summary>
    /// 根据元素上的 Uid 查找资源项并逐个应用到对应的依赖属性。
    /// </summary>
    private void LocalizeDependencyObject(DependencyObject dependencyObject)
    {
        if (Uids.GetUid(dependencyObject) is not { Length: > 0 } uidSource)
        {
            _logger.LogWarning("DependencyObject does not have Uid. [Type: {Type}]", dependencyObject.GetType());
            return;
        }

        var uid = uidSource;
        string? uidDependencyPropertyName = null;

        // Uid 形如 "资源键.属性名" 时，前半部分为资源键，后半部分指定目标属性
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

    /// <summary>
    /// 将单个资源值应用到元素：优先使用依赖属性，找不到时回退到内联元素的默认赋值方式。
    /// </summary>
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
        // 目标属性是枚举时，先尝试把资源字符串解析为枚举值，否则按原字符串设置
        if (dependencyObject.GetValue(dependencyProperty)?.GetType() is { IsEnum: true } propertyType &&
            Enum.TryParse(propertyType, value, out var enumValue))
        {
            dependencyObject.SetValue(dependencyProperty, enumValue);
            return;
        }

        dependencyObject.SetValue(dependencyProperty, value);
    }

    /// <summary>
    /// 通过反射查找名称对应的 <see cref="DependencyProperty"/>：先查元素自身的静态属性/字段，
    /// 再按 "类型名.属性名" 形式在所有已加载程序集中查找附加属性。
    /// </summary>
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

        // 附加属性以 "类型名.属性名" 表示，需要先按类型名定位声明类型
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

    /// <summary>
    /// 在所有已加载程序集中按短名查找类型。
    /// </summary>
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
                // 部分类型无法加载时（常见于混合程序集），退化为使用可加载的类型子集
                types = exception.Types.OfType<Type>().ToArray();
            }
            catch (Exception)
            {
                // 其他程序集加载失败时直接跳过，避免影响整体本地化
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

    // Span 没有可直接赋值的文本属性，用单个 Run 替换其内联内容
    private static void SetInlineText(Span span, string value)
    {
        span.Inlines.Clear();
        span.Inlines.Add(new Run { Text = value });
    }

    /// <summary>取消事件订阅，释放对资源目录与语言本地化器的引用。</summary>
    public void Dispose()
    {
        Uids.DependencyObjectUidSet -= OnDependencyObjectUidSet;
        _languageLocalizer.LanguageChanged -= OnLanguageChanged;
    }
}
