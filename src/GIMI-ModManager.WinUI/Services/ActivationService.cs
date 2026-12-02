using CommunityToolkit.WinUI;
using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.GamesService;
using GIMI_ModManager.Core.Helpers;
using GIMI_ModManager.WinUI.Activation;
using GIMI_ModManager.WinUI.Contracts.Services;
using GIMI_ModManager.WinUI.Models.Options;
using GIMI_ModManager.WinUI.Models.Settings;
using GIMI_ModManager.WinUI.Services.AppManagement;
using GIMI_ModManager.WinUI.Services.AppManagement.Updating;
using GIMI_ModManager.WinUI.Services.ModHandling;
using GIMI_ModManager.WinUI.Services.Notifications;
using GIMI_ModManager.WinUI.Views;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Security.Principal;
using Windows.Graphics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace GIMI_ModManager.WinUI.Services;

/// <summary>
/// 应用激活服务：处理启动参数、单实例检测、启动期初始化以及启动后的弹窗提示。
/// </summary>
public class ActivationService : IActivationService
{
    private readonly ILogger<ActivationService> _logger;
    private readonly ShellPage _shell;
    private readonly IUiDispatcher _uiDispatcher;
    private readonly NotificationManager _notificationManager;
    private readonly ISkinManagerService _skinManagerService;
    private readonly INavigationViewService _navigationViewService;
    private readonly ActivationHandler<LaunchActivatedEventArgs> _defaultHandler;
    private readonly IEnumerable<IActivationHandler> _activationHandlers;
    private readonly IThemeSelectorService _themeSelectorService;
    private readonly ILocalSettingsService _localSettingsService;
    private readonly IGameService _gameService;
    private readonly ILanguageLocalizer _languageLocalizer;
    private readonly ElevatorService _elevatorService;
    private readonly GenshinProcessManager _genshinProcessManager;
    private readonly ThreeDMigtoProcessManager _threeDMigtoProcessManager;
    private readonly UpdateChecker _updateChecker;
    private readonly IWindowManagerService _windowManagerService;
    private readonly AutoUpdaterService _autoUpdaterService;
    private readonly SelectedGameService _selectedGameService;
    private readonly ModUpdateAvailableChecker _modUpdateAvailableChecker;
    private readonly ModNotificationManager _modNotificationManager;
    private readonly LifeCycleService _lifeCycleService;
    private readonly string[] _args = Environment.GetCommandLineArgs().Skip(1).ToArray();

