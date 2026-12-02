using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.WinUI;
using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.Helpers;
using GIMI_ModManager.WinUI.Contracts.Services;
using GIMI_ModManager.WinUI.Services.AppManagement;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Principal;

namespace GIMI_ModManager.WinUI.Services;

/// <summary>
/// 提权辅助进程服务：负责启动/监控以管理员权限运行的 Elevator.exe，
/// 并通过命名管道通知它刷新模组。
/// </summary>
public partial class ElevatorService : ObservableRecipient
{
    /// <summary>日志记录器。</summary>
    [Inject]
    public partial ILogger<ElevatorService> Logger { get; set; }

    /// <summary>应用路径提供者，用于定位 Elevator.exe。</summary>
    [Inject]
    public partial IAppPathProvider PathProvider { get; set; }

    /// <summary>UI 线程调度接缝，用于把进程状态变化回到 UI 线程。</summary>
    [Inject]
    public partial IUiDispatcher UiDispatcher { get; set; }

    /// <summary>窗口管理服务，用于订阅主窗口关闭事件并把窗口置于前台。</summary>
    [Inject]
    public partial IWindowManagerService WindowManagerService { get; set; }

    private readonly ISkinManagerService _skinManagerService;
    /// <summary>与 Elevator.exe 通信的命名管道名称。</summary>
    public const string ElevatorPipeName = "MyPipess";
    /// <summary>提权辅助进程的文件名。</summary>
    public const string ElevatorProcessName = "Elevator.exe";
    private Task? _refreshTask;
    private readonly Lock _refreshLock = new();

    /// <summary>当前提权进程的运行状态。</summary>
    [ObservableProperty]
    public partial ElevatorStatus ElevatorStatus { get; set; } = ElevatorStatus.NotRunning;
    /// <summary>指示当前是否允许启动提权进程。</summary>
    [ObservableProperty]
    public partial bool CanStartElevator { get; set; }
    private Process? _elevatorProcess;

    /// <summary>初始化或启动失败时的错误信息。</summary>
    public string? ErrorMessage { get; private set; }

    private bool _exitHandlerRegistered;

    private bool _isInitialized;

    /// <summary>创建提权辅助进程服务。</summary>
    /// <param name="skinManagerService">用于定位 3dmigoto 根目录的皮肤管理服务。</param>
    public ElevatorService(ISkinManagerService skinManagerService)
    {
        _skinManagerService = skinManagerService;
    }

    /// <summary>初始化服务：检查 Elevator.exe 是否存在，并据此设置能否启动。</summary>
    public void Initialize()
    {
        if (_isInitialized)
            throw new InvalidOperationException("ElevatorService is already initialized");
        Logger.LogDebug("Initializing ElevatorService");
        var elevatorPath = Path.Combine(PathProvider.RootDirectory, ElevatorProcessName);
        if (Path.Exists(elevatorPath))
        {
            Logger.LogDebug(ElevatorProcessName + " found at: " + elevatorPath);
            UiDispatcher.TryEnqueue(() => CanStartElevator = true);
            _isInitialized = true;
            return;
        }

        Logger.LogWarning("Elevator.exe not found");
        ErrorMessage = "Elevator.exe not found";
        ElevatorStatus = ElevatorStatus.InitializingFailed;
        UiDispatcher.TryEnqueue(() => CanStartElevator = false);
    }

    /// <summary>以管理员权限启动 Elevator.exe；已在运行时直接返回 <see langword="false"/>。</summary>
    /// <returns>是否成功启动。</returns>
    public bool StartElevator()
    {
        if (_elevatorProcess is { HasExited: false })
        {
            Logger.LogInformation("Elevator.exe is already running");
            return false;
        }

        // 取当前用户名（去掉域前缀）作为参数传给 Elevator.exe，用于会话识别
        var currentUser = WindowsIdentity.GetCurrent().Name;
        currentUser = currentUser.Split("\\").LastOrDefault() ?? currentUser;

        _elevatorProcess = Process.Start(new ProcessStartInfo(ElevatorProcessName)
        {
            UseShellExecute = true,
            CreateNoWindow = false,
            WindowStyle = ProcessWindowStyle.Hidden,
            Verb = "runas", // 触发 UAC 提权
            ArgumentList = { currentUser }
        });

        if (_elevatorProcess == null || _elevatorProcess.HasExited)
        {
            UiDispatcher.TryEnqueue(() => ElevatorStatus = ElevatorStatus.InitializingFailed);
            ErrorMessage = "Failed to start Elevator.exe";
            Logger.LogError("Failed to start Elevator.exe");
            return false;
        }

        UiDispatcher.TryEnqueue(() => ElevatorStatus = ElevatorStatus.Running);
        ;

        _elevatorProcess.Exited += (sender, args) =>
        {
            UiDispatcher.TryEnqueue(() =>
            {
                ElevatorStatus = ElevatorStatus.NotRunning;
                CanStartElevator = true;
            });
            Logger.LogInformation("Elevator.exe exited with exit code: {ExitCode}", _elevatorProcess.ExitCode);
        };

        UiDispatcher.TryEnqueue(() => CanStartElevator = false);

        if (_exitHandlerRegistered)
            return true;


        WindowManagerService.MainWindow.Closed += MainWindowExitHandler;
        _exitHandlerRegistered = true;
        return true;
    }


