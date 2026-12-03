using Microsoft.Extensions.DependencyInjection;

namespace JASM.ModManager.WinUI.Composition;

/// <summary>
/// 为 <see cref="IServiceCollection"/> 提供批量注册可导航页面的扩展方法。
/// </summary>
public static class PageServiceBuilderExtensions
{
    /// <summary>
    /// 通过 <see cref="PageServiceBuilder"/> 配置并注册所有可导航页面及其 ViewModel。
    /// </summary>
    /// <param name="services">目标 DI 容器。</param>
    /// <param name="configure">用于添加 ViewModel 与 Page 配对的配置回调。</param>
    /// <returns>同一个 <paramref name="services"/>，便于链式调用。</returns>
    public static IServiceCollection AddPages(this IServiceCollection services,
        Action<PageServiceBuilder> configure)
    {
        var builder = new PageServiceBuilder();
        configure(builder);
        builder.Build(services);
        return services;
    }
}
