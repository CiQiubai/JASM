using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService;
using Microsoft.Extensions.Logging;

namespace JASM.Benchmark;

/// <summary>
/// 不做任何实际日志输出的 <see cref="ILoggerFactory"/>，用于基准测试以排除日志开销。
/// </summary>
public class MockLoggerFactory : ILoggerFactory
{
    public void AddProvider(ILoggerProvider provider)
    {
    }

    public ILogger CreateLogger(string categoryName) => new MockLogger();

    public void Dispose()
    {
    }
}

/// <summary>
/// 空实现的日志器：始终禁用日志，所有写入被忽略。
/// </summary>
public class MockLogger : ILogger
{
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => false;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
    }
}

/// <summary>
/// 带分类类型的空日志器。
/// </summary>
public class MockLogger<T> : MockLogger, ILogger<T>;

/// <summary>
/// 空实现的本地化器：固定使用 en-us，并把 UID 原样作为本地化字符串返回。
/// </summary>
public class MockLocalizer : ILanguageLocalizer
{
    // 语言变更事件为空实现，因为基准测试不会切换语言。
    public event EventHandler? LanguageChanged
    {
        add { }
        remove { }
    }

    public Task InitializeAsync()
    {
        CurrentLanguage = new Language("en-us");
        FallbackLanguage = new Language("en-us");
        AvailableLanguages = new List<ILanguage> { CurrentLanguage };
        return Task.CompletedTask;
    }

    public ILanguage CurrentLanguage { get; private set; } = new Language("en-us");
    public ILanguage FallbackLanguage { get; private set; } = new Language("en-us");
    public IReadOnlyList<ILanguage> AvailableLanguages { get; private set; } = new List<ILanguage>();

    public Task SetLanguageAsync(ILanguage language)
    {
        return Task.CompletedTask;
    }

    public Task SetLanguageAsync(string languageCode)
    {
        return Task.CompletedTask;
    }

    public string GetLocalizedString(string uid)
    {
        return uid;
    }

    public string? GetLocalizedStringOrDefault(string uid, string? defaultValue = null,
        bool? useUidAsDefaultValue = null)
    {
        return uid;
    }
}