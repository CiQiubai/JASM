using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.WinUI;
using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.Helpers;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Principal;

namespace GIMI_ModManager.WinUI.Services;

public partial class ElevatorService : ObservableRecipient
{
    [Inject]
    public partial ILogger<ElevatorService> Logger { get; set; }

    [Inject]
    public partial IAppPathProvider PathProvider { get; set; }

    private readonly ISkinManagerService _skinManagerService;
    public const string ElevatorPipeName = "MyPipess";
    public const string ElevatorProcessName = "Elevator.exe";
    private Task? _refreshTask;
    private readonly Lock _refreshLock = new();

    [ObservableProperty]
    public partial ElevatorStatus ElevatorStatus { get; set; } = ElevatorStatus.NotRunning;
    [ObservableProperty]
    public partial bool CanStartElevator { get; set; }
    private Process? _elevatorProcess;

    public string? ErrorMessage { get; private set; }

    private bool _exitHandlerRegistered;

    private bool _isInitialized;

    public ElevatorService(ISkinManagerService skinManagerService)
    {
        _skinManagerService = skinManagerService;
    }

    public void Initialize()
    {
        if (_isInitialized)
            throw new InvalidOperationException("ElevatorService is already initialized");
        Logger.LogDebug("Initializing ElevatorService");
        var elevatorPath = Path.Combine(PathProvider.RootDirectory, ElevatorProcessName);
        if (Path.Exists(elevatorPath))
        {
            Logger.LogDebug(ElevatorProcessName + " found at: " + elevatorPath);
            App.MainWindow.DispatcherQueue.TryEnqueue(() => CanStartElevator = true);
            _isInitialized = true;
            return;
        }

        Logger.LogWarning("Elevator.exe not found");
        ErrorMessage = "Elevator.exe not found";
        ElevatorStatus = ElevatorStatus.InitializingFailed;
        App.MainWindow.DispatcherQueue.TryEnqueue(() => CanStartElevator = false);
    }

    public bool StartElevator()
    {
        if (_elevatorProcess is { HasExited: false })
        {
            Logger.LogInformation("Elevator.exe is already running");
            return false;
        }

        var currentUser = WindowsIdentity.GetCurrent().Name;
        currentUser = currentUser.Split("\\").LastOrDefault() ?? currentUser;

        _elevatorProcess = Process.Start(new ProcessStartInfo(ElevatorProcessName)
        {
            UseShellExecute = true,
            CreateNoWindow = false,
            WindowStyle = ProcessWindowStyle.Hidden,
            Verb = "runas",
            ArgumentList = { currentUser }
        });

        if (_elevatorProcess == null || _elevatorProcess.HasExited)
        {
            App.MainWindow.DispatcherQueue.TryEnqueue(() => ElevatorStatus = ElevatorStatus.InitializingFailed);
            ErrorMessage = "Failed to start Elevator.exe";
            Logger.LogError("Failed to start Elevator.exe");
            return false;
        }

        App.MainWindow.DispatcherQueue.TryEnqueue(() => ElevatorStatus = ElevatorStatus.Running);
        ;

        _elevatorProcess.Exited += (sender, args) =>
        {
            App.MainWindow.DispatcherQueue.TryEnqueue(() =>
            {
                ElevatorStatus = ElevatorStatus.NotRunning;
                CanStartElevator = true;
            });
            Logger.LogInformation("Elevator.exe exited with exit code: {ExitCode}", _elevatorProcess.ExitCode);
        };

        App.MainWindow.DispatcherQueue.TryEnqueue(() => CanStartElevator = false);

        if (_exitHandlerRegistered)
            return true;


        App.MainWindow.Closed += MainWindowExitHandler;
        _exitHandlerRegistered = true;
        return true;
    }


    private void MainWindowExitHandler(object sender, WindowEventArgs args)
    {
        if (_elevatorProcess is { HasExited: false })
        {
            Logger.LogInformation("Killing Elevator.exe");
            _elevatorProcess.Kill();
            Logger.LogDebug("Elevator.exe killed");
        }
    }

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
            await using var pipeClient = new NamedPipeClientStream(".", ElevatorPipeName, PipeDirection.Out);
            await pipeClient.ConnectAsync(TimeSpan.FromSeconds(5), default);
            await using var writer = new StreamWriter(pipeClient);
            Logger.LogDebug("Sending command: {Command}", nameof(InternalRefreshGenshinMods));
            await writer.WriteLineAsync("0");
            await writer.FlushAsync();
            Logger.LogDebug("Done");
            await App.MainWindow.DispatcherQueue.EnqueueAsync(async () =>
            {
                await Task.Delay(500);
                App.MainWindow.SetForegroundWindow();
                App.MainWindow.Activate();
            });
        }
        catch (TimeoutException e)
        {
            Logger.LogError(e, "Failed to Refresh Genshin Mods");
        }
    }

    public ElevatorStatus CheckStatus()
    {
        ElevatorStatus = _elevatorProcess is { HasExited: false } ? ElevatorStatus.Running : ElevatorStatus.NotRunning;
        return ElevatorStatus;
    }
}

public enum ElevatorStatus
{
    InitializingFailed = -1,
    NotRunning = 0,
    Running
}