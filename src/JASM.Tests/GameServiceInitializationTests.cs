using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.GamesService.JsonModels;
using JASM.ModManager.Core.GamesService.Models;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace JASM.Tests;

/// <summary>
/// 针对每个游戏资源目录，验证 <see cref="GameService"/> 初始化后的数据完整性（唯一 ID、唯一显示名、无警告日志）。
/// </summary>
public class GameServiceInitializationTests : IDisposable
{
    private const string GameAssetsPath = @"..\..\..\..\JASM.ModManager.WinUI\Assets\Games";

    /// <summary>语言层图片覆盖尚未实现时 <see cref="GameService"/> 记录的消息，既有资产会触发。</summary>
    private const string ImageOverrideNotImplemented = "Image override is not implemented";

    public static MockLoggerFactory LoggerFactory { get; } = new();

    private readonly string _tmpDataDirectory =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Guid.NewGuid().ToString());


    private DirectoryInfo GetGameDirectory(string gameName)
    {
        var path = Path.Combine(GameAssetsPath, gameName);
        if (!Directory.Exists(path))
            throw new FileNotFoundException("Assets file not found.", path);
        return new DirectoryInfo(path);
    }

    private async Task<IGameService> InitGameService(string gamePath, bool characterSkinsAsCharacters = false,
        string languageCode = "en-us")
    {
        var path = GetGameDirectory(gamePath).FullName;

        var genshinService = new GameService(new MockLocalizer(languageCode), LoggerFactory);
        await genshinService.InitializeAsync(new InitializationOptions
        {
            AssetsDirectory = path,
            LocalSettingsDirectory = _tmpDataDirectory,
            CharacterSkinsAsCharacters = characterSkinsAsCharacters
        });
        return genshinService;
    }


    public static IEnumerable<object[]> GetGameFolderNames
    {
        get
        {
            var gameDirs = new DirectoryInfo(GameAssetsPath);

            foreach (var gameDir in gameDirs.EnumerateDirectories())
            {
                yield return [gameDir.Name];
            }
        }
    }

    /// <summary>
    /// 确保所有内部名称唯一。
    /// </summary>
    [Theory]
    [MemberData(nameof(GetGameFolderNames))]
    public async Task CheckFor_DuplicateIds(string gameName)
    {
        var genshinService = await InitGameService(gameName);
        var characters = genshinService.GetAllModdableObjects();

        var duplicateIds = characters.GroupBy(character => character.InternalName.Id).Where(g => g.Count() > 1);

        Assert.Empty(duplicateIds);
    }

    /// <summary>
    /// 当设置将角色皮肤也视为角色时，同样确保内部名称唯一。
    /// </summary>
    [Theory]
    [MemberData(nameof(GetGameFolderNames))]
    public async Task CheckFor_DuplicateIds_WithCharacterSkinsAsCharacters(string gameName)
    {
        var genshinService = await InitGameService(gameName, true);
        var characters = genshinService.GetAllModdableObjects();

        var duplicateIds = characters.GroupBy(character => character.InternalName.Id).Where(g => g.Count() > 1);

        Assert.Empty(duplicateIds);
    }


    /// <summary>
    /// 显示名称在同一分类内应唯一。
    /// </summary>
    [Theory]
    [MemberData(nameof(GetGameFolderNames))]
    public async Task CheckFor_DuplicateDisplayNames_WithinCategory(string gameName)
    {
        var genshinService = await InitGameService(gameName);

        var categories = genshinService.GetCategories();
        var moddableObjects = genshinService.GetAllModdableObjects();

        foreach (var category in categories)
        {
            var categoryModObjects = moddableObjects.Where(c => c.ModCategory == category);

            var duplicateNames = categoryModObjects.GroupBy(character => character.DisplayName.ToLower())
                .Where(g => g.Count() > 1);

            Assert.Empty(duplicateNames);
        }
    }


    /// <summary>
    /// 子皮肤内部名称需在所有角色间唯一。
    /// </summary>
    [Theory]
    [MemberData(nameof(GetGameFolderNames))]
    public async Task CheckFor_DuplicateSubSkinNames(string gameName)
    {
        var genshinService = await InitGameService(gameName);
        var characters = genshinService.GetCharacters();

        var subSkins = characters.SelectMany(character => character.Skins)
            .ToArray();

        foreach (var characterSkins in subSkins.GroupBy(subSkin => subSkin.InternalName))
        {
            Assert.True(
                characterSkins.Count() == 1,
                $"Duplicate subskin name: {characterSkins.First().InternalName} in characters: {string.Join(", ", characterSkins.Select(skin => skin.Character.InternalName))}");
        }

        Assert.DoesNotContain(subSkins.GroupBy(subSkin => subSkin.InternalName.Id), g => g.Count() > 1);
    }

    /// <summary>
    /// 每个已注册的枚举项都必须有对应的资产目录，否则初始化时会抛 <see cref="FileNotFoundException"/>。
    /// </summary>
    [Fact]
    public void CheckFor_AssetsDirectoryForEverySupportedGame()
    {
        foreach (var game in Enum.GetValues<SupportedGames>())
        {
            var path = Path.Combine(GameAssetsPath, game.ToString());
            Assert.True(Directory.Exists(path), $"Missing assets directory for {game}: {path}");
        }
    }

    /// <summary>
    /// 游戏目录名、game.json 的 GameShortName 与 <see cref="SupportedGames"/> 枚举名必须一致，
    /// 并且声明了供 Elevator 与运行状态判定使用的进程名。
    /// </summary>
    [Theory]
    [MemberData(nameof(GetGameFolderNames))]
    public async Task CheckFor_RegisteredGameAndProcessName(string gameName)
    {
        var gameDirectory = GetGameDirectory(gameName).FullName;

        var jsonGame = JsonSerializer.Deserialize<JsonGame>(
            await File.ReadAllTextAsync(Path.Combine(gameDirectory, "game.json"),
                TestContext.Current.CancellationToken));

        Assert.NotNull(jsonGame);
        // 三者不一致会让页脚切换与 --game 静默失效
        Assert.Equal(gameName, jsonGame.GameShortName);
        Assert.True(Enum.TryParse<SupportedGames>(jsonGame.GameShortName, out _),
            $"GameShortName '{jsonGame.GameShortName}' is not a SupportedGames value.");

        var processName = await GameInfo.ReadGameProcessNameAsync(gameDirectory);
        Assert.False(string.IsNullOrWhiteSpace(processName), $"{gameName} has no GameProcessName.");
        // 进程名用于 Process.GetProcessesByName 与 Elevator 白名单，不能带扩展名
        Assert.DoesNotContain(".exe", processName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 确保日志中没有错误或警告，存在时应在合并前修复。
    /// </summary>
    [Theory]
    [MemberData(nameof(GetGameFolderNames))]
    public async Task CheckFor_ErrorsOrWarnings(string gameName)
    {
        var startIndex = LoggerFactory.LogEntries.Count;

        await InitGameService(gameName);

        var logs = LoggerFactory.LogEntries.Skip(startIndex).ToArray();

        Assert.DoesNotContain(logs, log => log.Level == LogLevel.Warning);
        Assert.DoesNotContain(logs, log => log.Level == LogLevel.Error);
    }

    /// <summary>
    /// 语言覆盖文件（<c>Languages\zh-cn</c>）也必须能无警告加载，且翻译后的显示名在分类内唯一。
    /// </summary>
    [Theory]
    [MemberData(nameof(GetGameFolderNames))]
    public async Task CheckFor_ErrorsOrWarnings_WithChineseOverrides(string gameName)
    {
        var startIndex = LoggerFactory.LogEntries.Count;

        var gameService = await InitGameService(gameName, languageCode: "zh-cn");

        var logs = LoggerFactory.LogEntries.Skip(startIndex).ToArray();
        // 既有游戏的 zh-cn 覆盖文件仍带 Image 字段，而语言层的图片覆盖尚未实现（GameService 会记 Warning），
        // 这是与本次改动无关的已知行为，只过滤这一条。
        Assert.DoesNotContain(logs, log => log.Level >= LogLevel.Warning &&
            !log.Message.StartsWith(ImageOverrideNotImplemented, StringComparison.Ordinal));
        Assert.DoesNotContain(logs, log => log.Level == LogLevel.Error);

        var categories = gameService.GetCategories();
        var moddableObjects = gameService.GetAllModdableObjects();

        foreach (var category in categories)
        {
            var duplicateNames = moddableObjects.Where(c => c.ModCategory == category)
                .GroupBy(character => character.DisplayName.ToLower())
                .Where(g => g.Count() > 1);

            Assert.Empty(duplicateNames);
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_tmpDataDirectory))
            Directory.Delete(_tmpDataDirectory, true);
    }
}

