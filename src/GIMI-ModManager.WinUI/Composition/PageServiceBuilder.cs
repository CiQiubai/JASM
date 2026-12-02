using CommunityToolkit.Mvvm.ComponentModel;
using GIMI_ModManager.WinUI.Contracts.Services;
using GIMI_ModManager.WinUI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;

namespace GIMI_ModManager.WinUI.Composition;

/// <summary>
/// 收集 ViewModel 与 Page 的配对关系，并一次性注册到 DI 容器，
/// 使页面注册表与容器中的注册不会出现不一致。
/// </summary>
/// <remarks>
/// 这里属于组合根代码：之所以放在 <c>Services/</c> 之外，是因为它允许引用 <c>Views</c> / <c>ViewModels</c>
/// （见 docs/architecture.md §1.5，规则 R6）。
/// </remarks>
public sealed class PageServiceBuilder
{
    private readonly List<PageRegistration> _registrations = new();
    // 以 ViewModel 的完整类型名为键，用于快速检测重复注册
    private readonly Dictionary<string, Type> _keys = new(StringComparer.Ordinal);
    private bool _built;

    /// <summary>
    /// 注册一个可导航页面及其对应的 ViewModel。
    /// </summary>
    /// <typeparam name="TViewModel">页面绑定的 ViewModel 类型。</typeparam>
    /// <typeparam name="TPage">页面类型。</typeparam>
    /// <returns>当前构建器，便于链式调用。</returns>
    /// <exception cref="ArgumentException">该 ViewModel 或页面类型已被注册。</exception>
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

    /// <summary>
    /// 将所有已收集的 ViewModel 与 Page 注册为瞬态服务，并注册 <see cref="IPageService"/> 单例。
    /// </summary>
    /// <param name="services">目标 DI 容器。</param>
    /// <exception cref="InvalidOperationException">该方法已被调用过。</exception>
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