    // 主窗口关闭时结束提权进程，避免残留
    private void MainWindowExitHandler(object sender, WindowEventArgs args)
    {
        if (_elevatorProcess is { HasExited: false })
        {
            Logger.LogInformation("Killing Elevator.exe");
            _elevatorProcess.Kill();
            Logger.LogDebug("Elevator.exe killed");
        }
    }

    /// <summary>请求提权进程刷新模组；已有一个未完成的刷新任务时复用它（防抖）。</summary>
    /// <returns>表示刷新完成的任务。</returns>
    public Task RefreshGenshinMods()
    {
        if (_elevatorProcess is null || _elevatorProcess.HasExited)
        {
            Logger.LogDebug("Elevator.exe is not running");
            return Task.CompletedTask;
        }

        lock (_refreshLock)
        {
            if (_refreshTask is { IsCompleted: false })
            {
                return _refreshTask;
            }

            _refreshTask = Task.Run(async () =>
            {
                await InternalRefreshGenshinMods().ConfigureAwait(false);
                await Task.Delay(500).ConfigureAwait(false); // Debounce
            });

            return _refreshTask;
        }
    }

    private FileSystemWatcher? _userIniWatcher;

    private TaskCompletionSource<bool>? _userIniChangedTcs;

    /// <summary>
    /// 刷新模组并等待 3dmigoto 的 user.ini 被写入（最多等待 5 秒）；
    /// 根目录或文件不存在时直接刷新后返回。
    /// </summary>
    public async Task RefreshAndWaitForUserIniChangesAsync()
    {
        var userIniPath = Path.Combine(_skinManagerService.ThreeMigotoRootfolder, Constants.UserIniFileName);
        if (!Directory.Exists(_skinManagerService.ThreeMigotoRootfolder) || !File.Exists(userIniPath))
        {
            await RefreshGenshinMods().ConfigureAwait(false);
            return;
        }

        _userIniChangedTcs = new TaskCompletionSource<bool>();

        if (_userIniWatcher is null)
        {
            _userIniWatcher ??= new FileSystemWatcher
            {
                Path = _skinManagerService.ThreeMigotoRootfolder,
                Filter = Constants.UserIniFileName,
                NotifyFilter = NotifyFilters.LastWrite
            };

            _userIniWatcher.Changed += (sender, args) =>
            {
                if (_userIniChangedTcs is { Task: { IsCompleted: false } })
                    _userIniChangedTcs.TrySetResult(true);
            };
        }

        try
        {
            _userIniWatcher.EnableRaisingEvents = true;

            // Create timeout
            // 5 秒超时兜底：即使未收到文件变更也结束等待
            _ = Task.Delay(5000).ContinueWith(task =>
            {
                if (_userIniChangedTcs is { Task: { IsCompleted: false } })
                    _userIniChangedTcs.TrySetResult(true);
            });


            await RefreshGenshinMods().ConfigureAwait(false);

            await _userIniChangedTcs.Task.ConfigureAwait(false);
        }
        finally
        {
            _userIniWatcher.EnableRaisingEvents = false;
        }
    }

    private async Task InternalRefreshGenshinMods()
    {
        try
        {
            // 通过命名管道向 Elevator.exe 发送刷新命令（"0" 约定为刷新）
            await using var pipeClient = new NamedPipeClientStream(".", ElevatorPipeName, PipeDirection.Out);
            await pipeClient.ConnectAsync(TimeSpan.FromSeconds(5), default);
            await using var writer = new StreamWriter(pipeClient);
            Logger.LogDebug("Sending command: {Command}", nameof(InternalRefreshGenshinMods));
            await writer.WriteLineAsync("0");
            await writer.FlushAsync();
            Logger.LogDebug("Done");
            await UiDispatcher.EnqueueAsync(async () =>
            {
                await Task.Delay(500);
                WindowManagerService.MainWindow.SetForegroundWindow();
                WindowManagerService.MainWindow.Activate();
            });
        }
        // 连接管道超时（例如 Elevator.exe 尚未就绪）时仅记录日志
        catch (TimeoutException e)
        {
            Logger.LogError(e, "Failed to Refresh Genshin Mods");
        }
    }

    /// <summary>根据进程实际状态刷新并返回 <see cref="ElevatorStatus"/>。</summary>
    /// <returns>当前提权进程状态。</returns>
    public ElevatorStatus CheckStatus()
    {
        ElevatorStatus = _elevatorProcess is { HasExited: false } ? ElevatorStatus.Running : ElevatorStatus.NotRunning;
        return ElevatorStatus;
    }
}

/// <summary>提权辅助进程的运行状态。</summary>
public enum ElevatorStatus
{
    /// <summary>初始化或启动失败。</summary>
    InitializingFailed = -1,
    /// <summary>未运行。</summary>
    NotRunning = 0,
    /// <summary>正在运行。</summary>
    Running
}