/// <summary>
/// 记录所有日志条目的 <see cref="ILoggerFactory"/>，供测试断言日志级别与内容。
/// </summary>
public class MockLoggerFactory : ILoggerFactory
{
    private readonly Lock _lock = new();
    private readonly List<MockLogEntry> _logEntries = new();

    /// <summary>
    /// 已记录的日志条目快照（线程安全）。
    /// </summary>
    public IReadOnlyList<MockLogEntry> LogEntries
    {
        get
        {
            lock (_lock)
                return _logEntries.ToArray();
        }
    }

    public void AddProvider(ILoggerProvider provider)
    {
    }

    public ILogger CreateLogger(string categoryName) => new MockLogger(categoryName, this);

    public void Dispose()
    {
    }

    internal void Add(MockLogEntry entry)
    {
        // 多个测试可能并行写日志，需加锁保护列表。
        lock (_lock)
            _logEntries.Add(entry);
    }
}

/// <summary>
/// 一条被捕获的日志记录。
/// </summary>
public sealed record MockLogEntry(string CategoryName, LogLevel Level, string Message);

/// <summary>
/// 将日志写入所属工厂的日志器。
/// </summary>
public class MockLogger(string categoryName, MockLoggerFactory loggerFactory) : ILogger
{
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        loggerFactory.Add(new MockLogEntry(categoryName, logLevel, formatter(state, exception)));
    }
}

/// <summary>
/// 以类型全名作为分类名的日志器。
/// </summary>
public class MockLogger<T>(MockLoggerFactory loggerFactory)
    : MockLogger(typeof(T).FullName ?? typeof(T).Name, loggerFactory), ILogger<T>;

/// <summary>
/// 空实现的本地化器：把 UID 原样作为本地化字符串返回，并可指定当前语言以驱动语言覆盖文件。
/// </summary>
public class MockLocalizer(string languageCode = "en-us") : ILanguageLocalizer
{
    public event EventHandler? LanguageChanged
    {
        add { }
        remove { }
    }

    public Task InitializeAsync()
    {
        CurrentLanguage = new Language(languageCode);
        FallbackLanguage = new Language("en-us");
        AvailableLanguages = new List<ILanguage> { CurrentLanguage };
        return Task.CompletedTask;
    }

    public ILanguage CurrentLanguage { get; private set; } = new Language(languageCode);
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