    /// <summary>创建激活服务。</summary>
    /// <param name="defaultHandler">默认的启动激活处理器。</param>
    /// <param name="activationHandlers">其他可用的激活处理器集合。</param>
    /// <param name="themeSelectorService">主题选择服务。</param>
    /// <param name="localSettingsService">本地设置服务。</param>
    /// <param name="elevatorService">提权辅助进程服务。</param>
    /// <param name="genshinProcessManager">游戏进程管理器。</param>
    /// <param name="threeDMigtoProcessManager">3DMigoto 进程管理器。</param>
    /// <param name="updateChecker">应用更新检查器。</param>
    /// <param name="windowManagerService">窗口与对话框管理服务。</param>
    /// <param name="autoUpdaterService">自动更新服务。</param>
    /// <param name="gameService">游戏信息服务。</param>
    /// <param name="languageLocalizer">语言本地化器。</param>
    /// <param name="selectedGameService">当前选中游戏的服务。</param>
    /// <param name="modUpdateAvailableChecker">模组更新检查器。</param>
    /// <param name="modNotificationManager">模组通知管理器。</param>
    /// <param name="navigationViewService">导航视图服务。</param>
    /// <param name="skinManagerService">皮肤/模组管理服务。</param>
    /// <param name="notificationManager">通知管理器。</param>
    /// <param name="lifeCycleService">应用生命周期服务。</param>
    /// <param name="logger">日志记录器。</param>
    /// <param name="shell">应用外壳页面。</param>
    /// <param name="uiDispatcher">UI 线程调度接缝。</param>
    public ActivationService(ActivationHandler<LaunchActivatedEventArgs> defaultHandler,
        IEnumerable<IActivationHandler> activationHandlers, IThemeSelectorService themeSelectorService,
        ILocalSettingsService localSettingsService,
        ElevatorService elevatorService, GenshinProcessManager genshinProcessManager,
        ThreeDMigtoProcessManager threeDMigtoProcessManager, UpdateChecker updateChecker,
        IWindowManagerService windowManagerService, AutoUpdaterService autoUpdaterService, IGameService gameService,
        ILanguageLocalizer languageLocalizer, SelectedGameService selectedGameService,
        ModUpdateAvailableChecker modUpdateAvailableChecker,
        ModNotificationManager modNotificationManager, INavigationViewService navigationViewService,
        ISkinManagerService skinManagerService, NotificationManager notificationManager,
        LifeCycleService lifeCycleService, ILogger<ActivationService> logger, ShellPage shell,
        IUiDispatcher uiDispatcher)
    {
        _logger = logger;
        _shell = shell;
        _uiDispatcher = uiDispatcher;
        _defaultHandler = defaultHandler;
        _activationHandlers = activationHandlers;
        _themeSelectorService = themeSelectorService;
        _localSettingsService = localSettingsService;
        _elevatorService = elevatorService;
        _genshinProcessManager = genshinProcessManager;
        _threeDMigtoProcessManager = threeDMigtoProcessManager;
        _updateChecker = updateChecker;
        _windowManagerService = windowManagerService;
        _autoUpdaterService = autoUpdaterService;
        _gameService = gameService;
        _languageLocalizer = languageLocalizer;
        _selectedGameService = selectedGameService;
        _modUpdateAvailableChecker = modUpdateAvailableChecker;
        _modNotificationManager = modNotificationManager;
        _navigationViewService = navigationViewService;
        _skinManagerService = skinManagerService;
        _notificationManager = notificationManager;
        _lifeCycleService = lifeCycleService;
    }

    /// <summary>执行应用激活流程：处理启动参数、初始化服务、设置主窗口内容并显示启动弹窗。</summary>
    /// <param name="activationArgs">激活事件参数。</param>
    public async Task ActivateAsync(object activationArgs)
    {
        // 尽早挂上，否则启动期抛异常时窗口关闭会跳过清理。
        _windowManagerService.MainWindow.Closed += OnApplicationExit;

#if DEBUG
        _logger.LogInformation("JASM starting up in DEBUG mode...");
#elif RELEASE
        _logger.LogInformation("JASM starting up in RELEASE mode...");
#endif

        await HandleLaunchArgsAsync();

        // 检查是否已有另一个 JASM 实例在运行
        await CheckIfAlreadyRunningAsync();

        // 执行激活前的任务。
        await InitializeAsync();

        // 设置主窗口内容。
        if (_windowManagerService.MainWindow.Content == null)
        {
            _windowManagerService.MainWindow.Content = _shell;
        }

        // 通过 ActivationHandlers 处理激活。
        await HandleActivationAsync(activationArgs);

        // 激活主窗口。
        _windowManagerService.MainWindow.Activate();

        // 执行激活后的任务。
        await StartupAsync();

        // 显示弹窗
        ShowStartupPopups();
    }

    private async Task CheckIfAlreadyRunningAsync()
    {
        var isJasmRunningHWND = await IsJasmRunning();

        if (!isJasmRunningHWND.HasValue)
            return;

        var hWnd = isJasmRunningHWND.Value;

        _logger.LogInformation("JASM is already running, exiting...");
        try
        {
            PInvoke.ShowWindow(hWnd, SHOW_WINDOW_CMD.SW_RESTORE);
            PInvoke.SetWindowPos(hWnd, new HWND(IntPtr.Zero), 0, 0, 0, 0,
                SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER);
            PInvoke.SetForegroundWindow(hWnd);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Could not bring JASM to foreground");
            return;
        }

        // 清理会删掉临时目录，而那个目录正被另一个实例用着，所以直接退出。
        _lifeCycleService.ExitWithoutCleanup();
        await Task.Delay(-1);
    }


