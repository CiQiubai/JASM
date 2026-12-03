using JASM.ModManager.Core.Contracts.Results;
using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.Services.AppLifecycle;
using Microsoft.Extensions.Logging;
using System.Diagnostics;

namespace JASM.ModManager.WinUI.Services.AppManagement.Updating;

/// <summary>
/// 自动更新器服务：负责更新自动更新器本体，以及启动自更新进程。
/// </summary>
public partial class AutoUpdaterService
{
    private readonly ILogger<AutoUpdaterService> _logger;
    private readonly UpdateChecker _updateChecker;
    private readonly AppLifecycleState _lifecycleState;

    /// <summary>当前自动更新器所在的文件夹名称。</summary>
    public const string AutoUpdaterFolder = "JASM - Auto Updater";
    /// <summary>待替换的新自动更新器文件夹名称。</summary>
    public const string NewAutoUpdaterFolder = "JASM - Auto Updater_New";
    /// <summary>自动更新器的可执行文件名。</summary>
    public const string AutoUpdaterExe = "JASM - Auto Updater.exe";

    private readonly DirectoryInfo _oldAutoUpdaterFolder;
    private readonly DirectoryInfo _newAutoUpdaterFolder;
    private readonly DirectoryInfo _currentAutoUpdaterFolder;

    // 严格来说这不算真正的锁，但用于当前目的已经足够。
    // 上层的 [RelayCommand] 也能防止用户启动多个更新进程。
    private static int _hasStartedSelfUpdateProcess;

    /// <summary>自动更新器文件夹是否存在且包含可执行文件。</summary>
    public bool AutoUpdaterExists =>
        _currentAutoUpdaterFolder.Exists && ContainsAutoUpdaterExe(_currentAutoUpdaterFolder);

    /// <summary>创建自动更新器服务。</summary>
    /// <param name="updateChecker">用于获取当前版本的更新检查器。</param>
    /// <param name="lifecycleState">应用生命周期状态，用于保护文件替换过程。</param>
    /// <param name="pathProvider">应用路径提供者。</param>
    /// <param name="logger">日志记录器。</param>
    public AutoUpdaterService(UpdateChecker updateChecker, AppLifecycleState lifecycleState,
        IAppPathProvider pathProvider, ILogger<AutoUpdaterService> logger)
    {
        _updateChecker = updateChecker;
        _lifecycleState = lifecycleState;
        _logger = logger;
        _oldAutoUpdaterFolder = new DirectoryInfo(Path.Combine(pathProvider.RootDirectory, AutoUpdaterFolder));
        _newAutoUpdaterFolder = new DirectoryInfo(Path.Combine(pathProvider.RootDirectory, NewAutoUpdaterFolder));
        _currentAutoUpdaterFolder = new DirectoryInfo(Path.Combine(pathProvider.RootDirectory, AutoUpdaterFolder));
    }


    /// <summary>
    /// 若存在待替换的新自动更新器，则删除旧文件夹并替换；否则沿用现有的自动更新器。
    /// </summary>
    public void UpdateAutoUpdater()
    {
        var isValidNewAutoUpdater = _newAutoUpdaterFolder.Exists &&
                                    ContainsAutoUpdaterExe(_newAutoUpdaterFolder);
        // 没有新的自动更新器，因此无法更新当前的自动更新器。
        if (!isValidNewAutoUpdater)
        {
            var isValidOldAutoUpdater = _oldAutoUpdaterFolder.Exists &&
                                        ContainsAutoUpdaterExe(_oldAutoUpdaterFolder);

            if (!isValidOldAutoUpdater)
            {
                _logger.LogInformation("No auto updater found, auto updating is disabled.");
                return;
            }


            _logger.LogDebug("No new auto updater found, using current one.");
            return;
        }

        // 存在新的自动更新器，因此可以更新当前的自动更新器。
        // 替换更新器期间不能被打断：持有临界区让关闭流程等我们完成，而不是直接开始清理。
        using var criticalSection = _lifecycleState.EnterCriticalSection();
        try
        {
            if (_oldAutoUpdaterFolder.Exists)
            {
                _logger.LogInformation("Updating Auto Updater...");
                _oldAutoUpdaterFolder.Delete(true);
            }
            else
                _logger.LogDebug("No old auto updater found, using new one.");


            _newAutoUpdaterFolder.MoveTo(_oldAutoUpdaterFolder.FullName);
            _logger.LogInformation("Auto Updater updated successfully.");
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to update Auto Updater.");
        }
    }


    /// <summary>启动自更新进程（保证只会启动一次）。</summary>
    /// <returns>启动结果；重复调用或失败时返回错误。</returns>
    public StartSelfUpdateResult StartSelfUpdateProcess()
    {
        if (Interlocked.Exchange(ref _hasStartedSelfUpdateProcess, 1) == 1)
        {
            _logger.LogWarning("Self update process already started.");
            return new JasmError[] { new JasmError.Conflict("Self update process already started.") };
        }

        _logger.LogInformation("Starting self update process...");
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
            _logger.LogError("Current auto updater folder does not exist. Could not find the update folder: {Folder}",
                _currentAutoUpdaterFolder.FullName);
            return new JasmError[]
            {
                new JasmError.NotFound(
                    $"Current auto updater folder does not exist. Could not find the update folder: {_currentAutoUpdaterFolder.FullName}")
            };
        }

        if (!ContainsAutoUpdaterExe(_currentAutoUpdaterFolder))
        {
            _logger.LogError(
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
            _logger.LogError("Auto updater is already running.");
            return new JasmError[] { new JasmError.Conflict("Auto updater is already running.") };
        }

        try
        {
            _logger.LogInformation("Starting Auto Updater...");
            var process = Process.Start(new ProcessStartInfo
            {
                FileName = Path.Combine(_currentAutoUpdaterFolder.FullName, AutoUpdaterExe),
                WorkingDirectory = _currentAutoUpdaterFolder.FullName,
                Arguments = _updateChecker.CurrentVersion.ToString().Trim('v') ?? "",
                UseShellExecute = true
            });

            if (process is null || process.HasExited)
            {
                _logger.LogError("Failed to start Auto Updater.");
                return new JasmError[] { new JasmError.Unexpected("Failed to start Auto Updater.") };
            }
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to start Auto Updater.");
            return new JasmError[]
            {
                new JasmError.Unexpected($"An error occurred while starting the Auto Updater. Reason: {e.Message}", e)
            };
        }

        _logger.LogInformation("Self update process started successfully.");

        // 退出由调用方通过 LifeCycleService 统一触发，这里不再直接 Application.Current.Exit()。
        return new Success();
    }

    private static bool ContainsAutoUpdaterExe(DirectoryInfo directoryInfo)
    {
        return directoryInfo.EnumerateFileSystemInfos().Any(f =>
            f.Name.Equals(AutoUpdaterExe, StringComparison.CurrentCultureIgnoreCase));
    }
}