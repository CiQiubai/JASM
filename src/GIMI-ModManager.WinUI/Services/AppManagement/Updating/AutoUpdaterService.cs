using GIMI_ModManager.Core.Contracts.Results;
using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.Services.AppLifecycle;
using Microsoft.Extensions.Logging;
using System.Diagnostics;

namespace GIMI_ModManager.WinUI.Services.AppManagement.Updating;

public partial class AutoUpdaterService
{
    [Inject]
    public partial ILogger<AutoUpdaterService> Logger { get; set; }

    private readonly UpdateChecker _updateChecker;
    private readonly AppLifecycleState _lifecycleState;

    public const string AutoUpdaterFolder = "JASM - Auto Updater";
    public const string NewAutoUpdaterFolder = "JASM - Auto Updater_New";
    public const string AutoUpdaterExe = "JASM - Auto Updater.exe";

    private readonly DirectoryInfo _oldAutoUpdaterFolder;

    private readonly DirectoryInfo _newAutoUpdaterFolder;

    private readonly DirectoryInfo _currentAutoUpdaterFolder;

    // Not really a proper lock, but it's good enough for this purposes.
    // Upper [RelayCommand]'s also stop the user from starting multiple update processes.
    private static int _hasStartedSelfUpdateProcess;

    public bool AutoUpdaterExists =>
        _currentAutoUpdaterFolder.Exists && ContainsAutoUpdaterExe(_currentAutoUpdaterFolder);

    public AutoUpdaterService(UpdateChecker updateChecker, AppLifecycleState lifecycleState,
        IAppPathProvider pathProvider)
    {
        _updateChecker = updateChecker;
        _lifecycleState = lifecycleState;
        _oldAutoUpdaterFolder = new DirectoryInfo(Path.Combine(pathProvider.RootDirectory, AutoUpdaterFolder));
        _newAutoUpdaterFolder = new DirectoryInfo(Path.Combine(pathProvider.RootDirectory, NewAutoUpdaterFolder));
        _currentAutoUpdaterFolder = new DirectoryInfo(Path.Combine(pathProvider.RootDirectory, AutoUpdaterFolder));
    }


    public void UpdateAutoUpdater()
    {
        var isValidNewAutoUpdater = _newAutoUpdaterFolder.Exists &&
                                    ContainsAutoUpdaterExe(_newAutoUpdaterFolder);
        // There is no new auto updater, so we can't update the current one.
        if (!isValidNewAutoUpdater)
        {
            var isValidOldAutoUpdater = _oldAutoUpdaterFolder.Exists &&
                                        ContainsAutoUpdaterExe(_oldAutoUpdaterFolder);

            if (!isValidOldAutoUpdater)
            {
                Logger.LogInformation("No auto updater found, auto updating is disabled.");
                return;
            }


            Logger.LogDebug("No new auto updater found, using current one.");
            return;
        }

        // There is a new auto updater, so we can update the current one.
        // 替换更新器期间不能被打断：持有临界区让关闭流程等我们完成，而不是直接开始清理。
        using var criticalSection = _lifecycleState.EnterCriticalSection();
        try
        {
            if (_oldAutoUpdaterFolder.Exists)
            {
                Logger.LogInformation("Updating Auto Updater...");
                _oldAutoUpdaterFolder.Delete(true);
            }
            else
                Logger.LogDebug("No old auto updater found, using new one.");


            _newAutoUpdaterFolder.MoveTo(_oldAutoUpdaterFolder.FullName);
            Logger.LogInformation("Auto Updater updated successfully.");
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Failed to update Auto Updater.");
        }
    }


    public StartSelfUpdateResult StartSelfUpdateProcess()
    {
        if (Interlocked.Exchange(ref _hasStartedSelfUpdateProcess, 1) == 1)
        {
            Logger.LogWarning("Self update process already started.");
            return new JasmError[] { new JasmError.Conflict("Self update process already started.") };
        }

        Logger.LogInformation("Starting self update process...");
        try
        {
            return _startSelfUpdateProcess();
        }
        finally
        {
            Volatile.Write(ref _hasStartedSelfUpdateProcess, 0);
        }
    }

    private StartSelfUpdateResult _startSelfUpdateProcess()
    {
        if (!_currentAutoUpdaterFolder.Exists)
        {
            Logger.LogError("Current auto updater folder does not exist. Could not find the update folder: {Folder}",
                _currentAutoUpdaterFolder.FullName);
            return new JasmError[]
            {
                new JasmError.NotFound(
                    $"Current auto updater folder does not exist. Could not find the update folder: {_currentAutoUpdaterFolder.FullName}")
            };
        }

        if (!ContainsAutoUpdaterExe(_currentAutoUpdaterFolder))
        {
            Logger.LogError(
                "Current auto updater folder does not contain the auto updater exe. Could not find {Exe} in {Folder}",
                AutoUpdaterExe, _currentAutoUpdaterFolder.FullName);

            return new JasmError[]
            {
                new JasmError.NotFound(
                    $"Current auto updater folder does not contain the auto updater exe. Could not find {AutoUpdaterExe} in {_currentAutoUpdaterFolder.FullName}")
            };
        }

        var isAutoUpdaterRunning = Process.GetProcessesByName(AutoUpdaterExe).Length != 0;

        if (isAutoUpdaterRunning)
        {
            Logger.LogError("Auto updater is already running.");
            return new JasmError[] { new JasmError.Conflict("Auto updater is already running.") };
        }

        try
        {
            Logger.LogInformation("Starting Auto Updater...");
            var process = Process.Start(new ProcessStartInfo
            {
                FileName = Path.Combine(_currentAutoUpdaterFolder.FullName, AutoUpdaterExe),
                WorkingDirectory = _currentAutoUpdaterFolder.FullName,
                Arguments = _updateChecker.CurrentVersion.ToString().Trim('v') ?? "",
                UseShellExecute = true
            });

            if (process is null || process.HasExited)
            {
                Logger.LogError("Failed to start Auto Updater.");
                return new JasmError[] { new JasmError.Unexpected("Failed to start Auto Updater.") };
            }
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Failed to start Auto Updater.");
            return new JasmError[]
            {
                new JasmError.Unexpected($"An error occurred while starting the Auto Updater. Reason: {e.Message}", e)
            };
        }

        Logger.LogInformation("Self update process started successfully.");

        // 退出由调用方通过 LifeCycleService 统一触发，这里不再直接 Application.Current.Exit()。
        return new Success();
    }

    private static bool ContainsAutoUpdaterExe(DirectoryInfo directoryInfo)
    {
        return directoryInfo.EnumerateFileSystemInfos().Any(f =>
            f.Name.Equals(AutoUpdaterExe, StringComparison.CurrentCultureIgnoreCase));
    }
}