    private async Task<HWND?> IsJasmRunning()
    {
        nint? processHandle;
        try
        {
            processHandle = await _lifeCycleService.CheckIfAlreadyRunningAsync();
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Could not determine if JASM is already running. Assuming not");
            return null;
        }

        if (processHandle == null)
            return null;

        return new HWND(processHandle.Value);
    }

    private async Task HandleActivationAsync(object activationArgs)
    {
        var activationHandler = _activationHandlers.FirstOrDefault(h => h.CanHandle(activationArgs));


        if (activationHandler is not null)
        {
            _logger.LogDebug("Handling activation: {ActivationName}",
                activationHandler?.ActivationName);

            await activationHandler?.HandleAsync(activationArgs)!;
        }

        if (_defaultHandler.CanHandle(activationArgs))
        {
            _logger.LogDebug("Handling activation: {ActivationName}", _defaultHandler.ActivationName);
            await _defaultHandler.HandleAsync(activationArgs);
        }
    }

    private async Task InitializeAsync()
    {
        await _selectedGameService.InitializeAsync();
        await SetLanguage();
        await SetWindowSettings();
        await _themeSelectorService.InitializeAsync().ConfigureAwait(false);
        _notificationManager.Initialize();
    }


    private async Task StartupAsync()
    {
        await _themeSelectorService.SetRequestedThemeAsync();
        await _genshinProcessManager.TryInitialize();
        await _threeDMigtoProcessManager.TryInitialize();
        await _updateChecker.InitializeAsync();
        await _modUpdateAvailableChecker.InitializeAsync().ConfigureAwait(false);
        await Task.Run(() => _autoUpdaterService.UpdateAutoUpdater()).ConfigureAwait(false);
        await Task.Run(() => _elevatorService.Initialize()).ConfigureAwait(false);
    }

    // Windows 将最小化窗口的坐标记为 -32000，用于识别“最小化时保存的位置”
    const int MinimizedPosition = -32000;

    // 从本地设置恢复窗口大小、位置与全屏状态
    private async Task SetWindowSettings()
    {
        var screenSize = await _localSettingsService.ReadSettingAsync<ScreenSizeSettings>(ScreenSizeSettings.Key);
        if (screenSize == null)
            return;

        if (screenSize.PersistWindowSize && screenSize.Width != 0 && screenSize.Height != 0)
        {
            _logger.LogDebug($"Window size loaded: {screenSize.Width}x{screenSize.Height}");
            _windowManagerService.MainWindow.SetWindowSize(screenSize.Width, screenSize.Height);
        }

        if (screenSize.PersistWindowPosition)
        {
            if (screenSize.XPosition != 0 && screenSize.YPosition != 0 &&
                screenSize.XPosition != MinimizedPosition && screenSize.YPosition != MinimizedPosition)
                _windowManagerService.MainWindow.AppWindow.Move(new PointInt32(screenSize.XPosition, screenSize.YPosition));
            else
                _windowManagerService.MainWindow.CenterOnScreen();

            if (screenSize.IsFullScreen)
                _windowManagerService.MainWindow.Maximize();
        }
    }

    // 拦截窗口关闭，先执行异步清理，清理完成后再真正退出
    private void OnApplicationExit(object sender, WindowEventArgs args)
    {
        if (_lifeCycleService.State.IsShutdownComplete)
            return; // 清理已完成，放行真正关闭

        args.Handled = true; // 必须在任何 await 之前同步设置，否则窗口会先关掉

        if (_lifeCycleService.State.IsShuttingDown)
            return; // 已有关闭流程在跑，不重复触发

        _ = ShutdownAsync();

        async Task ShutdownAsync()
        {
            try
            {
                await _lifeCycleService.ShutdownAsync().ConfigureAwait(false);
            }
            catch (Exception e)
            {
                _logger.LogCritical(e, "JASM shutdown failed, forcing exit...");
                Environment.Exit(1);
            }
        }
    }

