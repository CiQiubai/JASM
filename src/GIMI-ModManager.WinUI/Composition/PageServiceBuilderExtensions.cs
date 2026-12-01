using Microsoft.Extensions.DependencyInjection;

namespace GIMI_ModManager.WinUI.Composition;

public static class PageServiceBuilderExtensions
{
    public static IServiceCollection AddPages(this IServiceCollection services,
        Action<PageServiceBuilder> configure)
    {
        var builder = new PageServiceBuilder();
        configure(builder);
        builder.Build(services);
        return services;
    }
}
