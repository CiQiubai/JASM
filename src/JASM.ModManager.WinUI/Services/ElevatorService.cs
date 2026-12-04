using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.WinUI;
using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService.Models;
using JASM.ModManager.Core.Helpers;
using JASM.ModManager.WinUI.Contracts.Services;
using JASM.ModManager.WinUI.Services.AppManagement;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Principal;

namespace JASM.ModManager.WinUI.Services;

/// <summary>
/// 提权辅助进程服务：负责启动/监控以管理员权限运行的 Elevator.exe，
/// 并通过命名管道通知它刷新模组。
/// </summary>
public partial class ElevatorService : ObservableObject
{
    private readonly ILogger<ElevatorService> _logger;
    private readonly IAppPathProvider _pathProvider;
    private readonly IUiDispatcher _uiDispatcher;
    private readonly IWindowManagerService _windowManagerService;
    private readonly ISkinManagerService _skinManagerService;
    private readonly SelectedGameService _selectedGameService;
    /// <summary>与 Elevator.exe 通信的命名管道名称。</summary>
    public const string ElevatorPipeName = "MyPipess";
    /// <summary>提权辅助进程的文件名。</summary>
    public const string ElevatorProcessName = "Elevator.exe";
    private Task? _refreshTask;
    private readonly Lock _refreshLock = new();
    private bool _elevatorExists;

    /// <summary>当前提权进程的运行状态。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStartElevator))]
    public partial ElevatorStatus ElevatorStatus { get; set; } = ElevatorStatus.NotRunning;
    /// <summary>指示当前是否允许启动提权进程：Elevator.exe 存在且尚未运行。</summary>
    public bool CanStartElevator => _elevatorExists && ElevatorStatus != ElevatorStatus.Running;
    private Process? _elevatorProcess;

    /// <summary>初始化或启动失败时的错误信息。</summary>
    public string? ErrorMessage { get; private set; }

    private bool _exitHandlerRegistered;

    private bool _isInitialized;

    /// <summary>创建提权辅助进程服务。</summary>
    /// <param name="skinManagerService">用于定位 3dmigoto 根目录的皮肤管理服务。</param>
    /// <param name="logger">日志记录器。</param>
    /// <param name="pathProvider">应用路径提供者。</param>
    /// <param name="uiDispatcher">UI 线程调度接缝。</param>
    /// <param name="windowManagerService">窗口管理服务。</param>
    /// <param name="selectedGameService">当前选中游戏服务，用于解析刷新目标进程。</param>
    public ElevatorService(ISkinManagerService skinManagerService, ILogger<ElevatorService> logger,
        IAppPathProvider pathProvider, IUiDispatcher uiDispatcher, IWindowManagerService windowManagerService,
        SelectedGameService selectedGameService)
    {
        _skinManagerService = skinManagerService;
        _logger = logger;
        _pathProvider = pathProvider;
        _uiDispatcher = uiDispatcher;
        _windowManagerService = windowManagerService;
        _selectedGameService = selectedGameService;
    }

    /// <summary>初始化服务：检查 Elevator.exe 是否存在，并据此设置能否启动。</summary>
    public void Initialize()
    {
        if (_isInitialized)
            throw new InvalidOperationException("ElevatorService is already initialized");
        _logger.LogDebug("Initializing ElevatorService");
        var elevatorPath = Path.Combine(_pathProvider.RootDirectory, ElevatorProcessName);
        if (Path.Exists(elevatorPath))
        {
            _logger.LogDebug(ElevatorProcessName + " found at: " + elevatorPath);
            SetElevatorExists(true);
            _isInitialized = true;
            return;
        }

        _logger.LogWarning("Elevator.exe not found");
        ErrorMessage = "Elevator.exe not found";
        SetElevatorStatus(ElevatorStatus.InitializingFailed);
    }

    /// <summary>以管理员权限启动 Elevator.exe；已在运行时直接返回 <see langword="false"/>。</summary>
    /// <returns>是否成功启动。</returns>
    public bool StartElevator()
    {
        if (_elevatorProcess is { HasExited: false })
        {
            _logger.LogInformation("Elevator.exe is already running");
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
            SetElevatorStatus(ElevatorStatus.InitializingFailed);
            ErrorMessage = "Failed to start Elevator.exe";
            _logger.LogError("Failed to start Elevator.exe");
            return false;
        }

        SetElevatorStatus(ElevatorStatus.Running);

        _elevatorProcess.Exited += (sender, args) =>
        {
            SetElevatorStatus(ElevatorStatus.NotRunning);
            _logger.LogInformation("Elevator.exe exited with exit code: {ExitCode}", _elevatorProcess.ExitCode);
        };

        if (_exitHandlerRegistered)
            return true;


        _windowManagerService.MainWindow.Closed += MainWindowExitHandler;
        _exitHandlerRegistered = true;
        return true;
    }