    // 暂时声明在此处，之后可能会移到其他类中。
    private const string IgnoreAdminWarningKey = "IgnoreAdminPrivelegesWarning";

    /// <summary>处理命令行启动参数（<c>help</c>、<c>--game</c>、<c>--switch</c>）。</summary>
    private async Task HandleLaunchArgsAsync()
    {
        if (_args.Length == 0)
            return;

        var supportedGames = Enum.GetNames<SupportedGames>().Select(v => v.ToLower()).ToArray();

        if (_args.Any(arg => arg.Contains("help", StringComparison.OrdinalIgnoreCase)) &&
            // WinUI 似乎无法像普通控制台应用那样启动。
            // 这个办法勉强可用，但并非完美。
            // 重写主入口点似乎也不起作用。
            PInvoke.AttachConsole(unchecked((uint)-1)))
        {
            // TODO: 使用 CommandLineParser 或类似的方案。
            Console.WriteLine("JASM Command line arguments:");

            Console.WriteLine(
                $"      --game <game> - Launch JASM with the specified game selected. Supported games: {string.Join('|', supportedGames)}");

            Console.WriteLine(
                "           --switch - If used with --game, will switch to the selected game if JASM is already running. This is done by exiting the already running instance.");

            _lifeCycleService.ExitWithoutCleanup();
            await Task.Delay(-1);
        }


        await _selectedGameService.InitializeAsync().ConfigureAwait(false);
        var notSelectedGames = await _selectedGameService.GetNotSelectedGameAsync().ConfigureAwait(false);

        var launchGameArgIndex =
            Array.FindIndex(_args, arg => arg.Equals("--game", StringComparison.OrdinalIgnoreCase));
        if (launchGameArgIndex == -1)
            return;

        var launchGameArgValue = _args.ElementAtOrDefault(launchGameArgIndex + 1);
        if (launchGameArgValue.IsNullOrEmpty())
        {
            _logger.LogWarning("No game specified for arg: --game <{ValidGames}>",
                string.Join('|', Enum.GetNames<SupportedGames>().Select(v => v.ToLower())));
            return;
        }

        var selectedGame = Enum.TryParse<SupportedGames>(launchGameArgValue, true, out var game)
            ? game
            : SupportedGames.Genshin;

        if (!notSelectedGames.Contains(selectedGame))
            return;

        var otherProcess = _lifeCycleService.GetOtherInstanceProcess();

        if (otherProcess is not null)
        {
            if (!_args.Contains("--switch"))
            {
                // 如果另一个实例正在运行，且未指定 switch 标志，则直接返回。
                // 之后会由 OtherInstance 检查来处理。
                // 未指定 --switch 时不终止已运行实例，后续的单实例检测会处理
                return;
            }

            try
            {
                // 最多等待 5 秒让旧实例退出
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

                _logger.LogInformation("Closing running instance of JASM to switch to {SelectedGame}", selectedGame);
                otherProcess.CloseMainWindow();
                await otherProcess.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Failed to close running instance of JASM");
                return;
            }

            try
            {
                await _selectedGameService.SaveSelectedGameAsync(selectedGame.ToString()).ConfigureAwait(false);
                await _selectedGameService.InitializeAsync().ConfigureAwait(false);
            }
            catch (Exception e)
            {
                // 如果这里出错，我也不知道该怎么处理。
                _logger.LogError(e, "Failed to save selected game");
            }

            return;
        }

        try
        {
            await _selectedGameService.SaveSelectedGameAsync(selectedGame.ToString()).ConfigureAwait(false);
            await _selectedGameService.InitializeAsync().ConfigureAwait(false);
        }
        catch (Exception e)
        {
            // 如果这里出错，我也不知道该怎么处理。
            _logger.LogError(e, "Failed to save selected game");
            return;
        }


        _logger.LogInformation("Game selected via launch args: {SelectedGame}", selectedGame);
    }

