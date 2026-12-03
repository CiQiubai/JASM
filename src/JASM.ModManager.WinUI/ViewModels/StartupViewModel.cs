using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.Helpers;
using JASM.ModManager.Core.Services;
using JASM.ModManager.Core.Services.CommandService;
using JASM.ModManager.Core.Services.GameBanana;
using JASM.ModManager.Core.Services.ModPresetService;
using JASM.ModManager.WinUI.Contracts.Services;
using JASM.ModManager.WinUI.Contracts.ViewModels;
using JASM.ModManager.WinUI.Models.Options;
using JASM.ModManager.WinUI.Models.Settings;
using JASM.ModManager.WinUI.Services;
using JASM.ModManager.WinUI.Services.AppManagement;
using JASM.ModManager.WinUI.Services.Notifications;
using JASM.ModManager.WinUI.Validators.PreConfigured;
using JASM.ModManager.WinUI.ViewModels.SubVms;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;

namespace JASM.ModManager.WinUI.ViewModels;

/// <summary>
/// 首次启动/启动设置页面的视图模型，负责选择游戏并配置 GIMI 根目录与模组目录。
/// </summary>
public partial class StartupViewModel : ObservableRecipient, INavigationAware
{
    [Inject]
    public partial ILanguageLocalizer Localizer { get; set; }

    [Inject]
    public partial INavigationService NavigationService { get; set; }
    [Inject]
    public partial ILogger<StartupViewModel> Logger { get; set; }
    [Inject]
    public partial ILocalSettingsService LocalSettingsService { get; set; }
    [Inject]
    public partial IWindowManagerService WindowManagerService { get; set; }
    [Inject]
    public partial ISkinManagerService SkinManagerService { get; set; }
    [Inject]
    public partial IGameService GameService { get; set; }
    [Inject]
    public partial IAppPathProvider PathProvider { get; set; }
    [Inject]
    public partial ModPresetService ModPresetService { get; set; }
    [Inject]
    public partial UserPreferencesService UserPreferencesService { get; set; }
    [Inject]
    public partial SelectedGameService SelectedGameService { get; set; }
    [Inject]
    public partial ModArchiveRepository ModArchiveRepository { get; set; }
    [Inject]
    public partial CommandService CommandService { get; set; }
    [Inject]
    public partial NotificationManager NotificationManager { get; set; }


    /// <summary>
    /// 获取 GIMI 根目录选择器。
    /// </summary>
    public PathPicker PathToGIMIFolderPicker { get; private set; } = null!;

    /// <summary>
    /// 获取模组目录选择器。
    /// </summary>
    public PathPicker PathToModsFolderPicker { get; private set; } = null!;

    /// <summary>
    /// 获取或设置保存设置后是否重新整理模组文件夹结构。
    /// </summary>
    [ObservableProperty]
    public partial bool ReorganizeModsOnStartup { get; set; }

    /// <summary>
    /// 获取或设置在重新整理模组时是否禁用所有模组。
    /// </summary>
    [ObservableProperty]
    public partial bool DisableMods { get; set; }

    /// <summary>
    /// 获取或设置当前选中的游戏。
    /// </summary>
    [ObservableProperty]
    public partial GameComboBoxEntryVM SelectedGame { get; set; } = new GameComboBoxEntryVM(SupportedGames.Genshin)
    {
        GameName = "Genshin Impact",
        GameShortName = SupportedGames.Genshin.ToString(),
        GameIconPath = null!
    };

    /// <summary>
    /// 获取或设置当前游戏的模型导入器名称。
    /// </summary>
    [ObservableProperty]
    public partial string ModelImporterName { get; set; } = "Genshin-Impact-Model-Importer";

    /// <summary>
    /// 获取或设置当前游戏的模型导入器简称。
    /// </summary>
    [ObservableProperty]
    public partial string ModelImporterShortName { get; set; } = "GIMI";

    /// <summary>
    /// 获取或设置当前游戏的 GameBanana 页面地址。
    /// </summary>
    [ObservableProperty]
    public partial Uri GameBananaUrl { get; set; } = new("https://gamebanana.com/games/8552");

    /// <summary>
    /// 获取或设置当前游戏的模型导入器下载地址。
    /// </summary>
    [ObservableProperty]
    public partial Uri ModelImporterUrl { get; set; } = new("https://github.com/SilentNightSound");

    /// <summary>
    /// 获取可选游戏列表。
    /// </summary>
    public ObservableCollection<GameComboBoxEntryVM> Games { get; } = new();

