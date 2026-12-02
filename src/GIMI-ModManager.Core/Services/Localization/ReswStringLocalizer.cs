using Microsoft.Extensions.Localization;
using System.Globalization;

namespace GIMI_ModManager.Core.Services.Localization;

/// <summary>
/// <see cref="IStringLocalizer"/> 实现：基于 <see cref="ReswStringLocalizerFactory"/> 持有的快照解析名称。
/// </summary>
public sealed class ReswStringLocalizer : IStringLocalizer
{
    private readonly ReswStringLocalizerFactory _factory;

    internal ReswStringLocalizer(ReswStringLocalizerFactory factory) => _factory = factory;

    /// <summary>
    /// 按名称查找本地化字符串；未找到时返回标记了 <c>ResourceNotFound</c> 的结果。
    /// </summary>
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

    /// <summary>
    /// 按名称查找本地化字符串并用参数格式化；未找到时直接返回未找到的结果。
    /// </summary>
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

    /// <summary>
    /// 获取全部本地化字符串。
    /// </summary>
    public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) =>
        _factory.GetAllStrings(includeParentCultures);
}
