using GIMI_ModManager.WinUI.Contracts.Services;

namespace GIMI_ModManager.WinUI.Services;

public class PageService : IPageService
{
    private readonly Dictionary<string, Type> _pages;

    public PageService(IEnumerable<PageRegistration> registrations)
    {
        _pages = registrations.ToDictionary(
            registration => registration.Key,
            registration => registration.PageType,
            StringComparer.Ordinal);
    }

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