    partial void OnInjected()
    {
        // 依赖注入完成后才能创建需要校验器的路径选择器
        PathToGIMIFolderPicker = new PathPicker([]);

        PathToModsFolderPicker =
            new PathPicker(ModsFolderValidator.Validators);

        // 路径有效性变化时刷新“保存”按钮的可用状态
        PathToGIMIFolderPicker.IsValidChanged += (sender, args) => SaveStartupSettingsCommand.NotifyCanExecuteChanged();
        PathToModsFolderPicker.IsValidChanged +=
            (sender, args) => SaveStartupSettingsCommand.NotifyCanExecuteChanged();
    }


    // 两个路径都有效且互不相同才允许保存
    private bool ValidStartupSettings() => PathToGIMIFolderPicker.IsValid && PathToModsFolderPicker.IsValid &&
                                           PathToGIMIFolderPicker.Path != PathToModsFolderPicker.Path;


    /// <summary>
    /// 保存启动设置，并依次初始化游戏信息、皮肤管理、预设、归档与命令服务，然后跳转到角色页。
    /// </summary>
    [RelayCommand(CanExecute = nameof(ValidStartupSettings))]
    private async Task SaveStartupSettings()
    {
        var modManagerOptions = new ModManagerOptions()
        {
            GimiRootFolderPath = PathToGIMIFolderPicker.Path,
            ModsFolderPath = PathToModsFolderPicker.Path,
            UnloadedModsFolderPath = null
        };

        await SelectedGameService.SetSelectedGame(SelectedGame.Value.ToString());

        await GameService.InitializeAsync(
            PathProvider.GetGameAssetsDirectory(await SelectedGameService.GetSelectedGameAsync()),
            LocalSettingsService.ApplicationDataFolder);

        await LocalSettingsService.SaveSettingAsync(ModManagerOptions.Section,
            modManagerOptions);
        Logger.LogInformation("Saved startup settings: {@ModManagerOptions}", modManagerOptions);

        await SkinManagerService.InitializeAsync(modManagerOptions.ModsFolderPath!, null,
            modManagerOptions.GimiRootFolderPath);

        var modArchiveSettings =
            await LocalSettingsService.ReadOrCreateSettingAsync<ModArchiveSettings>(ModArchiveSettings.Key);

        var tasks = new List<Task>
        {
            UserPreferencesService.InitializeAsync(),
            ModPresetService.InitializeAsync(LocalSettingsService.ApplicationDataFolder),
            ModArchiveRepository.InitializeAsync(LocalSettingsService.ApplicationDataFolder,
                o => o.MaxDirectorySizeGb = modArchiveSettings.MaxLocalArchiveCacheSizeGb),
            CommandService.InitializeAsync(LocalSettingsService.ApplicationDataFolder)
        };

        // 各服务初始化互不依赖，可并行执行
        await Task.WhenAll(tasks);

        // 标记已忽略旧版文件夹结构迁移提示
        await LocalSettingsService.SaveSettingAsync(ActivationService.IgnoreNewFolderStructureKey, true);

        if (ReorganizeModsOnStartup)
        {
            await Task.Run(() => SkinManagerService.ReorganizeModsAsync(disableMods: DisableMods));
        }


        NavigationService.NavigateTo(typeof(CharactersViewModel).FullName!, null, true);
        WindowManagerService.ResizeWindowPercent(WindowManagerService.MainWindow, 80, 80);
        WindowManagerService.MainWindow.CenterOnScreen();
        NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/StartupSettingsSaved", "Startup settings saved"),
            $"Startup settings saved successfully to '{LocalSettingsService.GameScopedSettingsLocation}'",
            TimeSpan.FromSeconds(7));
        // 延迟显示 alpha 提示，避免与“设置已保存”通知同时出现而互相覆盖
#pragma warning disable CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
        Task.Run(async () =>
#pragma warning restore CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
        {
            await Task.Delay(TimeSpan.FromSeconds(7));
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/JASMIsStillInAlpha", "JASM is still in alpha"),
                Localizer.GetLocalizedStringOrDefault("/Notifications/ThereWillBeBugsAndThingsWillMostLikelyBreakAnywayHopeYouEnjo", "There will be bugs and things will most likely break. Anyway, hope you enjoy using Just Another Skin Manager!"),
                TimeSpan.FromSeconds(20));
        });
    }


    /// <summary>
    /// 浏览并选择 GIMI 根目录；若模组目录尚未设置则默认填入其下的 <c>Mods</c> 子目录。
    /// </summary>
    [RelayCommand]
    private async Task BrowseGimiModFolderAsync()
    {
        await PathToGIMIFolderPicker.BrowseFolderPathAsync(WindowManagerService.MainWindow);
        if (PathToGIMIFolderPicker.PathHasValue &&
            !PathToModsFolderPicker.PathHasValue)
            PathToModsFolderPicker.Path = Path.Combine(PathToGIMIFolderPicker.Path!, "Mods");
    }


    /// <summary>
    /// 浏览并选择模组目录。
    /// </summary>
    [RelayCommand]
    private async Task BrowseModsFolderAsync()
        => await PathToModsFolderPicker.BrowseFolderPathAsync(WindowManagerService.MainWindow);

    /// <summary>
    /// 页面导航到此视图时加载已保存的设置与游戏列表。
    /// </summary>
    /// <param name="parameter">导航参数，此处未使用。</param>
    public async Task OnNavigatedToAsync(object parameter)
    {
        WindowManagerService.ResizeWindowPercent(WindowManagerService.MainWindow, 50, 60);
        WindowManagerService.MainWindow.CenterOnScreen();

        var settings =
            await LocalSettingsService.ReadOrCreateSettingAsync<ModManagerOptions>(ModManagerOptions.Section);

        await SetGameComboBoxValues();

        SetSelectedGame(await SelectedGameService.GetSelectedGameAsync());
        await SetGameInfo(SelectedGame.Value.ToString());
        SetPaths(settings);
        // 首次进入启动页时默认勾选重新整理模组
        ReorganizeModsOnStartup = true;
    }

    /// <summary>
    /// 切换当前游戏并持久化选择，同时刷新该游戏的导入器信息与路径校验规则。
    /// </summary>
    /// <param name="game">游戏枚举名称。</param>
    [RelayCommand]
    private async Task SetGameAsync(string game)
    {
        if (game.IsNullOrEmpty())
            return;

        await SelectedGameService.SetSelectedGame(game);
        SetSelectedGame(game);

        var settings =
            await LocalSettingsService.ReadOrCreateSettingAsync<ModManagerOptions>(ModManagerOptions.Section);

        await SetGameInfo(game);
        SetPaths(settings);
    }


    private async Task SetGameInfo(string game)
    {
        var gameInfo = await GameService.GetGameInfoAsync(Enum.Parse<SupportedGames>(game));

        if (gameInfo is null)
        {
            Logger.LogError("Game info for {Game} is null", game);
            return;
        }

        ModelImporterName = gameInfo.GameModelImporterName;
        ModelImporterShortName = gameInfo.GameModelImporterShortName;
        GameBananaUrl = gameInfo.GameBananaUrl;
        ModelImporterUrl = gameInfo.GameModelImporterUrl;
        // 校验器需根据该游戏可执行文件名重新构建
        PathToGIMIFolderPicker.SetValidators(GimiFolderRootValidators.Validators(gameInfo.GameModelImporterExeNames));
    }

    private async Task SetGameComboBoxValues()
    {
        foreach (var supportedGame in Enum.GetValues<SupportedGames>())
        {
            var gameInfo = await GameService.GetGameInfoAsync(supportedGame);
            // 缺少游戏信息（如资源未就绪）时跳过该条目
            if (gameInfo is null)
                continue;

            Games.Add(new GameComboBoxEntryVM(supportedGame)
            {
                GameIconPath = new Uri(gameInfo.GameIcon),
                GameName = gameInfo.GameName,
                GameShortName = gameInfo.GameShortName
            });
        }
    }

    private void SetSelectedGame(string game)
    {
        var selectedGame = Games.FirstOrDefault(g => g.Value.ToString() == game);
        if (selectedGame is not null)
            SelectedGame = selectedGame;
    }


    private void SetPaths(ModManagerOptions settings)
    {
        // 未配置的路径回填为空字符串，以便校验器提示用户重新选择
        if (!string.IsNullOrWhiteSpace(settings.GimiRootFolderPath))
            PathToGIMIFolderPicker.Path = settings.GimiRootFolderPath;
        else
            PathToGIMIFolderPicker.Path = "";

        if (!string.IsNullOrWhiteSpace(settings.ModsFolderPath))
            PathToModsFolderPicker.Path = settings.ModsFolderPath;
        else
            PathToModsFolderPicker.Path = "";
    }


    /// <summary>
    /// 页面离开时调用，此处无需清理资源。
    /// </summary>
    public void OnNavigatedFrom()
    {
    }
}