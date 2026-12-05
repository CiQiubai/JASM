using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JASM.ModManager.Core.Contracts.Entities;
using JASM.ModManager.Core.Contracts.Results;
using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.GamesService.Models;
using JASM.ModManager.Core.Helpers;
using JASM.ModManager.Core.Services;
using JASM.ModManager.Core.Services.GameBanana;
using JASM.ModManager.WinUI.Contracts.Services;
using JASM.ModManager.WinUI.Contracts.ViewModels;
using JASM.ModManager.WinUI.Helpers;
using JASM.ModManager.WinUI.Models.Options;
using JASM.ModManager.WinUI.Models.Settings;
using JASM.ModManager.WinUI.Services;
using JASM.ModManager.WinUI.Services.AppManagement;
using JASM.ModManager.WinUI.Services.AppManagement.Updating;
using JASM.ModManager.WinUI.Services.ModHandling;
using JASM.ModManager.WinUI.Services.Notifications;
using JASM.ModManager.WinUI.Validators.PreConfigured;
using JASM.ModManager.WinUI.ViewModels.SettingsViewModels;
using JASM.ModManager.WinUI.ViewModels.SubVms;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using Windows.Storage.Pickers;

namespace JASM.ModManager.WinUI.ViewModels;

public partial class SettingsViewModel : ObservableRecipient, INavigationAware
{
    [Inject]
    public partial IThemeSelectorService ThemeSelectorService { get; }
    [Inject]
    public partial ILogger<SettingsViewModel> Logger { get; }
    [Inject]
    public partial ILocalSettingsService LocalSettingsService { get; }
    [Inject]
    public partial INavigationViewService NavigationViewService { get; }
    [Inject]
    public partial IWindowManagerService WindowManagerService { get; }
    [Inject]
    public partial ISkinManagerService SkinManagerService { get; }
    [Inject]
    public partial IGameService GameService { get; }
    [Inject]
    public partial ILanguageLocalizer Localizer { get; }
    [Inject]
    public partial AutoUpdaterService AutoUpdaterService { get; }
    [Inject]
    public partial SelectedGameService SelectedGameService { get; }
    [Inject]
    public partial ModUpdateAvailableChecker ModUpdateAvailableChecker { get; }
    [Inject]
    public partial LifeCycleService LifeCycleService { get; }
    [Inject]
    public partial INavigationService NavigationService { get; }
    [Inject]
    public partial ModArchiveRepository ModArchiveRepository { get; }
    [Inject]
    public partial NotificationManager NotificationManager { get; }
    [Inject]
    public partial UpdateChecker UpdateChecker { get; }
    [Inject]
    public partial ElevatorService ElevatorService { get; }

    [Inject]
    public partial GenshinProcessManager GenshinProcessManager { get; }

    [Inject]
    public partial ThreeDMigtoProcessManager ThreeDMigtoProcessManager { get; }

    [Inject]
    public partial IUiDispatcher UiDispatcher { get; }

    [Inject]
    public partial IGameDiscoveryService GameDiscoveryService { get; }

    /// <summary>
    /// 获取或设置是否正在自动探测安装位置。
    /// </summary>
    [ObservableProperty]
    public partial bool IsAutoDetecting { get; set; }