    // 在 UI 线程上延迟展示启动提示，避免与主窗口初始化相互阻塞
    private void ShowStartupPopups()
    {
        _uiDispatcher.EnqueueAsync(async () =>
        {
            await Task.Delay(2000);
            await AdminWarningPopup();
            await Task.Delay(1000);
            await NewFolderStructurePopup();
        });
    }

    // 若以管理员身份运行则提示风险，允许用户选择不再显示
    private async Task AdminWarningPopup()
    {
        var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);

        if (!principal.IsInRole(WindowsBuiltInRole.Administrator))
            return;

        var ignoreWarning = await _localSettingsService.ReadSettingAsync<bool>(IgnoreAdminWarningKey);

        if (ignoreWarning)
            return;

        var stackPanel = new StackPanel();
        var textWarning = new TextBlock()
        {
            Text = _languageLocalizer.GetLocalizedStringOrDefault("/Dialogs/AdminWarningText",
                "You are running JASM as an administrator. This is not recommended.\n" +
                "JASM was NOT designed to run with administrator privileges.\n" +
                "Simple bugs, though unlikely, can potentially cause serious damage to your file system.\n\n" +
                "Please consider running JASM without administrator privileges.\n\n" +
                "Use at your own risk, you have been warned"),
            TextWrapping = TextWrapping.WrapWholeWords
        };
        stackPanel.Children.Add(textWarning);

        var doNotShowAgain = new CheckBox()
        {
            IsChecked = false,
            Content = _languageLocalizer.GetLocalizedStringOrDefault("/Dialogs/DoNotShowThisWarningAgain", "Do not show this warning again"),
            Margin = new Thickness(0, 10, 0, 0)
        };

        stackPanel.Children.Add(doNotShowAgain);


        var dialog = new ContentDialog
        {
            Title = _languageLocalizer.GetLocalizedStringOrDefault("/Dialogs/RunningAsAdministratorWarning", "Running as Administrator Warning"),
            Content = stackPanel,
            PrimaryButtonText = _languageLocalizer.GetLocalizedStringOrDefault("/Dialogs/IUnderstand", "I understand"),
            SecondaryButtonText = _languageLocalizer.GetLocalizedStringOrDefault("/Dialogs/Exit", "Exit"),
            DefaultButton = ContentDialogButton.Primary
        };

        var result = await _windowManagerService.ShowDialogAsync(dialog);

        if (doNotShowAgain.IsChecked == true)
            await _localSettingsService.SaveSettingAsync(IgnoreAdminWarningKey, true);

