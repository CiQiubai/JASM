using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace JASM.Tests;

/// <summary>
/// Core services resolve their loggers from GIMI_ModManager.Core.AppContext, so the test assembly needs a host.
/// </summary>
internal static class TestAppContext
{
    public static MockLoggerFactory LoggerFactory { get; } = new();

    [ModuleInitializer]
    internal static void Initialize()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(LoggerFactory);
        services.AddSingleton(LoggerFactory);
        services.AddSingleton(typeof(ILogger<>), typeof(MockLogger<>));

        ContextInitializer.Initialize(new StubHost(services.BuildServiceProvider()));
    }

    private sealed class StubHost(IServiceProvider services) : IHost
    {
        public IServiceProvider Services { get; } = services;

        public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public void Dispose() => (Services as IDisposable)?.Dispose();
    }

    private sealed class ContextInitializer(IHost host) : GIMI_ModManager.Core.AppContext(host)
    {
        public static void Initialize(IHost host) => Initialization(new ContextInitializer(host));
    }
}
