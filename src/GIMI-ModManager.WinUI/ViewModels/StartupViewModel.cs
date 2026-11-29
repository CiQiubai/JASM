using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.GamesService;
using GIMI_ModManager.Core.Helpers;
using GIMI_ModManager.Core.Services;
using GIMI_ModManager.Core.Services.CommandService;
using GIMI_ModManager.Core.Services.GameBanana;
using GIMI_ModManager.Core.Services.ModPresetService;
using GIMI_ModManager.WinUI.Contracts.Services;
using GIMI_ModManager.WinUI.Contracts.ViewModels;
using GIMI_ModManager.WinUI.Models.Options;
using GIMI_ModManager.WinUI.Models.Settings;
using GIMI_ModManager.WinUI.Services;
using GIMI_ModManager.WinUI.Services.AppManagement;
using GIMI_ModManager.WinUI.Services.Notifications;
using GIMI_ModManager.WinUI.Validators.PreConfigured;
using GIMI_ModManager.WinUI.ViewModels.SubVms;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;

namespace GIMI_ModManager.WinUI.ViewModels;

public partial class StartupViewModel : ObservableRecipient, INavigationAware
{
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


    public PathPicker PathToGIMIFolderPicker { get; private set; } = null!;

    public PathPicker PathToModsFolderPicker { get; private set; } = null!;

    [ObservableProperty]
    public partial bool ReorganizeModsOnStartup { get; set; }

    [ObservableProperty]
    public partial bool DisableMods { get; set; }

    [ObservableProperty]
    public partial GameComboBoxEntryVM SelectedGame { get; set; } = new GameComboBoxEntryVM(SupportedGames.Genshin)
    {
        GameName = "Genshin Impact",
        GameShortName = SupportedGames.Genshin.ToString(),
        GameIconPath = null!
    };

    [ObservableProperty]
    public partial string ModelImporterName { get; set; } = "Genshin-Impact-Model-Importer";

    [ObservableProperty]
    public partial string ModelImporterShortName { get; set; } = "GIMI";

    [ObservableProperty]
    public partial Uri GameBananaUrl { get; set; } = new("https://gamebanana.com/games/8552");

    [ObservableProperty]
    public partial Uri ModelImporterUrl { get; set; } = new("https://github.com/SilentNightSound");

    public ObservableCollection<GameComboBoxEntryVM> Games { get; } = new();

    partial void OnInjected()
    {
        PathToGIMIFolderPicker = new PathPicker([]);

        PathToModsFolderPicker =
            new PathPicker(ModsFolderValidator.Validators);

        PathToGIMIFolderPicker.IsValidChanged += (sender, args) => SaveStartupSettingsCommand.NotifyCanExecuteChanged();
        PathToModsFolderPicker.IsValidChanged +=
            (sender, args) => SaveStartupSettingsCommand.NotifyCanExecuteChanged();
    }


    private bool ValidStartupSettings() => PathToGIMIFolderPicker.IsValid && PathToModsFolderPicker.IsValid &&
                                           PathToGIMIFolderPicker.Path != PathToModsFolderPicker.Path;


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
            Path.Combine(App.ASSET_DIR, "Games", await SelectedGameService.GetSelectedGameAsync()),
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

        await Task.WhenAll(tasks);

        await LocalSettingsService.SaveSettingAsync(ActivationService.IgnoreNewFolderStructureKey, true);

        if (ReorganizeModsOnStartup)
        {
            await Task.Run(() => SkinManagerService.ReorganizeModsAsync(disableMods: DisableMods));
        }


        NavigationService.NavigateTo(typeof(CharactersViewModel).FullName!, null, true);
        WindowManagerService.ResizeWindowPercent(WindowManagerService.MainWindow, 80, 80);
        WindowManagerService.MainWindow.CenterOnScreen();
        NotificationManager.ShowNotification("Startup settings saved",
            $"Startup settings saved successfully to '{LocalSettingsService.GameScopedSettingsLocation}'",
            TimeSpan.FromSeconds(7));
#pragma warning disable CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
        Task.Run(async () =>
#pragma warning restore CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
        {
            await Task.Delay(TimeSpan.FromSeconds(7));
            NotificationManager.ShowNotification("JASM is still in alpha",
                "There will be bugs and things will most likely break. Anyway, hope you enjoy using Just Another Skin Manager!",
                TimeSpan.FromSeconds(20));
        });
    }


    [RelayCommand]
    private async Task BrowseGimiModFolderAsync()
    {
        await PathToGIMIFolderPicker.BrowseFolderPathAsync(App.MainWindow);
        if (PathToGIMIFolderPicker.PathHasValue &&
            !PathToModsFolderPicker.PathHasValue)
            PathToModsFolderPicker.Path = Path.Combine(PathToGIMIFolderPicker.Path!, "Mods");
    }


    [RelayCommand]
    private async Task BrowseModsFolderAsync()
        => await PathToModsFolderPicker.BrowseFolderPathAsync(App.MainWindow);

    public async void OnNavigatedTo(object parameter)
    {
        WindowManagerService.ResizeWindowPercent(WindowManagerService.MainWindow, 50, 60);
        WindowManagerService.MainWindow.CenterOnScreen();

        var settings =
            await LocalSettingsService.ReadOrCreateSettingAsync<ModManagerOptions>(ModManagerOptions.Section);

        await SetGameComboBoxValues();

        SetSelectedGame(await SelectedGameService.GetSelectedGameAsync());
        await SetGameInfo(SelectedGame.Value.ToString());
        SetPaths(settings);
        ReorganizeModsOnStartup = true;
    }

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
        var gameInfo = await global::GIMI_ModManager.Core.GamesService.GameService.GetGameInfoAsync(Enum.Parse<SupportedGames>(game));

        if (gameInfo is null)
        {
            Logger.LogError("Game info for {Game} is null", game);
            return;
        }

        ModelImporterName = gameInfo.GameModelImporterName;
        ModelImporterShortName = gameInfo.GameModelImporterShortName;
        GameBananaUrl = gameInfo.GameBananaUrl;
        ModelImporterUrl = gameInfo.GameModelImporterUrl;
        PathToGIMIFolderPicker.SetValidators(GimiFolderRootValidators.Validators(gameInfo.GameModelImporterExeNames));
    }

    private async Task SetGameComboBoxValues()
    {
        foreach (var supportedGame in Enum.GetValues<SupportedGames>())
        {
            var gameInfo = await global::GIMI_ModManager.Core.GamesService.GameService.GetGameInfoAsync(supportedGame);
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
        if (!string.IsNullOrWhiteSpace(settings.GimiRootFolderPath))
            PathToGIMIFolderPicker.Path = settings.GimiRootFolderPath;
        else
            PathToGIMIFolderPicker.Path = "";

        if (!string.IsNullOrWhiteSpace(settings.ModsFolderPath))
            PathToModsFolderPicker.Path = settings.ModsFolderPath;
        else
            PathToModsFolderPicker.Path = "";
    }


    public void OnNavigatedFrom()
    {
    }
}