    /// <summary>
    /// 获取或设置自动探测的结果提示。
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowAutoDetectStatus))]
    public partial string? AutoDetectStatus { get; set; }

    /// <summary>
    /// 获取是否应显示自动探测结果提示。
    /// </summary>
    public bool ShowAutoDetectStatus => !string.IsNullOrWhiteSpace(AutoDetectStatus);


    [ObservableProperty]
    public partial ElementTheme ElementTheme { get; set; }

    [ObservableProperty]
    public partial string VersionDescription { get; set; }

    [ObservableProperty]
    public partial string LatestVersion { get; set; } = string.Empty;
    [ObservableProperty]
    public partial bool ShowNewVersionAvailable { get; set; } = false;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(IgnoreNewVersionCommand))]
    public partial bool CanIgnoreUpdate { get; set; } = false;

    [ObservableProperty]
    public partial ObservableCollection<string> Languages { get; set; } = new();
    [ObservableProperty]
    public partial string SelectedLanguage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial ObservableCollection<string> Games { get; set; } =
        new(Enum.GetValues<SupportedGames>().Select(game => game.ToString()));

    [ObservableProperty]
    public partial string SelectedGame { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ModCheckerStatus { get; set; } = global::JASM.ModManager.WinUI.Services.ModHandling.ModUpdateAvailableChecker.RunningState.Waiting.ToString();

    [ObservableProperty]
    public partial bool IsModUpdateCheckerEnabled { get; set; } = false;

    [ObservableProperty]
    public partial DateTime? NextModCheckTime { get; set; } = null;

    [ObservableProperty]
    public partial bool CharacterAsSkinsCheckbox { get; set; } = false;

    [ObservableProperty]
    public partial int MaxCacheLimit { get; set; }

    [ObservableProperty]
    public partial Uri ArchiveCacheFolderPath { get; set; }

    [ObservableProperty]
    public partial bool PersistWindowSize { get; set; } = false;

    [ObservableProperty]
    public partial bool PersistWindowPosition { get; set; } = false;

    private Dictionary<string, string> _nameToLangCode = new();

    public PathPicker PathToGIMIFolderPicker { get; private set; } = null!;
    public PathPicker PathToModsFolderPicker { get; private set; } = null!;

    [ObservableProperty]
    public partial bool LegacyCharacterDetails { get; set; }


    private static bool _showElevatorStartDialog = true;

    private ModManagerOptions? _modManagerOptions = null!;

    [ObservableProperty]
    public partial string ModCacheSizeGB { get; set; } = string.Empty;

    partial void OnInjected()
    {
        ElementTheme = ThemeSelectorService.Theme;
        VersionDescription = GetVersionDescription();

        UpdateChecker.NewVersionAvailable += UpdateCheckerOnNewVersionAvailable;

        if (UpdateChecker.LatestRetrievedVersion is not null &&
            UpdateChecker.LatestRetrievedVersion != UpdateChecker.CurrentVersion)
        {
            LatestVersion = VersionFormatter(UpdateChecker.LatestRetrievedVersion);
            ShowNewVersionAvailable = true;
            if (UpdateChecker.LatestRetrievedVersion != UpdateChecker.IgnoredVersion)
                CanIgnoreUpdate = true;
        }

        ArchiveCacheFolderPath = ModArchiveRepository.ArchiveDirectory;

        _modManagerOptions = LocalSettingsService.ReadSetting<ModManagerOptions>(ModManagerOptions.Section);
        PathToGIMIFolderPicker = new PathPicker();
        PathToModsFolderPicker = new PathPicker(ModsFolderValidator.Validators);

        CharacterAsSkinsCheckbox = _modManagerOptions?.CharacterSkinsAsCharacters ?? false;

        PathToGIMIFolderPicker.Path = _modManagerOptions?.GimiRootFolderPath;
        PathToModsFolderPicker.Path = _modManagerOptions?.ModsFolderPath;


        PathToGIMIFolderPicker.IsValidChanged += (sender, args) => SaveSettingsCommand.NotifyCanExecuteChanged();
        PathToModsFolderPicker.IsValidChanged +=
            (sender, args) => SaveSettingsCommand.NotifyCanExecuteChanged();

        // 直接赋值不会触发文本框事件，需要显式校验以同步"更新"按钮状态
        PathToGIMIFolderPicker.Validate();
        PathToModsFolderPicker.Validate();


        PathToGIMIFolderPicker.PropertyChanged += (sender, args) =>
        {
            if (args.PropertyName == nameof(PathPicker.Path))
                SaveSettingsCommand.NotifyCanExecuteChanged();
        };

        PathToModsFolderPicker.PropertyChanged += (sender, args) =>
        {
            if (args.PropertyName == nameof(PathPicker.Path))
                SaveSettingsCommand.NotifyCanExecuteChanged();
        };
        ElevatorService.CheckStatus();

        MaxCacheLimit = LocalSettingsService.ReadSetting<ModArchiveSettings>(ModArchiveSettings.Key)
            ?.MaxLocalArchiveCacheSizeGb ?? new ModArchiveSettings().MaxLocalArchiveCacheSizeGb;
        SetCacheString(MaxCacheLimit);

        var cultures = CultureInfo.GetCultures(CultureTypes.AllCultures);
        cultures = cultures.Append(new CultureInfo("zh-cn")).ToArray();


        var supportedCultures = Localizer.AvailableLanguages.Select(l => l.LanguageCode).ToArray();

        foreach (var culture in cultures)
        {
            if (!supportedCultures.Contains(culture.Name.ToLower()))
                continue;

            Languages.Add(culture.NativeName);
            _nameToLangCode.Add(culture.NativeName, culture.Name.ToLower());

            if (Localizer.CurrentLanguage.Equals(culture))
                SelectedLanguage = culture.NativeName;
        }

        ModCheckerStatus = Localizer.GetLocalizedStringOrDefault(ModUpdateAvailableChecker.Status.ToString(),
            ModUpdateAvailableChecker.Status.ToString());
        NextModCheckTime = ModUpdateAvailableChecker.NextRunAt;
        ModUpdateAvailableChecker.OnUpdateCheckerEvent += (sender, args) =>
        {
            UiDispatcher.TryEnqueue(() =>
            {
                ModCheckerStatus = Localizer.GetLocalizedStringOrDefault(ModUpdateAvailableChecker.Status.ToString(),
                    ModUpdateAvailableChecker.Status.ToString());
                NextModCheckTime = args.NextRunAt;
            });
        };
    }


    [RelayCommand]
    private async Task SwitchThemeAsync(ElementTheme param)
    {
        if (ElementTheme != param)
        {
            var result = await WindowManagerService.ShowDialogAsync(new ContentDialog()
            {
                Title = Localizer.GetLocalizedStringOrDefault("/Dialogs/RestartRequired", "Restart required"),
                Content = new TextBlock()
                {
                    Text = Localizer.GetLocalizedStringOrDefault("/Dialogs/ThemeRestartRequiredText",
                        "You'll need to restart the application for the theme to take effect or else the application will become unstable. " +
                        "This is most likely me not configuring the theming correctly. Dark Mode is the recommended theme.\n\n" +
                        "Sorry for the inconvenience."),
                    TextWrapping = TextWrapping.Wrap
                },
                PrimaryButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Restart", "Restart"),
                CloseButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Cancel", "Cancel"),
                DefaultButton = ContentDialogButton.Primary
            });

            if (result != ContentDialogResult.Primary)
                return;

            ElementTheme = param;
            await ThemeSelectorService.SetThemeAsync(param);
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/Restarting", "Restarting..."), Localizer.GetLocalizedStringOrDefault("/Notifications/TheApplicationWillRestartNow", "The application will restart now."),
                null);
            await RestartAppAsync();
        }
    }

    [RelayCommand]
    private async Task WindowSizePositionToggle(string? type)
    {
        if (type != "size" && type != "position")
            return;

        var windowSettings =
            await LocalSettingsService.ReadOrCreateSettingAsync<ScreenSizeSettings>(ScreenSizeSettings.Key);

        if (type == "size")
        {
            PersistWindowSize = !PersistWindowSize;
            windowSettings.PersistWindowSize = PersistWindowSize;
        }
        else
        {
            PersistWindowPosition = !PersistWindowPosition;
            windowSettings.PersistWindowPosition = PersistWindowPosition;
        }

        await LocalSettingsService.SaveSettingAsync(ScreenSizeSettings.Key, windowSettings).ConfigureAwait(false);
    }

    private static string GetVersionDescription()
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version!;

        return
            $"{"AppDisplayName".GetLocalized()} - {VersionFormatter(version)}";
    }


    private bool ValidFolderSettings()
    {
        return PathToGIMIFolderPicker.IsValid && PathToModsFolderPicker.IsValid &&
               PathToGIMIFolderPicker.Path != PathToModsFolderPicker.Path &&
               (PathToGIMIFolderPicker.Path != _modManagerOptions?.GimiRootFolderPath ||
                PathToModsFolderPicker.Path != _modManagerOptions?.ModsFolderPath);
    }


    [RelayCommand(CanExecute = nameof(ValidFolderSettings))]
    private async Task SaveSettings()
    {
        var dialog = new ContentDialog();
        dialog.XamlRoot = WindowManagerService.MainWindow.Content.XamlRoot;
        dialog.Style = Application.Current.Resources["DefaultContentDialogStyle"] as Style;
        dialog.Title = Localizer.GetLocalizedStringOrDefault("/Dialogs/UpdateFolderPaths", "Update Folder Paths?");
        dialog.CloseButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Cancel", "Cancel");
        dialog.PrimaryButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Save", "Save");
        dialog.DefaultButton = ContentDialogButton.Primary;
        dialog.Content = Localizer.GetLocalizedStringOrDefault("/Dialogs/DoYouWantToSaveTheNewFolderPathsTheAppWillRestartAfterwards", "Do you want to save the new folder paths? The App will restart afterwards.");

        var result = await dialog.ShowAsync();

        if (result == ContentDialogResult.Primary)
        {
            var modManagerOptions = await LocalSettingsService.ReadSettingAsync<ModManagerOptions>(
                ModManagerOptions.Section) ?? new ModManagerOptions();

            modManagerOptions.GimiRootFolderPath = PathToGIMIFolderPicker.Path;
            modManagerOptions.ModsFolderPath = PathToModsFolderPicker.Path;

            await LocalSettingsService.SaveSettingAsync(ModManagerOptions.Section,
                modManagerOptions);
            Logger.LogInformation("Saved startup settings: {@ModManagerOptions}", modManagerOptions);
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/SettingsSavedRestartingApp", "Settings saved. Restarting App..."), "", TimeSpan.FromSeconds(2));


            await RestartAppAsync();
        }
    }

    [RelayCommand]
    private async Task BrowseGimiFolderAsync()
    {
        await PathToGIMIFolderPicker.BrowseFolderPathAsync(WindowManagerService.MainWindow);
        if (PathToGIMIFolderPicker.PathHasValue &&
            !PathToModsFolderPicker.PathHasValue)
            PathToModsFolderPicker.Path = Path.Combine(PathToGIMIFolderPicker.Path!, "Mods");
    }


    [RelayCommand]
    private async Task BrowseModsFolderAsync()
    {
        await PathToModsFolderPicker.BrowseFolderPathAsync(WindowManagerService.MainWindow);
    }

    /// <summary>
    /// 自动探测当前游戏的安装位置与模型导入器，并在用户确认后填入路径输入框。
    /// </summary>
    /// <param name="cancellationToken">取消标记。</param>
    [RelayCommand]
    private async Task AutoDetectAsync(CancellationToken cancellationToken)
    {
        if (IsAutoDetecting)
            return;

        IsAutoDetecting = true;
        AutoDetectStatus = null;

        try
        {
            var game = await ResolveSelectedGameAsync();
            var result = await GameDiscoveryService.DiscoverGameAsync(game,
                _modManagerOptions?.GimiRootFolderPath, cancellationToken);

            if (result is null)
            {
                AutoDetectStatus = Localizer.GetLocalizedStringOrDefault("/SettingsPage/AutoDetectNotFound",
                    "No installation was detected. Please select the folders manually.");
                return;
            }

            var applied = await ApplyDiscoveryResultAsync(result);
            AutoDetectStatus = BuildAutoDetectStatus(result, applied);
        }
        catch (OperationCanceledException)
        {
            // 页面离开导致的取消无需提示
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Auto detect failed");
            AutoDetectStatus = Localizer.GetLocalizedStringOrDefault("/SettingsPage/AutoDetectFailed",
                "Auto-detect failed. Please select the folders manually.");
        }
        finally
        {
            IsAutoDetecting = false;
        }
    }

    private async Task<SupportedGames> ResolveSelectedGameAsync()
    {
        if (Enum.TryParse<SupportedGames>(SelectedGame, out var game))
            return game;

        var storedGame = await SelectedGameService.GetSelectedGameAsync();
        return Enum.TryParse<SupportedGames>(storedGame, out var stored) ? stored : SupportedGames.Genshin;
    }

    private async Task<bool> ApplyDiscoveryResultAsync(GameDiscoveryResult result)
    {
        var hasExistingPath = PathToGIMIFolderPicker.PathHasValue || PathToModsFolderPicker.PathHasValue;

        if (hasExistingPath && !await ConfirmAutoDetectOverwriteAsync())
            return false;

        var applied = false;

        if (!string.IsNullOrWhiteSpace(result.ImporterRootPath))
        {
            PathToGIMIFolderPicker.Path = result.ImporterRootPath;
            applied = true;
        }

        if (!string.IsNullOrWhiteSpace(result.ModsFolderPath))
        {
            PathToModsFolderPicker.Path = result.ModsFolderPath;
            applied = true;
        }

        if (!applied)
            return false;

        // 直接赋值不会触发文本框事件，需要显式校验以同步"更新"按钮状态
        PathToGIMIFolderPicker.Validate();
        PathToModsFolderPicker.Validate();
        SaveSettingsCommand.NotifyCanExecuteChanged();

        return true;
    }

    private async Task<bool> ConfirmAutoDetectOverwriteAsync()
    {
        var dialog = new ContentDialog
        {
            Title = Localizer.GetLocalizedStringOrDefault("/SettingsPage/AutoDetectOverwriteTitle",
                "Replace current paths?"),
            Content = new TextBlock
            {
                Text = Localizer.GetLocalizedStringOrDefault("/SettingsPage/AutoDetectOverwriteBody",
                    "Auto-detect found a location that differs from the paths you already entered. Do you want to replace them?"),
                TextWrapping = TextWrapping.WrapWholeWords
            },
            PrimaryButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Yes", "Yes"),
            CloseButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Cancel", "Cancel"),
            DefaultButton = ContentDialogButton.Primary,
            Style = Application.Current.Resources["DefaultContentDialogStyle"] as Style
        };

        return await WindowManagerService.ShowDialogAsync(dialog) == ContentDialogResult.Primary;
    }

    private string BuildAutoDetectStatus(GameDiscoveryResult result, bool applied)
    {
        if (!applied)
            return Localizer.GetLocalizedStringOrDefault("/SettingsPage/AutoDetectCancelled", "Auto-detect cancelled.");

        if (result.HasImporter && result.IsGameInstalled)
        {
            return Localizer.GetFormattedStringOrDefault("/SettingsPage/AutoDetectFound",
                "Found the game and its model importer. Importer root: {0}", result.ImporterRootPath);
        }

        if (result.HasImporter)
        {
            return Localizer.GetFormattedStringOrDefault("/SettingsPage/AutoDetectImporterOnly",
                "Found the model importer but not the game itself. Importer root: {0}", result.ImporterRootPath);
        }

        return Localizer.GetLocalizedStringOrDefault("/SettingsPage/AutoDetectGameOnly",
            "Found the game installation but not the model importer. Please select the importer folder manually.");
    }

    [RelayCommand]
    private async Task ReorganizeModsAsync()
    {
        var result = await WindowManagerService.ShowDialogAsync(new ContentDialog()
        {
            Title = Localizer.GetLocalizedStringOrDefault("/Dialogs/ReorganizeMods", "Reorganize Mods?"),
            Content = new TextBlock()
            {
                Text = Localizer.GetLocalizedStringOrDefault("/Dialogs/ReorganizeModsText",
                    "Do you want to reorganize the Mods folder?\n" +
                    "This will prompt the application to sort existing mods that are directly in the Mods folder and Others folder, into folders assigned to their respective characters.\n\n" +
                    "Any mods that can't be reasonably matched will be placed in an 'Others' folder. While the mods already in 'Others' folder will remain there."),
                TextWrapping = TextWrapping.WrapWholeWords,
                IsTextSelectionEnabled = true
            },
            PrimaryButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Yes", "Yes"),
            DefaultButton = ContentDialogButton.Primary,
            CloseButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Cancel", "Cancel"),
            Style = Application.Current.Resources["DefaultContentDialogStyle"] as Style
        });

        if (result == ContentDialogResult.Primary)
        {
            NavigationViewService.IsEnabled = false;

            try
            {
                var movedModsCount = await Task.Run(() =>
                    SkinManagerService.ReorganizeModsAsync()); // Mods folder

                movedModsCount += await Task.Run(() =>
                    SkinManagerService.ReorganizeModsAsync(
                        GameService.GetCharacterByIdentifier(GameService.OtherCharacterInternalName)!
                            .InternalName)); // Others folder

                await SkinManagerService.RefreshModsAsync();

                if (movedModsCount == -1)
                    NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ModsReorganizationFailed", "Mods reorganization failed."),
                        Localizer.GetLocalizedStringOrDefault("/Notifications/SeeLogsForMoreDetails", "See logs for more details."), TimeSpan.FromSeconds(5));

                else
                    NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ModsReorganized", "Mods reorganized."),
                        $"Moved {movedModsCount} mods to character folders", TimeSpan.FromSeconds(5));
            }
            finally
            {
                NavigationViewService.IsEnabled = true;
            }
        }
    }

    /// <summary>
    /// 强制重新扫描所有对象的模组文件夹，并从磁盘重新读取每个模组的设置文件。
    /// 这是 <see cref="ReorganizeModsAsync"/> 的非破坏性对应操作：不会移动任何文件夹，
    /// 只丢弃内存中的模组索引并依据文件系统重建。
    /// </summary>
    [RelayCommand]
    private async Task RefreshModsAsync()
    {
        NavigationViewService.IsEnabled = false;

        try
        {
            var result = await Task.Run(() => SkinManagerService.RefreshModsAsync());

            var message = Localizer.GetFormattedStringOrDefault("/Dialogs/ModRefreshSummary",
                "{0} new mod(s) found, {1} no longer present.",
                result.ModsTracked.Count, result.ModsUntracked.Count);

            if (result.ModsDuplicate.Count != 0)
                message += Localizer.GetFormattedStringOrDefault("/Dialogs/ModRefreshDuplicates",
                    "\n{0} duplicate folder(s) were renamed.", result.ModsDuplicate.Count);

            if (result.Errors.Count != 0)
                message += Localizer.GetFormattedStringOrDefault("/Dialogs/ModRefreshErrors",
                    "\n{0} folder(s) could not be read. See logs for details.", result.Errors.Count);

            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ModsRefreshed", "Mods refreshed"), message, TimeSpan.FromSeconds(5));

            Logger.LogInformation(
                "Manual mod refresh: {Tracked} tracked, {Untracked} untracked, {Duplicate} duplicates, {Errors} errors",
                result.ModsTracked.Count, result.ModsUntracked.Count, result.ModsDuplicate.Count, result.Errors.Count);
        }
        finally
        {
            NavigationViewService.IsEnabled = true;
        }
    }


    private async Task RestartAppAsync(int delay = 2)
    {
        NavigationViewService.IsEnabled = false;

        await Task.Delay(TimeSpan.FromSeconds(delay));

        await LifeCycleService.RestartAsync(notifyOnError: true);
    }

    private bool CanStartElevator()
    {
        return ElevatorService.CanStartElevator;
    }

    // Elevator 状态变化时刷新“Start Elevator”命令的可用性
    private void ElevatorStatusChangedHandler(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ElevatorService.ElevatorStatus))
            StartElevatorCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanStartElevator))]
    private async Task StartElevator()
    {
        var text = new TextBlock
        {
            TextWrapping = TextWrapping.WrapWholeWords,
            Text = Localizer.GetLocalizedStringOrDefault("/Settings/StartElevatorDialogText") ??
                   "Press Start to launch the Elevator. The Elevator is an elevated (admin) process that is used for communication with the Genshin game process.\n\n" +
                   "While the Elevator is active, you can press F10 within this App to refresh active mods in Genshin.\n\n" +
                   "Enabling and disabling mods will also automatically refresh active mods in Genshin " +
                   "The Elevator process should automatically close when this program is closed.\n\n" +
                   "After pressing Start, a User Account Control (UAC) prompt will appear to confirm the elevation.\n\n" +
                   "(This requires that Genshin and that 3Dmigoto is running, when pressing F10\n\n" +
                   "Check the FAQ on the JASM github to download it separately as it gets flagged as malware.",
            Margin = new Thickness(0, 0, 0, 12),
            IsTextSelectionEnabled = true
        };


        var doNotShowAgainCheckBox = new CheckBox
        {
            Content = Localizer.GetLocalizedStringOrDefault("/Settings/StartElevatorDialogDontShowContent") ??
                      "Don't Show this Again",
            IsChecked = false
        };

        var stackPanel = new StackPanel
        {
            Children =
            {
                text,
                doNotShowAgainCheckBox
            }
        };


        var dialog = new ContentDialog
        {
            Title = Localizer.GetLocalizedStringOrDefault("/Settings/StartElevatorDialogTitle") ??
                    "Start Elevator Process?",
            Content = stackPanel,
            DefaultButton = ContentDialogButton.Primary,
            CloseButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Cancel", "Cancel"),
            PrimaryButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Start", "Start"),
            XamlRoot = WindowManagerService.MainWindow.Content.XamlRoot
        };

        var start = true;

        if (_showElevatorStartDialog)
        {
            var result = await dialog.ShowAsync();
            start = result == ContentDialogResult.Primary;
            if (start)
                _showElevatorStartDialog = !doNotShowAgainCheckBox.IsChecked == true;
        }

        if (start && ElevatorService.ElevatorStatus == ElevatorStatus.NotRunning)
            try
            {
                ElevatorService.StartElevator();
            }
            catch (Win32Exception e)
            {
                NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/UnableToStartElevator", "Unable to start Elevator"), e.Message, TimeSpan.FromSeconds(10));
                _showElevatorStartDialog = true;
            }
    }

    private bool CanResetGenshinExePath()
    {
        return GenshinProcessManager.ProcessStatus != ProcessStatus.NotInitialized;
    }

    [RelayCommand(CanExecute = nameof(CanResetGenshinExePath))]
    private async Task ResetGenshinExePath()
    {
        await GenshinProcessManager.ResetProcessOptions();
    }

    private bool CanReset3DmigotoPath()
    {
        return ThreeDMigtoProcessManager.ProcessStatus != ProcessStatus.NotInitialized;
    }

    [RelayCommand(CanExecute = nameof(CanReset3DmigotoPath))]
    private async Task Reset3DmigotoPath()
    {
        await ThreeDMigtoProcessManager.ResetProcessOptions();
    }

    private void UpdateCheckerOnNewVersionAvailable(object? sender, global::JASM.ModManager.WinUI.Services.AppManagement.Updating.UpdateChecker.NewVersionEventArgs e)
    {
        UiDispatcher.TryEnqueue(() =>
        {
            if (e.Version == new Version())
            {
                CanIgnoreUpdate = UpdateChecker.LatestRetrievedVersion != UpdateChecker.IgnoredVersion;
                return;
            }

            LatestVersion = VersionFormatter(e.Version);
        });
    }

    private static string VersionFormatter(Version version)
    {
        return $"v{version.Major}.{version.Minor}.{version.Build}";
    }

    [RelayCommand(CanExecute = nameof(CanIgnoreUpdate))]
    private async Task IgnoreNewVersion()
    {
        await UpdateChecker.IgnoreCurrentVersionAsync();
    }

    [ObservableProperty]
    public partial bool ExportingMods { get; set; } = false;
    [ObservableProperty]
    public partial int ExportProgress { get; set; } = 0;
    [ObservableProperty]
    public partial string ExportProgressText { get; set; } = string.Empty;
    [ObservableProperty]
    public partial string? CurrentModName { get; set; }

    [RelayCommand]
    private async Task ExportMods(ContentDialog contentDialog)
    {
        var dialog = new ContentDialog()
        {
            PrimaryButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Export", "Export"),
            IsPrimaryButtonEnabled = true,
            CloseButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Cancel", "Cancel"),
            DefaultButton = ContentDialogButton.Primary
        };

        dialog.Title = Localizer.GetLocalizedStringOrDefault("/Dialogs/ExportMods", "Export Mods");

        dialog.ContentTemplate = contentDialog.ContentTemplate;

        var model = new ExportModsDialogModel(GameService.GetAllModdableObjects());
        dialog.DataContext = model;
        var result = await WindowManagerService.ShowDialogAsync(dialog);

        if (result != ContentDialogResult.Primary)
            return;

        var folderPicker = new FolderPicker();
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(WindowManagerService.MainWindow);
        WinRT.Interop.InitializeWithWindow.Initialize(folderPicker, hwnd);
        folderPicker.FileTypeFilter.Add("*");
        var folder = await folderPicker.PickSingleFolderAsync();
        if (folder == null)
            return;

        ExportingMods = true;
        NavigationViewService.IsEnabled = false;

        var charactersToExport =
            model.CharacterModsToBackup.Where(modList => modList.IsChecked).Select(ch => ch.Character);
        var modsList = new List<ICharacterModList>();
        foreach (var character in charactersToExport)
            modsList.Add(SkinManagerService.GetCharacterModList(character.InternalName));

        try
        {
            SkinManagerService.ModExportProgress += HandleProgressEvent;
            await Task.Run(() =>
            {
                SkinManagerService.ExportMods(modsList, folder.Path,
                    removeLocalJasmSettings: model.RemoveJasmSettings, zip: false,
                    keepCharacterFolderStructure: model.KeepFolderStructure, setModStatus: model.SetModStatus);
            });
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ModsExported", "Mods exported"), $"Mods exported to {folder.Path}",
                TimeSpan.FromSeconds(5));
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Error exporting mods");
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ErrorExportingMods", "Error exporting mods"), e.Message, TimeSpan.FromSeconds(10));
        }
        finally
        {
            SkinManagerService.ModExportProgress -= HandleProgressEvent;
            ExportingMods = false;
            NavigationViewService.IsEnabled = true;
        }
    }

    private void HandleProgressEvent(object? sender, ExportProgress args)
    {
        UiDispatcher.TryEnqueue(() =>
        {
            ExportProgress = args.Progress;
            ExportProgressText = args.Operation;
            CurrentModName = args.ModName;
        });
    }


    [RelayCommand]
    private async Task SelectLanguage(string selectedLanguageName)
    {
        if (_nameToLangCode.TryGetValue(selectedLanguageName, out var langCode))
        {
            if (langCode == Localizer.CurrentLanguage.LanguageCode)
                return;

            var restartDialog = new ContentDialog()
            {
                Title = Localizer.GetLocalizedStringOrDefault("/Dialogs/RestartRequired2", "Restart Required"),
                Content = new TextBlock()
                {
                    Text = Localizer.GetLocalizedStringOrDefault("/Settings/ChangeLanguageDialogText",
                        defaultValue:
                        "Changing the language requires a restart of the application.\n" +
                        "This is required to ensure that the application is configured correctly for the selected language.\n\n" +
                        "Do you want to change the language?"),
                    TextWrapping = TextWrapping.WrapWholeWords,
                    IsTextSelectionEnabled = true
                },
                PrimaryButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/ChangeLanguageAndRestart", "Change Language and restart"),
                CloseButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Cancel", "Cancel"),
                DefaultButton = ContentDialogButton.Primary
            };

            var result = await WindowManagerService.ShowDialogAsync(restartDialog);

            var currentLanguage = Localizer.CurrentLanguage.LanguageName;
            if (result != ContentDialogResult.Primary)
            {
                SelectedLanguage = currentLanguage;
                return;
            }

            await Localizer.SetLanguageAsync(langCode);

            var appSettings = await LocalSettingsService.ReadOrCreateSettingAsync<AppSettings>(AppSettings.Key);
            appSettings.Language = langCode;
            await LocalSettingsService.SaveSettingAsync(AppSettings.Key, appSettings);
            currentLanguage = Localizer.CurrentLanguage.LanguageName;
            SelectedLanguage = currentLanguage;

            await RestartAppAsync();
        }
    }

    [RelayCommand]
    private async Task UpdateJasmAsync()
    {
        StartSelfUpdateResult result;
        try
        {
            result = AutoUpdaterService.StartSelfUpdateProcess();
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Error starting update process");
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ErrorStartingUpdateProcess", "Error starting update process"), e.Message, TimeSpan.FromSeconds(10));
            return;
        }

        if (result is JasmError[] errors && errors.Length > 0)
        {
            var errorMessages = errors.Select(e => e.Message).ToArray();
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/CouldNotStartUpdateProcess", "Could not start update process"), string.Join('\n', errorMessages),
                TimeSpan.FromSeconds(10));
            return;
        }

        // 更新器已经起来，退出交给统一的关闭流程，避免绕开清理直接 Exit。
        await LifeCycleService.ShutdownAsync();
    }


    [RelayCommand]
    private async Task SelectGameAsync(string? game)
    {
        var jasmSelectedGame = await SelectedGameService.GetSelectedGameAsync();

        if (game.IsNullOrEmpty() || game == jasmSelectedGame)
            return;

        var switchGameDialog = new ContentDialog()
        {
            Title = Localizer.GetLocalizedStringOrDefault("/Dialogs/SwitchGame", "Switch Game"),
            Content = new TextBlock()
            {
                Text = Localizer.GetLocalizedStringOrDefault("/Dialogs/SwitchGameText",
                    "Switching games will restart the application. " +
                    "This is required to ensure that the application is configured correctly for the selected game.\n\n" +
                    "Do you want to switch games?"),
                TextWrapping = TextWrapping.WrapWholeWords
            },

            PrimaryButtonText = Localizer.GetFormattedStringOrDefault("/Dialogs/SwitchToGame", "Switch to {0}",
                game),
            CloseButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Cancel", "Cancel"),
            DefaultButton = ContentDialogButton.Primary
        };

        var result = await WindowManagerService.ShowDialogAsync(switchGameDialog);

        if (result != ContentDialogResult.Primary)
        {
            SelectedGame = game;
            return;
        }

        await SelectedGameService.SetSelectedGame(game);
        await RestartAppAsync(0).ConfigureAwait(false);
    }

    [RelayCommand]
    private async Task ToggleCharacterSkinsAsCharacters()
    {
        var modManagerOptions =
            await LocalSettingsService.ReadOrCreateSettingAsync<ModManagerOptions>(ModManagerOptions.Section);

        var result = await new CharacterSkinsDialog().ShowDialogAsync(modManagerOptions.CharacterSkinsAsCharacters);

        if (result != ContentDialogResult.Primary)
        {
            CharacterAsSkinsCheckbox = modManagerOptions.CharacterSkinsAsCharacters;
            return;
        }


        modManagerOptions.CharacterSkinsAsCharacters = !modManagerOptions.CharacterSkinsAsCharacters;

        await LocalSettingsService.SaveSettingAsync(ModManagerOptions.Section, modManagerOptions);

        CharacterAsSkinsCheckbox = modManagerOptions.CharacterSkinsAsCharacters;

        await RestartAppAsync().ConfigureAwait(false);
    }

    [RelayCommand]
    private Task NavigateToCommandsSettings()
    {
        NavigationService.NavigateTo(typeof(CommandsSettingsViewModel).FullName!,
            transitionInfo: new SlideNavigationTransitionInfo() { Effect = SlideNavigationTransitionEffect.FromRight });
        return Task.CompletedTask;
    }

    [RelayCommand]
    private async Task ToggleModUpdateChecker()
    {
        var modUpdateCheckerSettings =
            await LocalSettingsService.ReadOrCreateSettingAsync<BackGroundModCheckerSettings>(
                BackGroundModCheckerSettings.Key);

        await Task.Run(async () =>
        {
            if (modUpdateCheckerSettings.Enabled)
                await ModUpdateAvailableChecker.DisableAutoCheckerAsync();
            else
                await ModUpdateAvailableChecker.EnableAutoCheckerAsync();

            await Task.Delay(1000).ConfigureAwait(false);
        });

        modUpdateCheckerSettings = await LocalSettingsService.ReadOrCreateSettingAsync<BackGroundModCheckerSettings>(
            BackGroundModCheckerSettings.Key);

        IsModUpdateCheckerEnabled = modUpdateCheckerSettings.Enabled;
    }

    public async Task OnNavigatedToAsync(object parameter)
    {
        ElevatorService.PropertyChanged += ElevatorStatusChangedHandler;
        SelectedGame = await SelectedGameService.GetSelectedGameAsync();
        var modUpdateCheckerOptions =
            await LocalSettingsService.ReadOrCreateSettingAsync<BackGroundModCheckerSettings>(
                BackGroundModCheckerSettings.Key);

        IsModUpdateCheckerEnabled = modUpdateCheckerOptions.Enabled;
        var gameInfo = await GameService.GetGameInfoAsync(Enum.Parse<SupportedGames>(SelectedGame));

        if (gameInfo is not null)
        {
            PathToGIMIFolderPicker.SetValidators(GimiFolderRootValidators.Validators(gameInfo.GameModelImporterExeNames));
        }

        var windowSettings =
            await LocalSettingsService.ReadOrCreateSettingAsync<ScreenSizeSettings>(ScreenSizeSettings.Key);

        var characterDetailsSettings = await LocalSettingsService.ReadCharacterDetailsSettingsAsync(SettingScope.App);

        PersistWindowSize = windowSettings.PersistWindowSize;
        PersistWindowPosition = windowSettings.PersistWindowPosition;
        await GenshinProcessManager.TryInitialize();
        await ThreeDMigtoProcessManager.TryInitialize();
        ModCacheSizeGB = ModArchiveRepository.GetTotalCacheSizeInGB().ToString("F");
    }

    [ObservableProperty]
    public partial string MaxCacheSizeString { get; set; } = string.Empty;

    private void SetCacheString(int value)
    {
        MaxCacheSizeString = $"{value} GB";
    }

    [RelayCommand]
    private async Task SetCacheLimit(int maxValue)
    {
        var modArchiveSettings =
            await LocalSettingsService.ReadOrCreateSettingAsync<ModArchiveSettings>(ModArchiveSettings.Key);

        modArchiveSettings.MaxLocalArchiveCacheSizeGb = maxValue;

        await LocalSettingsService.SaveSettingAsync(ModArchiveSettings.Key, modArchiveSettings);

        MaxCacheLimit = maxValue;
        SetCacheString(maxValue);
    }


    [RelayCommand]
    private static Task ShowCleanModsFolderDialogAsync()
    {
        var dialog = new ClearEmptyFoldersDialog();
        return dialog.ShowDialogAsync();
    }


    [RelayCommand]
    private Task ShowDisableAllModsDialogAsync()
    {
        var dialog = new DisableAllModsDialog();
        return dialog.ShowDialogAsync();
    }

    public void OnNavigatedFrom()
    {
        ElevatorService.PropertyChanged -= ElevatorStatusChangedHandler;
    }
}