        if (result == ContentDialogResult.Secondary)
            await _lifeCycleService.ShutdownAsync();
    }

    /// <summary>用于记录用户已确认新文件夹结构提示的设置键。</summary>
    public const string IgnoreNewFolderStructureKey = "IgnoreNewFolderStructureWarning";

    // 提示模组文件夹结构变更，并可选地执行重新整理
    private async Task NewFolderStructurePopup()
    {
        if (!_skinManagerService.IsInitialized)
        {
            await _localSettingsService.SaveSettingAsync(IgnoreNewFolderStructureKey, true);
        }

        var ignoreWarning = await _localSettingsService.ReadOrCreateSettingAsync<bool>(IgnoreNewFolderStructureKey);

        if (ignoreWarning)
            return;

        var stackPanel = new StackPanel();
        var textWarning = new TextBlock()
        {
            Text = _languageLocalizer.GetLocalizedStringOrDefault("/Dialogs/NewFolderStructureText", """
                   This version of JASM has a new folder structure.

                   Now Characters are organized by category, and each category has its own folder. So new format is as follows:
                   Mods/Category/Character/<Mod Folders>
                   Therefore, JASM won't see any of your mods until you reorganize them.
                   This is a one time thing, and you can do it manually if you want.

                   Also character folders are now created on demand and it is possible to clean up empty folders on the settings page.
                   """
                ),
            IsTextSelectionEnabled = true,
            TextWrapping = TextWrapping.WrapWholeWords
        };
        stackPanel.Children.Add(textWarning);

        var textWarning2 = new TextBlock()
        {
            Text = _languageLocalizer.GetLocalizedStringOrDefault("/Dialogs/BackupModsFirstText",
                "If you're uncertain about this then back up your mods first. I've tested this on my own mods."),
            FontWeight = FontWeights.Bold,
            IsTextSelectionEnabled = true,
            TextWrapping = TextWrapping.WrapWholeWords
        };

        stackPanel.Children.Add(textWarning2);


        var textWarning3 = new TextBlock()
        {
            Text = _languageLocalizer.GetLocalizedStringOrDefault("/Dialogs/NewFolderStructureFooterText", """

                   This popup will be shown until you chose an option below. You can also use the reorganize button on the settings page.
                   Check the logs if you want to see what's happening.
                   """
                ),
            IsTextSelectionEnabled = true,
            TextWrapping = TextWrapping.WrapWholeWords
        };

        stackPanel.Children.Add(textWarning3);


        var dialog = new ContentDialog
        {
            Title = _languageLocalizer.GetLocalizedStringOrDefault("/Dialogs/NewFolderStructure", "New Folder structure"),
            Content = stackPanel,
            PrimaryButtonText = _languageLocalizer.GetLocalizedStringOrDefault("/Dialogs/ReorganizeMyMods", "Reorganize my mods"),
            SecondaryButtonText = _languageLocalizer.GetLocalizedStringOrDefault("/Dialogs/IWillDoItMyself", "I will do it myself"),
            CloseButtonText = _languageLocalizer.GetLocalizedStringOrDefault("/Dialogs/Cancel", "Cancel"),
            DefaultButton = ContentDialogButton.Primary
        };

        var result = await _windowManagerService.ShowDialogAsync(dialog);

        if (result == ContentDialogResult.Primary)
        {
            _navigationViewService.IsEnabled = false;

            try
            {
                var movedModsCount = await Task.Run(() =>
                    _skinManagerService.ReorganizeModsAsync()); // Mods 文件夹

                await _skinManagerService.RefreshModsAsync();

                // 返回 -1 表示整理过程失败
                if (movedModsCount == -1)
                    _notificationManager.ShowNotification(_languageLocalizer.GetLocalizedStringOrDefault("/Notifications/ModsReorganizationFailed", "Mods reorganization failed."),
                        _languageLocalizer.GetLocalizedStringOrDefault("/Notifications/SeeLogsForMoreDetails", "See logs for more details."), TimeSpan.FromSeconds(5));

                else
                    _notificationManager.ShowNotification(_languageLocalizer.GetLocalizedStringOrDefault("/Notifications/ModsReorganized", "Mods reorganized."),
                        $"Moved {movedModsCount} mods to new character folders", TimeSpan.FromSeconds(5));
            }
            finally
            {
                _navigationViewService.IsEnabled = true;
                await _localSettingsService.SaveSettingAsync(IgnoreNewFolderStructureKey, true);
            }
        }
        else if (result == ContentDialogResult.Secondary)
        {
            await _localSettingsService.SaveSettingAsync(IgnoreNewFolderStructureKey, true);
        }
        else
        {
        }
    }


    // 根据本地设置应用用户选择的界面语言
    private async Task SetLanguage()
    {
        var selectedLanguage = (await _localSettingsService.ReadOrCreateSettingAsync<AppSettings>(AppSettings.Key))
            .Language?.ToLower().Trim();
        if (selectedLanguage == null)
        {
            return;
        }

        var supportedLanguages = _languageLocalizer.AvailableLanguages;
        var language = supportedLanguages.FirstOrDefault(lang =>
            lang.LanguageCode.Equals(selectedLanguage, StringComparison.CurrentCultureIgnoreCase));

        if (language != null)
            await _languageLocalizer.SetLanguageAsync(language);
    }
}