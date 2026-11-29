using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GIMI_ModManager.Core
{
    public class AppContext
    {
        public static AppContext Current { get; private set; } = null!;

        protected static void Initialization(AppContext context)
        {
            Current = context;
        }

        protected AppContext(IHost host)
        {
            ArgumentNullException.ThrowIfNull(host);

            Host = host;
        }

        public IHost Host { get; }

        public IServiceProvider Services => Host.Services;

        public static T? GetService<T>() where T : class
        {
            return Current.Host.Services.GetService<T>();
        }

        public static T GetRequiredService<T>() where T : class
        {
            return Current.Host.Services.GetRequiredService<T>();
        }
    }
}