public partial class ExportModsDialogModel : ObservableObject
{
    [ObservableProperty]
    public partial bool ZipMods { get; set; } = false;
    [ObservableProperty]
    public partial bool KeepFolderStructure { get; set; } = true;

    [ObservableProperty]
    public partial bool RemoveJasmSettings { get; set; } = false;

    public ObservableCollection<CharacterCheckboxModel> CharacterModsToBackup { get; set; } = new();

    public ObservableCollection<SetModStatus> SetModStatuses { get; set; } = new()
    {
        SetModStatus.KeepCurrent,
        SetModStatus.EnableAllMods,
        SetModStatus.DisableAllMods
    };

    [ObservableProperty]
    public partial SetModStatus SetModStatus { get; set; } = SetModStatus.KeepCurrent;

    public ExportModsDialogModel(IEnumerable<IModdableObject> characters)
    {
        SetModStatus = SetModStatus.KeepCurrent;
        foreach (var character in characters)
            CharacterModsToBackup.Add(new CharacterCheckboxModel(character));
    }
}

public partial class CharacterCheckboxModel : ObservableObject
{
    [ObservableProperty]
    public partial bool IsChecked { get; set; } = true;
    [ObservableProperty]
    public partial IModdableObject Character { get; set; }

    public CharacterCheckboxModel(IModdableObject character)
    {
        Character = character;
    }
}