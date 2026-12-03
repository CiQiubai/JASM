using CommunityToolkit.WinUI;
using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.Helpers;
using JASM.ModManager.WinUI.Activation;
using JASM.ModManager.WinUI.Contracts.Services;
using JASM.ModManager.WinUI.Models.Options;
using JASM.ModManager.WinUI.Models.Settings;
using JASM.ModManager.WinUI.Services.AppManagement;
using JASM.ModManager.WinUI.Services.AppManagement.Updating;
using JASM.ModManager.WinUI.Services.ModHandling;
using JASM.ModManager.WinUI.Services.Notifications;
using JASM.ModManager.WinUI.Views;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Security.Principal;
using Windows.Graphics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace JASM.ModManager.WinUI.Services;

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
    private readonly ActivationHandler<LaunchActivatedEventArgs> _firstTimeStartupHandler;
    private readonly IEnumerable<IActivationHandler> _activationHandlers;
    private readonly IThemeSelectorService _themeSelectorService;
    private readonly ILocalSettingsService _localSettingsService;
    private readonly ILanguageLocalizer _languageLocalizer;
    private readonly ElevatorService _elevatorService;
    private readonly GenshinProcessManager _genshinProcessManager;
    private readonly ThreeDMigtoProcessManager _threeDMigtoProcessManager;
    private readonly UpdateChecker _updateChecker;
    private readonly IWindowManagerService _windowManagerService;
    private readonly AutoUpdaterService _autoUpdaterService;
    private readonly SelectedGameService _selectedGameService;
    private readonly ModUpdateAvailableChecker _modUpdateAvailableChecker;
    private readonly LifeCycleService _lifeCycleService;
    private readonly string[] _args = Environment.GetCommandLineArgs().Skip(1).ToArray();

    // 用于命令行帮助文本的受支持游戏名列表
    private static readonly string SupportedGameNames =
        string.Join('|', Enum.GetNames<SupportedGames>().Select(name => name.ToLowerInvariant()));

    // 另一个实例的主窗口可能还在创建，句柄会短暂为 0：轮询一段时间后再判定是否已在运行
    private const int OtherInstanceWindowPollAttempts = 20;
    private static readonly TimeSpan OtherInstanceWindowPollInterval = TimeSpan.FromMilliseconds(250);

    // 等待已运行实例完成关闭：需覆盖 LifeCycleService 的 10s 关键区等待与 30s 看门狗
    private static readonly TimeSpan OtherInstanceShutdownTimeout = TimeSpan.FromSeconds(45);

    // 让位退出时的兜底时限：UI 线程迟迟未退出时强制结束进程，避免无窗口挂起
    private static readonly TimeSpan ExitFallbackDelay = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan StartupPopupDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan StartupPopupDelayAfterAdminWarning = TimeSpan.FromSeconds(1);

    /// <summary>创建激活服务。</summary>
    /// <param name="firstTimeStartupHandler">首次启动激活处理器，作为其他处理器都未接手时的兜底。</param>
    /// <param name="activationHandlers">其他可用的激活处理器集合。</param>
    /// <param name="themeSelectorService">主题选择服务。</param>
    /// <param name="localSettingsService">本地设置服务。</param>
    /// <param name="elevatorService">提权辅助进程服务。</param>
    /// <param name="genshinProcessManager">游戏进程管理器。</param>
    /// <param name="threeDMigtoProcessManager">3DMigoto 进程管理器。</param>
    /// <param name="updateChecker">应用更新检查器。</param>
    /// <param name="windowManagerService">窗口与对话框管理服务。</param>
    /// <param name="autoUpdaterService">自动更新服务。</param>
    /// <param name="languageLocalizer">语言本地化器。</param>
    /// <param name="selectedGameService">当前选中游戏的服务。</param>
    /// <param name="modUpdateAvailableChecker">模组更新检查器。</param>
    /// <param name="navigationViewService">导航视图服务。</param>
    /// <param name="skinManagerService">皮肤/模组管理服务。</param>
    /// <param name="notificationManager">通知管理器。</param>
    /// <param name="lifeCycleService">应用生命周期服务。</param>
    /// <param name="logger">日志记录器。</param>
    /// <param name="shell">应用外壳页面。</param>
    /// <param name="uiDispatcher">UI 线程调度接缝。</param>
    public ActivationService(ActivationHandler<LaunchActivatedEventArgs> firstTimeStartupHandler,
        IEnumerable<IActivationHandler> activationHandlers, IThemeSelectorService themeSelectorService,
        ILocalSettingsService localSettingsService,
        ElevatorService elevatorService, GenshinProcessManager genshinProcessManager,
        ThreeDMigtoProcessManager threeDMigtoProcessManager, UpdateChecker updateChecker,
        IWindowManagerService windowManagerService, AutoUpdaterService autoUpdaterService,
        ILanguageLocalizer languageLocalizer, SelectedGameService selectedGameService,
        ModUpdateAvailableChecker modUpdateAvailableChecker, INavigationViewService navigationViewService,
        ISkinManagerService skinManagerService, NotificationManager notificationManager,
        LifeCycleService lifeCycleService, ILogger<ActivationService> logger, ShellPage shell,
        IUiDispatcher uiDispatcher)
    {
        _logger = logger;
        _shell = shell;
        _uiDispatcher = uiDispatcher;
        _firstTimeStartupHandler = firstTimeStartupHandler;
        _activationHandlers = activationHandlers;
        _themeSelectorService = themeSelectorService;
        _localSettingsService = localSettingsService;
        _elevatorService = elevatorService;
        _genshinProcessManager = genshinProcessManager;
        _threeDMigtoProcessManager = threeDMigtoProcessManager;
        _updateChecker = updateChecker;
        _windowManagerService = windowManagerService;
        _autoUpdaterService = autoUpdaterService;
        _languageLocalizer = languageLocalizer;
        _selectedGameService = selectedGameService;
        _modUpdateAvailableChecker = modUpdateAvailableChecker;
        _navigationViewService = navigationViewService;
        _skinManagerService = skinManagerService;
        _notificationManager = notificationManager;
        _lifeCycleService = lifeCycleService;
    }

    /// <summary>执行应用激活流程：处理启动参数、初始化服务、设置主窗口内容并显示启动弹窗。</summary>
    /// <param name="activationArgs">激活事件参数。</param>
    public async Task ActivateAsync(object activationArgs)
    {
        // 尽早挂上，否则启动期抛异常时窗口关闭会跳过清理；先解绑避免重复激活时重复订阅。
        _windowManagerService.MainWindow.Closed -= OnApplicationExit;
        _windowManagerService.MainWindow.Closed += OnApplicationExit;

#if DEBUG
        _logger.LogInformation("JASM starting up in DEBUG mode...");
#elif RELEASE
        _logger.LogInformation("JASM starting up in RELEASE mode...");
#endif

        try
        {
            // --help 需要在任何窗口操作之前处理，否则控制台输出会被跳过。
            if (await TryHandleHelpArgAsync())
                return;

            // --switch 需要先关闭已运行的实例，因此启动参数必须在单实例检测之前处理。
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
        catch (Exception e)
        {
            _logger.LogCritical(e, "JASM activation failed");
            throw;
        }
    }

    private async Task CheckIfAlreadyRunningAsync()
    {
        var otherInstanceWindow = await WaitForOtherInstanceWindowAsync();

        if (otherInstanceWindow is not { } hWnd)
            return;

        _logger.LogInformation("JASM is already running, exiting...");

        if (hWnd.Equals(default(HWND)))
            _logger.LogWarning("Another JASM instance is running but has no main window; exiting without activating it");
        else
            TryBringToForeground(hWnd);

        // 清理会删掉临时目录，而那个目录正被另一个实例用着，所以直接退出。
        _lifeCycleService.ExitWithoutCleanup();
        await ExitAfterYieldingAsync();
    }

    // Win32 调用失败时只返回 false，不会抛异常，因此显式检查返回值而不是用 try/catch。
    // 这里也不能用 SetWindowPos 移动窗口，否则会覆盖另一个实例的窗口位置。
    private void TryBringToForeground(HWND hWnd)
    {
        if (!PInvoke.ShowWindow(hWnd, SHOW_WINDOW_CMD.SW_RESTORE))
            _logger.LogWarning("Failed to restore the window of the running JASM instance");

        if (!PInvoke.SetForegroundWindow(hWnd))
            _logger.LogWarning("Failed to bring the running JASM instance to the foreground");
    }

    // 等待另一个实例的主窗口出现：进程可能还在启动，此时主窗口句柄为 0。
    // 直接按 0 判定会让新实例静默退出、旧实例窗口还没显示，用户看起来像“双击没反应”。
    private async Task<HWND?> WaitForOtherInstanceWindowAsync()
    {
        for (var attempt = 0; ; attempt++)
        {
            nint? handle;
            try
            {
                handle = await _lifeCycleService.CheckIfAlreadyRunningAsync().ConfigureAwait(false);
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Could not determine if JASM is already running. Assuming not");
                return null;
            }

            if (handle is null)
                return null;

            var hWnd = new HWND(handle.Value);
            if (!hWnd.Equals(default(HWND)) || attempt >= OtherInstanceWindowPollAttempts)
                return hWnd;

            await Task.Delay(OtherInstanceWindowPollInterval).ConfigureAwait(false);
        }
    }

    // 让出给已运行的实例后挂起当前流程；若 UI 线程迟迟没有退出则强制结束进程。
    private static async Task ExitAfterYieldingAsync()
    {
        await Task.Delay(ExitFallbackDelay).ConfigureAwait(false);
        Environment.Exit(0);
    }

    private async Task HandleActivationAsync(object activationArgs)
    {
        var activationHandler = _activationHandlers.FirstOrDefault(h => h.CanHandle(activationArgs));


        if (activationHandler is not null)
        {
            _logger.LogDebug("Handling activation: {ActivationName}", activationHandler.ActivationName);
            await activationHandler.HandleAsync(activationArgs);
        }

        if (_firstTimeStartupHandler.CanHandle(activationArgs))
        {
            _logger.LogDebug("Handling activation: {ActivationName}", _firstTimeStartupHandler.ActivationName);
            await _firstTimeStartupHandler.HandleAsync(activationArgs);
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

        if (screenSize.PersistWindowSize && screenSize.Width > 0 && screenSize.Height > 0)
        {
            _logger.LogDebug("Window size loaded: {Width}x{Height}", screenSize.Width, screenSize.Height);
            _windowManagerService.MainWindow.SetWindowSize(screenSize.Width, screenSize.Height);
        }

        if (screenSize.PersistWindowPosition)
        {
            if (TryGetRestorablePosition(screenSize, out var position))
                _windowManagerService.MainWindow.AppWindow.Move(position);
            else
                _windowManagerService.MainWindow.CenterOnScreen();
        }

        if (screenSize.IsFullScreen)
            _windowManagerService.MainWindow.Maximize();
    }

    // 保存的坐标仍可用时返回 true：最小化时的哨兵值、或已断开显示器上的坐标都不可用
    private static bool TryGetRestorablePosition(ScreenSizeSettings settings, out PointInt32 position)
    {
        position = new PointInt32(settings.XPosition, settings.YPosition);

        if (settings.XPosition == MinimizedPosition || settings.YPosition == MinimizedPosition)
            return false;

        return DisplayArea.GetFromPoint(position, DisplayAreaFallback.None) is not null;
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

    /// <summary>处理 <c>--help</c>：附加到父控制台并输出用法，随后退出应用。</summary>
    /// <returns>已处理帮助参数并正在退出时为 <see langword="true"/>。</returns>
    private async Task<bool> TryHandleHelpArgAsync()
    {
        if (!_args.Any(IsHelpArg))
            return false;

        // WinUI 似乎无法像普通控制台应用那样启动。
        // 这个办法勉强可用，但并非完美。
        // 重写主入口点似乎也不起作用。
        if (!PInvoke.AttachConsole(unchecked((uint)-1)))
        {
            _logger.LogWarning("Could not attach to a console; --help output is unavailable");
            return false;
        }

        // TODO: 使用 CommandLineParser 或类似的方案。
        Console.WriteLine("JASM Command line arguments:");
        Console.WriteLine(
            $"      --game <game> - Launch JASM with the specified game selected. Supported games: {SupportedGameNames}");
        Console.WriteLine(
            "           --switch - If used with --game, will switch to the selected game if JASM is already running. This is done by exiting the already running instance.");

        _lifeCycleService.ExitWithoutCleanup();
        await ExitAfterYieldingAsync();
        return true;
    }

    private static bool IsHelpArg(string arg) =>
        arg.Equals("--help", StringComparison.OrdinalIgnoreCase) ||
        arg.Equals("-h", StringComparison.OrdinalIgnoreCase) ||
        arg.Equals("help", StringComparison.OrdinalIgnoreCase) ||
        arg.Equals("/?", StringComparison.OrdinalIgnoreCase);

    /// <summary>处理命令行启动参数（<c>--game</c>、<c>--switch</c>）。</summary>
    private async Task HandleLaunchArgsAsync()
    {
        if (_args.Length == 0)
            return;

        var launchGameArgIndex =
            Array.FindIndex(_args, arg => arg.Equals("--game", StringComparison.OrdinalIgnoreCase));
        if (launchGameArgIndex == -1)
            return;

        var launchGameArgValue = _args.ElementAtOrDefault(launchGameArgIndex + 1);
        if (launchGameArgValue.IsNullOrEmpty())
        {
            _logger.LogWarning("No game specified for arg: --game <{ValidGames}>", SupportedGameNames);
            return;
        }

        // 不接受未定义的枚举值（Enum.TryParse 会把数字字符串也解析成功）
        if (!Enum.TryParse<SupportedGames>(launchGameArgValue, ignoreCase: true, out var selectedGame) ||
            !Enum.IsDefined(selectedGame))
        {
            _logger.LogWarning("Unknown game '{Game}' for arg: --game <{ValidGames}>", launchGameArgValue,
                SupportedGameNames);
            return;
        }

        var notSelectedGames = await _selectedGameService.GetNotSelectedGameAsync().ConfigureAwait(false);
        if (!notSelectedGames.Contains(selectedGame))
        {
            _logger.LogInformation("Game {SelectedGame} is already selected", selectedGame);
            return;
        }

        var switchRequested = _args.Any(arg => arg.Equals("--switch", StringComparison.OrdinalIgnoreCase));
        var otherProcess = _lifeCycleService.GetOtherInstanceProcess();

        if (otherProcess is not null)
        {
            if (!switchRequested)
            {
                // 已有实例在运行且未指定 --switch：不修改共享设置，交给随后的单实例检测退出本实例。
                return;
            }

            using (otherProcess)
            {
                try
                {
                    _logger.LogInformation("Closing running instance of JASM to switch to {SelectedGame}",
                        selectedGame);
                    otherProcess.CloseMainWindow();
                    using var cts = new CancellationTokenSource(OtherInstanceShutdownTimeout);
                    await otherProcess.WaitForExitAsync(cts.Token).ConfigureAwait(false);
                }
                catch (Exception e)
                {
                    _logger.LogError(e, "Failed to close running instance of JASM");
                    return;
                }
            }
        }

        try
        {
            await _selectedGameService.SaveSelectedGameAsync(selectedGame.ToString()).ConfigureAwait(false);
            await _selectedGameService.InitializeAsync().ConfigureAwait(false);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to save selected game");
            return;
        }

        _logger.LogInformation("Game selected via launch args: {SelectedGame}", selectedGame);
    }

    // 在 UI 线程上延迟展示启动提示，避免与主窗口初始化相互阻塞
    private void ShowStartupPopups()
    {
        _ = ShowStartupPopupsAsync();
    }

    private async Task ShowStartupPopupsAsync()
    {
        try
        {
            await _uiDispatcher.EnqueueAsync(async () =>
            {
                await Task.Delay(StartupPopupDelay);
                if (!await AdminWarningPopupAsync())
                    return; // 用户选择退出

                await Task.Delay(StartupPopupDelayAfterAdminWarning);
                await NewFolderStructurePopupAsync();
            });
        }
        catch (Exception e)
        {
            // 启动提示失败不应影响应用继续运行（例如同一窗口已有其他对话框打开）。
            _logger.LogError(e, "Failed to show startup popups");
        }
    }

    // 若以管理员身份运行则提示风险，允许用户选择不再显示；返回 false 表示用户选择退出
    private async Task<bool> AdminWarningPopupAsync()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);

        if (!principal.IsInRole(WindowsBuiltInRole.Administrator))
            return true;

        var ignoreWarning = await _localSettingsService.ReadSettingAsync<bool>(IgnoreAdminWarningKey);

        if (ignoreWarning)
            return true;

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

        if (result != ContentDialogResult.Secondary)
            return true;

        await _lifeCycleService.ShutdownAsync();
        return false;
    }

    /// <summary>用于记录用户已确认新文件夹结构提示的设置键。</summary>
    public const string IgnoreNewFolderStructureKey = "IgnoreNewFolderStructureWarning";

    // 提示模组文件夹结构变更，并可选地执行重新整理
    private async Task NewFolderStructurePopupAsync()
    {
        // 模组目录尚未初始化时不提示；这里不能写入忽略标记，否则迁移提示会被永久吞掉。
        if (!_skinManagerService.IsInitialized)
        {
            _logger.LogDebug("Skipping new folder structure popup: mods are not initialized yet");
            return;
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
            await ReorganizeModsAsync();
        else if (result == ContentDialogResult.Secondary)
            await _localSettingsService.SaveSettingAsync(IgnoreNewFolderStructureKey, true);
    }

    // 执行重新整理；只有成功后才写入忽略标记，失败时下次启动仍会提示重试
    private async Task ReorganizeModsAsync()
    {
        _navigationViewService.IsEnabled = false;

        try
        {
            var movedModsCount = await Task.Run(() => _skinManagerService.ReorganizeModsAsync());

            await _skinManagerService.RefreshModsAsync();

            // 返回 -1 表示整理过程失败
            if (movedModsCount == -1)
            {
                _logger.LogError("Mods reorganization failed");
                ShowReorganizationFailedNotification();
                return;
            }

            _notificationManager.ShowNotification(
                _languageLocalizer.GetLocalizedStringOrDefault("/Notifications/ModsReorganized", "Mods reorganized."),
                _languageLocalizer.GetFormattedStringOrDefault("/Notifications/ModsReorganizedDetails",
                    "Moved {0} mods to new character folders", movedModsCount), TimeSpan.FromSeconds(5));

            await _localSettingsService.SaveSettingAsync(IgnoreNewFolderStructureKey, true);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Mods reorganization failed");
            ShowReorganizationFailedNotification();
        }
        finally
        {
            _navigationViewService.IsEnabled = true;
        }
    }

    private void ShowReorganizationFailedNotification()
    {
        _notificationManager.ShowNotification(
            _languageLocalizer.GetLocalizedStringOrDefault("/Notifications/ModsReorganizationFailed", "Mods reorganization failed."),
            _languageLocalizer.GetLocalizedStringOrDefault("/Notifications/SeeLogsForMoreDetails", "See logs for more details."),
            TimeSpan.FromSeconds(5));
    }


    // 根据本地设置应用用户选择的界面语言
    private async Task SetLanguage()
    {
        var selectedLanguage = (await _localSettingsService.ReadOrCreateSettingAsync<AppSettings>(AppSettings.Key))
            .Language?.Trim();
        if (selectedLanguage.IsNullOrEmpty())
            return;

        // 语言代码是标识符，必须用不变文化与序号比较，否则土耳其语等区域会匹配失败
        var languageCode = selectedLanguage;
        var language = _languageLocalizer.AvailableLanguages.FirstOrDefault(lang =>
            lang.LanguageCode.Equals(languageCode, StringComparison.OrdinalIgnoreCase));

        if (language != null)
            await _languageLocalizer.SetLanguageAsync(language);
    }
}