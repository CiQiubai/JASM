using CommunityToolkit.WinUI;
using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.Helpers;
using GIMI_ModManager.Core.Services.AppLifecycle;
using GIMI_ModManager.Core.Services.CommandService;
using GIMI_ModManager.WinUI.Contracts.Services;
using GIMI_ModManager.WinUI.Models.Settings;
using GIMI_ModManager.WinUI.Services.AppManagement.Updating;
using GIMI_ModManager.WinUI.Services.ModHandling;
using GIMI_ModManager.WinUI.Services.Notifications;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using System.Diagnostics;
using System.Reflection;

namespace GIMI_ModManager.WinUI.Services.AppManagement;

/// <summary>
/// 应用生命周期服务：统一处理重启、关闭清理、单实例检测与强制退出。
/// </summary>
public partial class LifeCycleService(
    NotificationManager notificationManager,
    ILocalSettingsService localSettingsService,
    ModNotificationManager modNotificationManager,
    IWindowManagerService windowManagerService,
    UpdateChecker updateChecker,
    ModUpdateAvailableChecker modUpdateAvailableChecker,
    CommandService commandService,
    AppLifecycleState lifecycleState,
    TimeProvider timeProvider,
    IAppPathProvider pathProvider)
{
    [Inject]
    public partial ILanguageLocalizer Localizer { get; set; }

    /// <summary>日志记录器。</summary>
    [Inject]
    public partial ILogger<LifeCycleService> Logger { get; set; }

    /// <summary>UI 线程调度接缝，用于把退出/关闭操作回到 UI 线程。</summary>
    [Inject]
    public partial IUiDispatcher UiDispatcher { get; set; }

    private readonly NotificationManager _notificationManager = notificationManager;
    private readonly ILocalSettingsService _localSettingsService = localSettingsService;
    private ModNotificationManager _modNotificationManager = modNotificationManager;
    private readonly IWindowManagerService _windowManagerService = windowManagerService;
    private readonly UpdateChecker _updateChecker = updateChecker;
    private readonly ModUpdateAvailableChecker _modUpdateAvailableChecker = modUpdateAvailableChecker;
    private readonly CommandService _commandService = commandService;
    private readonly TimeProvider _timeProvider = timeProvider;
    private readonly IAppPathProvider _pathProvider = pathProvider;

    private readonly object _cleanupLock = new();
    private Task? _cleanupTask;
    private int _exitRequested;

    private static readonly TimeSpan _criticalSectionTimeout = TimeSpan.FromSeconds(10);

    /// <summary>最后保险：清理真的卡死时强制退出，不能让窗口挂着不动。</summary>
    private static readonly TimeSpan _shutdownGracePeriod = TimeSpan.FromSeconds(30);
    private const int ForcedShutdownExitCode = 1;

    /// <summary>应用生命周期状态。</summary>
    public AppLifecycleState State { get; } = lifecycleState;

    /// <summary>
    /// 使用微软推荐的方式重启应用；失败时可回退到旧版重启方式。
    /// </summary>
    /// <param name="args">重启后传给应用的参数</param>
    /// <param name="useLegacyRestartOnError">失败时是否回退到关闭前手动启动新进程</param>
    /// <param name="notifyOnError">失败时是否弹出通知</param>
    /// <param name="postShutdownLogic">在应用关闭逻辑之后、重启之前执行的后置逻辑；此时部分服务可能已停止</param>
    public async Task RestartAsync(string args = "", bool useLegacyRestartOnError = true, bool notifyOnError = false,
        Func<Task>? postShutdownLogic = null)
    {
        State.TryEnterShutdown();
        await CleanupAsync().ConfigureAwait(false);
        State.MarkCompleted();

        try
        {
            if (postShutdownLogic is not null)
                await postShutdownLogic();

            Logger.LogDebug("Restarting app with args: {Args}", args);
            var error = AppInstance.Restart(args);

            // AppInstance.Restart 成功时当前进程会被终止，能走到这里说明重启失败了。
            Logger.LogError("Error restarting app: {Error}", error);

            if (notifyOnError)
            {
                _notificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ErrorRestartingApp", "Error restarting app"),
                    useLegacyRestartOnError
                        ? $"Trying legacy restart method. Reason: {error}"
                        : $"Please restart manually. Reason: {error}",
                    TimeSpan.FromSeconds(4));
            }

            if (useLegacyRestartOnError)
            {
                Logger.LogWarning("Falling back to legacy restart method");
                await Task.Delay(TimeSpan.FromMilliseconds(1), _timeProvider);
                await LegacyRestartAsync(args).ConfigureAwait(false);
                return;
            }

            // 清理已经执行且不可逆：继续运行只会留下一个后台服务全停的"半死"应用。
            if (!notifyOnError)
                _notificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ErrorRestartingApp", "Error restarting app"),
                    $"Please restart manually. Reason: {error}", TimeSpan.FromSeconds(4));
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Error while restarting app");
        }

        await ShutdownAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// 新版重启方式失败时的回退方案：启动一个新的自身进程，然后退出当前进程。
    /// </summary>
    /// <param name="args">新进程启动时传入的参数。</param>
    public async Task LegacyRestartAsync(string args = "")
    {
        var exePath = Assembly.GetEntryAssembly()!.Location;
        exePath = Path.ChangeExtension(exePath, ".exe");

        // 程序集位置可能指向 dll，无法定位时回退到当前进程的可执行文件路径
        if (exePath.IsNullOrEmpty() || !File.Exists(exePath))
        {
            exePath = Environment.ProcessPath;
            exePath = Path.ChangeExtension(exePath, ".exe");
            Logger.LogDebug("Restarting from process path: {ExePath}", exePath);
        }

        if (exePath.IsNullOrEmpty() || !File.Exists(exePath))
        {
            Logger.LogError("Unable to find exe path at {ExePath}. Shutting down...", exePath);
            await ShutdownAsync().ConfigureAwait(false);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = exePath,
                UseShellExecute = true,
                Arguments = args
            });
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Error restarting app");
            _notificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ErrorRestartingApp", "Error restarting app"), Localizer.GetLocalizedStringOrDefault("/Notifications/PleaseRestartManually", "Please restart manually"),
                TimeSpan.FromSeconds(4));
            await Task.Delay(TimeSpan.FromSeconds(3), _timeProvider);
            await ShutdownAsync().ConfigureAwait(false);
            return;
        }


        await ShutdownAsync().ConfigureAwait(false);
    }

    /// <summary>检查是否已有另一个应用实例在运行，并返回其主窗口句柄。</summary>
    /// <returns>已运行实例的主窗口句柄；没有其他实例时返回 <see langword="null"/>。</returns>
    public Task<nint?> CheckIfAlreadyRunningAsync()
    {
        var otherProcess = GetOtherInstanceProcess();

        return otherProcess == null
            ? Task.FromResult<IntPtr?>(null)
            : Task.FromResult<IntPtr?>(otherProcess.MainWindowHandle);
    }

    /// <summary>查找同名的其他应用进程（排除当前进程）。</summary>
    /// <returns>其他实例的进程；未找到时返回 <see langword="null"/>。</returns>
    public Process? GetOtherInstanceProcess()
    {
        try
        {
            var currentProcess = Process.GetCurrentProcess();
            var processes = Process.GetProcessesByName(currentProcess.ProcessName);

            if (processes.Length <= 1)
                return null;

            var currentProcessId = currentProcess.Id;
            var currentProcessName = currentProcess.ProcessName;

            foreach (var process in processes)
            {
                if (process.Id == currentProcessId)
                    continue;

                var processName = process.ProcessName;


                if (currentProcessName!.Equals(processName, StringComparison.OrdinalIgnoreCase))
                    return process;
            }
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Error checking for other instances of the app");
            return null;
        }


        return null;
    }

    /// <summary>清理只执行一次；重复调用（重启回退路径）返回同一个 Task。失败只记日志，不向调用方抛出。</summary>
    public Task CleanupAsync()
    {
        lock (_cleanupLock)
            return _cleanupTask ??= CleanupCoreAsync();
    }

    private async Task CleanupCoreAsync()
    {
        try
        {
            await ShutdownCleanupAsync().ConfigureAwait(false);
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Error during shutdown cleanup");
        }
    }

    /// <summary>清理并退出进程。清理是幂等的，多次调用只会退出一次。</summary>
    public async Task ShutdownAsync()
    {
        State.TryEnterShutdown();
        using var watchdog = StartShutdownWatchdog();

        try
        {
            await CleanupAsync().ConfigureAwait(false);
        }
        finally
        {
            State.MarkCompleted();
            watchdog.Cancel();
            RequestExit();
        }
    }

    /// <summary>
    /// 不跑清理直接退出。给"让位给已在运行的实例"和 --help 这类还没初始化完的路径用：
    /// 它们不能去删跟其它实例共享的临时目录。
    /// </summary>
    public void ExitWithoutCleanup()
    {
        State.TryEnterShutdown();
        State.MarkCompleted();

        if (Interlocked.Exchange(ref _exitRequested, 1) == 1)
            return;

        Logger.LogDebug("Exiting without shutdown cleanup...");
        UiDispatcher.TryEnqueue(() => Application.Current.Exit());
    }

    // 在 UI 线程上退出应用；使用 Interlocked 保证只执行一次
    private void RequestExit()
    {
        if (Interlocked.Exchange(ref _exitRequested, 1) == 1)
            return;

        Logger.LogDebug("Shutting down application...");

        UiDispatcher.TryEnqueue(() =>
        {
            Application.Current.Exit();
            _windowManagerService.MainWindow.Close();
        });
    }

    // 关闭看门狗：超过宽限期仍未完成关闭时强制退出进程
    private CancellationTokenSource StartShutdownWatchdog()
    {
        var cancellationTokenSource = new CancellationTokenSource();
        _ = WatchdogAsync(cancellationTokenSource.Token);
        return cancellationTokenSource;

        async Task WatchdogAsync(CancellationToken cancellationToken)
        {
            try
            {
                await Task.Delay(_shutdownGracePeriod, _timeProvider, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            Logger.LogCritical("JASM failed to close after {GracePeriod}, forcing exit...", _shutdownGracePeriod);
            Environment.Exit(ForcedShutdownExitCode);
        }
    }

    private async Task ShutdownCleanupAsync()
    {
        Logger.LogDebug("JASM starting shutdown cleanup...");

        if (!await State.WaitForCriticalSectionsAsync(_criticalSectionTimeout).ConfigureAwait(false))
            Logger.LogWarning("Critical operations did not finish within {Timeout}, continuing shutdown",
                _criticalSectionTimeout);


        var notificationCleanupTask =
            Task.Run(async () => await _modNotificationManager.CleanupAsync().ConfigureAwait(false));

        var stopBackgroundTasks = Task.Run(() =>
        {
            _modUpdateAvailableChecker.CancelAndStop();
            _updateChecker.CancelAndStop();
            _notificationManager.CancelAndStop();
            _commandService.Cleanup();
        });

        await notificationCleanupTask;

        if (DispatcherQueue.GetForCurrentThread() is not null)
        {
            await SaveWindowSettingsAsync();
            await _windowManagerService.CloseWindowsAsync().ConfigureAwait(false);
        }
        else
        {
            await UiDispatcher.EnqueueAsync(async () =>
            {
                await SaveWindowSettingsAsync();
                await _windowManagerService.CloseWindowsAsync().ConfigureAwait(false);
            }).ConfigureAwait(false);
        }


        // 删除临时目录前先重置文件属性，避免只读属性导致删除失败
        var tmpDirCleanupTask = Task.Run(() =>
        {
            var tmpDir = new DirectoryInfo(_pathProvider.TempDirectory);
            if (tmpDir.Exists)
            {
                tmpDir.Refresh();
                Logger.LogDebug("Deleting temporary directory: {Path}", tmpDir.FullName);
                try
                {
                    tmpDir.EnumerateFiles("*", SearchOption.AllDirectories)
                        .ForEach(f => f.Attributes = FileAttributes.Normal);
                    tmpDir.EnumerateDirectories("*", SearchOption.AllDirectories)
                        .ForEach(d => d.Attributes = FileAttributes.Normal);
                    tmpDir.Delete(true);
                }
                catch (Exception e)
                {
                    Logger.LogWarning(e, "Failed to delete temporary directory: {Path}", tmpDir.FullName);
                }
            }
        });

        await stopBackgroundTasks.ConfigureAwait(false);
        await tmpDirCleanupTask.ConfigureAwait(false);


        Logger.LogDebug("JASM shutdown cleanup complete.");
    }

    private async Task SaveWindowSettingsAsync()
    {
        var mainWindow = _windowManagerService.MainWindow;
        if (mainWindow.AppWindow is null)
            return;


        var windowSettings = await _localSettingsService
            .ReadOrCreateSettingAsync<ScreenSizeSettings>(ScreenSizeSettings.Key);

        if (windowSettings is { PersistWindowPosition: false, PersistWindowSize: false })
        {
            await _localSettingsService.SaveSettingAsync(ScreenSizeSettings.Key, new ScreenSizeSettings()
            {
                PersistWindowPosition = false,
                PersistWindowSize = false
            })
                .ConfigureAwait(false);
            return;
        }


        var isFullScreen = mainWindow.WindowState == WindowState.Maximized;

        var width = windowSettings.Width;
        var height = windowSettings.Height;
        var xPosition = windowSettings.XPosition;
        var yPosition = windowSettings.YPosition;


        // 最大化或最小化时保留原记录的尺寸/位置，避免下次启动时还原成异常尺寸
        if (!isFullScreen && mainWindow.WindowState != WindowState.Minimized)
        {
            width = (int)mainWindow.Width;
            height = (int)mainWindow.Height;
        }

        if (mainWindow.WindowState != WindowState.Minimized)
        {
            xPosition = mainWindow.AppWindow.Position.X;
            yPosition = mainWindow.AppWindow.Position.Y;
        }

        Logger.LogDebug($"Saving Window size: {width}x{height} | IsFullscreen: {isFullScreen}");

        var newWindowSettings = new ScreenSizeSettings(width, height)
        {
            IsFullScreen = isFullScreen,
            XPosition = xPosition,
            YPosition = yPosition,
            PersistWindowPosition = windowSettings.PersistWindowPosition,
            PersistWindowSize = windowSettings.PersistWindowSize
        };

        await _localSettingsService.SaveSettingAsync(ScreenSizeSettings.Key, newWindowSettings)
            .ConfigureAwait(false);
    }
}