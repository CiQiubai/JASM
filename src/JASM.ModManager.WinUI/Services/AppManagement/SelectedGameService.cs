using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.Helpers;
using JASM.ModManager.WinUI.Contracts.Services;
using JASM.ModManager.WinUI.Models.Options;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace JASM.ModManager.WinUI.Services.AppManagement;

/// <summary>
/// 当前选中游戏的服务：读写游戏选择配置，并按游戏切换独立的应用数据目录。
/// </summary>
public class SelectedGameService
{
    private readonly ILogger<SelectedGameService> _logger;
    private readonly ILocalSettingsService _localSettingsService;

    private const string _defaultApplicationDataFolder = "ApplicationData";

    // 游戏选择配置存放在 %LOCALAPPDATA%\JASM 下
    private readonly string _jasmAppDataPath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JASM");

    private const string ConfigFile = "game.json";
    private readonly string _configPath;

    private const string Genshin = "Genshin";
    private const string Honkai = "Honkai";
    private const string WuWa = "WuWa";
    private const string ZZZ = "ZZZ";


    /// <summary>创建选中游戏服务，并确保配置目录存在。</summary>
    /// <param name="localSettingsService">本地设置服务。</param>
    /// <param name="logger">日志记录器。</param>
    public SelectedGameService(ILocalSettingsService localSettingsService, ILogger<SelectedGameService> logger)
    {
        _localSettingsService = localSettingsService;
        _logger = logger;
        Directory.CreateDirectory(_jasmAppDataPath);
        _configPath = Path.Combine(_jasmAppDataPath, ConfigFile);
    }

    private string GetGameSpecificSettingsFolderName(string game)
    {
        return Path.Combine(_defaultApplicationDataFolder + "_" + game);
    }

    /// <summary>设置当前选中的游戏；若与当前值相同则不执行任何操作。</summary>
    /// <param name="game">游戏名称。</param>
    public async Task SetSelectedGame(string game)
    {
        if (!IsValidGame(game))
            throw new ArgumentException("Invalid game name.");

        if (await GetSelectedGameAsync() == game)
            return;

        _localSettingsService.SetApplicationDataFolderName(GetGameSpecificSettingsFolderName(game));
        await SaveSelectedGameAsync(game).ConfigureAwait(false);
    }

    /// <summary>初始化：首次运行时创建默认配置（默认原神），并将设置目录切换到所选游戏。</summary>
    public async Task InitializeAsync()
    {
        // 旧版本没有游戏选择配置，默认迁移为原神
        if (!File.Exists(_configPath))
        {
            // 迁移需要枚举并复制旧设置目录中的文件，放到后台线程避免阻塞 UI 线程
            await Task.Run(() => CopyOldAppFolder(Genshin));
            await SaveSelectedGameAsync(Genshin);
        }


        var selectedGame = await GetSelectedGameAsync();

        _localSettingsService.SetApplicationDataFolderName(GetGameSpecificSettingsFolderName(selectedGame));
    }

    /// <summary>读取当前选中的游戏；配置缺失或无效时返回默认游戏。</summary>
    /// <returns>游戏名称。</returns>
    public async Task<string> GetSelectedGameAsync()
    {
        if (!File.Exists(_configPath))
            return Genshin;

        var selectedGame = JsonSerializer.Deserialize<SelectedGameModel>(await File.ReadAllTextAsync(_configPath), Json.Options);

        if (selectedGame == null || !IsValidGame(selectedGame.SelectedGame))
            return Genshin;


        return selectedGame.SelectedGame;
    }

    /// <summary>获取除当前选中游戏以外的所有支持的游戏。</summary>
    /// <returns>未被选中的游戏列表。</returns>
    public async Task<SupportedGames[]> GetNotSelectedGameAsync()
    {
        var selectedGame = await GetSelectedGameAsync();

        return selectedGame switch
        {
            Genshin => [SupportedGames.Honkai, SupportedGames.WuWa, SupportedGames.ZZZ],
            Honkai => [SupportedGames.Genshin, SupportedGames.WuWa, SupportedGames.ZZZ],
            WuWa => [SupportedGames.Genshin, SupportedGames.Honkai, SupportedGames.ZZZ],
            ZZZ => [SupportedGames.Genshin, SupportedGames.Honkai, SupportedGames.WuWa],
            _ => throw new ArgumentOutOfRangeException()
        };
    }


    /// <summary>将选中的游戏写入配置文件。</summary>
    /// <param name="game">要保存的游戏名称。</param>
    public Task SaveSelectedGameAsync(string game)
    {
        if (!IsValidGame(game))
            throw new ArgumentException("Invalid game name.");


        var selectedGame = new SelectedGameModel
        {
            SelectedGame = game
        };

        return File.WriteAllTextAsync(_configPath, JsonSerializer.Serialize(selectedGame, Json.Options));
    }

    /// <summary>判断指定游戏是否已完成初始化（已配置 3dmigoto 与模组目录）。</summary>
    /// <param name="game">游戏名称。</param>
    /// <returns>是否已初始化。</returns>
    public async Task<bool> IsJasmInitializedForGameAsync(string game)
    {
        if (!IsValidGame(game))
            throw new ArgumentException("Invalid game name.");

        // 临时切换到目标游戏的设置目录读取配置，读取后恢复原目录
        string? oldGame = null;
        if (!_localSettingsService.GameScopedSettingsLocation.Equals(GetGameSpecificSettingsFolderName(game),
                StringComparison.OrdinalIgnoreCase))
        {
            oldGame = game;
            _localSettingsService.SetApplicationDataFolderName(GetGameSpecificSettingsFolderName(game));
        }


        var modManagerOptions = await Task
            .Run(() => _localSettingsService.ReadSettingAsync<ModManagerOptions>(ModManagerOptions.Section));

        var ret = modManagerOptions is not null && !string.IsNullOrEmpty(modManagerOptions.GimiRootFolderPath) &&
                  !string.IsNullOrEmpty(modManagerOptions.ModsFolderPath);

        if (oldGame != null)
            _localSettingsService.SetApplicationDataFolderName(GetGameSpecificSettingsFolderName(oldGame));
        return ret;
    }

    private bool IsValidGame(string game)
    {
        if (Enum.TryParse<SupportedGames>(game, out _))
            return true;

        return game is Genshin or Honkai or WuWa;
    }


    // 将旧版单游戏设置目录（ApplicationData）迁移到新的游戏专属目录
    private void CopyOldAppFolder(string game)
    {
        var oldAppSettingsFolder = new DirectoryInfo(Path.Combine(_jasmAppDataPath, _defaultApplicationDataFolder));

        if (!oldAppSettingsFolder.Exists)
        {
            _logger.LogInformation("Could not find old app folder. Skipping copy.");
            return;
        }

        _logger.LogInformation("Copying old app settings folder to new name.");

        var newAppSettingsFolder =
            new DirectoryInfo(Path.Combine(_jasmAppDataPath, GetGameSpecificSettingsFolderName(game)));
        newAppSettingsFolder.Create();

        if (newAppSettingsFolder.GetFiles().Length != 0)
        {
            _logger.LogInformation("New app settings folder is not empty. Skipping copy.");
            return;
        }

        foreach (var file in oldAppSettingsFolder.GetFiles())
        {
            file.CopyTo(Path.Combine(newAppSettingsFolder.FullName, file.Name));
        }
    }
}

/// <summary>游戏选择配置文件的模型。</summary>
public class SelectedGameModel
{
    /// <summary>选中的游戏名称，默认为原神。</summary>
    public string SelectedGame { get; set; } = "Genshin";
}