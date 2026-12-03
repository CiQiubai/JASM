using JASM.ModManager.WinUI.Contracts.Services;

namespace JASM.ModManager.WinUI.Services;

/// <summary>
/// 页面注册表：根据键查找对应的页面类型，用于导航时创建页面实例。
/// </summary>
public class PageService : IPageService
{
    private readonly Dictionary<string, Type> _pages;

    /// <summary>使用给定的页面注册项构建页面映射表。</summary>
    /// <param name="registrations">页面键与页面类型的注册集合。</param>
    public PageService(IEnumerable<PageRegistration> registrations)
    {
        _pages = registrations.ToDictionary(
            registration => registration.Key,
            registration => registration.PageType,
            StringComparer.Ordinal);
    }

    /// <summary>根据键获取页面类型；键不存在时抛出异常。</summary>
    /// <param name="key">页面注册时使用的键。</param>
    /// <returns>已注册的页面类型。</returns>
    public Type GetPageType(string key)
    {
        if (!_pages.TryGetValue(key, out var pageType))
        {
            throw new ArgumentException(
                $"Page not found: {key}. Did you forget to register it in PageServiceBuilder?");
        }

        return pageType;
    }
}