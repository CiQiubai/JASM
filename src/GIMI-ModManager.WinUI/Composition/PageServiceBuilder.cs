using CommunityToolkit.Mvvm.ComponentModel;
using GIMI_ModManager.WinUI.Contracts.Services;
using GIMI_ModManager.WinUI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;

namespace GIMI_ModManager.WinUI.Composition;

/// <summary>
/// Collects the ViewModel → Page pairs and applies them to the container in one step, so the page
/// registry and the DI registrations can never drift apart.
/// </summary>
/// <remarks>
/// This is composition-root code: it lives outside <c>Services/</c> because it is allowed to reference
/// <c>Views</c> / <c>ViewModels</c> (docs/architecture.md §1.5, R6).
/// </remarks>
public sealed class PageServiceBuilder
{
    private readonly List<PageRegistration> _registrations = new();
    private readonly Dictionary<string, Type> _keys = new(StringComparer.Ordinal);
    private bool _built;

    public PageServiceBuilder AddPage<TViewModel, TPage>()
        where TViewModel : ObservableObject
        where TPage : Page
    {
        var key = typeof(TViewModel).FullName!;
        if (!_keys.TryAdd(key, typeof(TPage)))
        {
            throw new ArgumentException($"The key {key} is already configured in PageServiceBuilder");
        }

        var pageType = typeof(TPage);
        var existing = _registrations.FirstOrDefault(registration => registration.PageType == pageType);
        if (existing is not null)
        {
            throw new ArgumentException($"This type is already configured with key {existing.Key}");
        }

        _registrations.Add(new PageRegistration(key, typeof(TViewModel), pageType));
        return this;
    }

    public void Build(IServiceCollection services)
    {
        if (_built)
        {
            throw new InvalidOperationException("PageServiceBuilder.Build must only be called once.");
        }

        foreach (var registration in _registrations)
        {
            services.AddTransient(registration.ViewModelType);
            services.AddTransient(registration.PageType);
        }

        services.AddSingleton<IPageService>(new PageService(_registrations));

        _built = true;
    }
}