    // 主窗口关闭时结束提权进程，避免残留
    private void MainWindowExitHandler(object sender, WindowEventArgs args)
    {
        if (_elevatorProcess is { HasExited: false })
        {
            _logger.LogInformation("Killing Elevator.exe");
            _elevatorProcess.Kill();
            _logger.LogDebug("Elevator.exe killed");
        }
    }

    /// <summary>请求提权进程刷新当前游戏的模组；已有一个未完成的刷新任务时复用它（防抖）。</summary>
    /// <returns>表示刷新完成的任务。</returns>
    public Task RefreshMods()
    {
        if (_elevatorProcess is null || _elevatorProcess.HasExited)
        {
            _logger.LogDebug("Elevator.exe is not running");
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
                await InternalRefreshMods().ConfigureAwait(false);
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
            await RefreshMods().ConfigureAwait(false);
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


            await RefreshMods().ConfigureAwait(false);

            await _userIniChangedTcs.Task.ConfigureAwait(false);
        }
        finally
        {
            _userIniWatcher.EnableRaisingEvents = false;
        }
    }

    private async Task InternalRefreshMods()
    {
        try
        {
            var game = await _selectedGameService.GetSelectedGameAsync().ConfigureAwait(false);
            var processName = await GameInfo
                .ReadGameProcessNameAsync(_pathProvider.GetGameAssetsDirectory(game))
                .ConfigureAwait(false);

            if (string.IsNullOrEmpty(processName))
            {
                _logger.LogWarning("No GameProcessName configured for game {Game}; skipping refresh", game);
                return;
            }

            // 通过命名管道向 Elevator.exe 发送「0 <进程名>」刷新命令
            await using var pipeClient = new NamedPipeClientStream(".", ElevatorPipeName, PipeDirection.Out);
            await pipeClient.ConnectAsync(TimeSpan.FromSeconds(5), default);
            await using var writer = new StreamWriter(pipeClient);
            var command = $"0 {processName}";
            _logger.LogDebug("Sending command: {Command}", command);
            await writer.WriteLineAsync(command);
            await writer.FlushAsync();
            _logger.LogDebug("Done");
            await _uiDispatcher.EnqueueAsync(async () =>
            {
                await Task.Delay(500);
                _windowManagerService.MainWindow.SetForegroundWindow();
                _windowManagerService.MainWindow.Activate();
            });
        }
        // 连接管道超时（例如 Elevator.exe 尚未就绪）时仅记录日志
        catch (TimeoutException e)
        {
            _logger.LogError(e, "Failed to refresh mods");
        }
    }

    /// <summary>根据进程实际状态刷新并返回 <see cref="ElevatorStatus"/>。</summary>
    /// <returns>当前提权进程状态。</returns>
    public ElevatorStatus CheckStatus()
    {
        var status = _elevatorProcess is { HasExited: false } ? ElevatorStatus.Running : ElevatorStatus.NotRunning;
        SetElevatorStatus(status);
        return status;
    }

    /// <summary>在 UI 线程上更新状态，避免后台线程触发 PropertyChanged。</summary>
    private void SetElevatorStatus(ElevatorStatus status)
    {
        if (_uiDispatcher.Queue.HasThreadAccess)
            ElevatorStatus = status;
        else
            _uiDispatcher.TryEnqueue(() => ElevatorStatus = status);
    }

    /// <summary>在 UI 线程上更新 Elevator.exe 是否存在，并通知 <see cref="CanStartElevator"/>。</summary>
    private void SetElevatorExists(bool exists)
    {
        if (_uiDispatcher.Queue.HasThreadAccess)
        {
            _elevatorExists = exists;
            OnPropertyChanged(nameof(CanStartElevator));
        }
        else
        {
            _uiDispatcher.TryEnqueue(() =>
            {
                _elevatorExists = exists;
                OnPropertyChanged(nameof(CanStartElevator));
            });
        }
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