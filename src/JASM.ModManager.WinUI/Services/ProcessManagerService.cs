using CommunityToolkit.Mvvm.ComponentModel;
using JASM.ModManager.Core.Services.CommandService;
using JASM.ModManager.Core.Services.CommandService.Models;
using JASM.ModManager.WinUI.Models.Options;
using JASM.ModManager.WinUI.Services.Notifications;
using Microsoft.Extensions.Logging;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace JASM.ModManager.WinUI.Services;

// 这是一个旧类，曾经是独立实现。现在有了 CommandService，这个类只是 CommandService 的包装器
/// <summary>
/// 进程管理器基类：基于 <see cref="CommandService"/> 管理外部进程（游戏或模型导入器）的初始化、启动与停止。
/// </summary>
/// <typeparam name="TProcessOptions">该管理器使用的进程选项类型。</typeparam>
public abstract partial class BaseProcessManager<TProcessOptions> : ObservableObject, IProcessManager
    where TProcessOptions : ProcessOptionsBase, new()
{
    private readonly ILanguageLocalizer _localizer;
    private readonly CommandService _commandService;
    private readonly CommandHandlerService _commandHandler;
    private readonly NotificationManager _notificationManager;
    private readonly ILogger _logger;

    private CommandDefinition? _commandDefinition;
    private ProcessCommand? _process;

    /// <summary>创建进程管理器基类。</summary>
    /// <param name="localizer">语言本地化器。</param>
    /// <param name="commandService">命令服务。</param>
    /// <param name="commandHandler">命令处理器服务。</param>
    /// <param name="notificationManager">通知管理器。</param>
    /// <param name="logger">日志记录器。</param>
    protected BaseProcessManager(ILanguageLocalizer localizer, CommandService commandService,
        CommandHandlerService commandHandler, NotificationManager notificationManager, ILogger logger)
    {
        _localizer = localizer;
        _commandService = commandService;
        _commandHandler = commandHandler;
        _notificationManager = notificationManager;
        _logger = logger;
    }

    /// <summary>进程的显示名称。</summary>
    public string ProcessName { get; protected set; } = string.Empty;

    /// <summary>进程可执行文件的路径。</summary>
    [ObservableProperty]
    public partial string? ProcessPath { get; set; }


    /// <summary>当前进程状态。</summary>
    [ObservableProperty]
    public partial ProcessStatus ProcessStatus { get; set; } = ProcessStatus.NotInitialized;

    /// <summary>该管理器是否用于管理游戏进程。</summary>
    public bool IsGameProcessManager => GetType() == typeof(GenshinProcessManager);

    /// <summary>根据具体类型查找对应的命令定义并初始化进程信息。</summary>
    /// <returns>是否成功初始化。</returns>
    [MemberNotNullWhen(true, nameof(_commandDefinition), nameof(ProcessPath))]
    public async Task<bool> TryInitialize()
    {
        if (GetType() == typeof(GenshinProcessManager))
        {
            _commandDefinition =
                (await _commandService.GetCommandDefinitionsAsync()).FirstOrDefault(c => c.IsGameStartCommand);
        }
        else if (GetType() == typeof(ThreeDMigtoProcessManager))
        {
            _commandDefinition =
                (await _commandService.GetCommandDefinitionsAsync()).FirstOrDefault(c => c.IsModelImporterCommand);
        }
        else
        {
            throw new InvalidOperationException("Unknown process manager type");
        }

        if (_commandDefinition is null)
        {
            ProcessStatus = ProcessStatus.NotInitialized;

            if (_process is not null)
                Debugger.Break();

            _process = null;
            return false;
        }

        ProcessPath = _commandDefinition.ExecutionOptions.Command;
        ProcessName = _commandDefinition.CommandDisplayName;
        await CheckStatus();
        return true;
    }

    /// <summary>删除当前的命令定义并重置为未初始化状态。</summary>
    public async Task ResetProcessOptions()
    {
        if (ProcessStatus == ProcessStatus.NotInitialized || _commandDefinition is null)
            return;

        await _commandService.DeleteCommandDefinitionAsync(_commandDefinition.Id);
        ProcessStatus = ProcessStatus.NotInitialized;
        _commandDefinition = null;
    }


    /// <summary>启动进程，并根据失败原因向用户展示相应通知。</summary>
    public async Task StartProcess()
    {
        if (!await TryInitialize())
            return;

        if (ProcessStatus == ProcessStatus.Running && _process is not null)
        {
            _process.Exited -= OnProcessOnExited;
            _process = null;
        }

        if (ProcessStatus == ProcessStatus.NotInitialized || _commandDefinition is null)
        {
            _logger.LogWarning($"{ProcessName} is not initialized");
            return;
        }


        var result = await _commandHandler.RunCommandAsync(_commandDefinition.Id, null);

        if (!result.IsSuccess)
        {
            if (result.Exception is Win32Exception e)
            {
                var message = _localizer.GetFormattedStringOrDefault("/Notifications/FailedToStartProcess",
                    "Failed to start {0}", ProcessName);

                // 1223 = 用户取消了 UAC 提示；740 = 目标程序要求以管理员身份运行
                if (e.NativeErrorCode == 1223)
                {
                    message = _localizer.GetFormattedStringOrDefault("/Notifications/FailedToStartProcessUac",
                        "Failed to start {0}, this can happen due to the user cancelling the UAC (admin) prompt",
                        ProcessName);
                }
                else if (e.NativeErrorCode == 740)
                {
                    message = _localizer.GetFormattedStringOrDefault("/Notifications/FailedToStartProcessRunAsAdmin",
                        "Failed to start {0}, this can happen if the exe has the 'Run as administrator' option enabled in the exe properties",
                        ProcessName);
                }

                _notificationManager.ShowNotification(_localizer.GetLocalizedStringOrDefault("/Notifications/CouldNotStartProcess", "Could not start process"), message, null);
                return;
            }


            if (result.HasNotification)
            {
                _notificationManager.ShowNotification(result.Notification);
                return;
            }

            _notificationManager.ShowNotification(_localizer.GetLocalizedStringOrDefault("/Notifications/CouldNotStartProcess", "Could not start process"), _localizer.GetLocalizedStringOrDefault("/Notifications/AnUnknownErrorOccurred", "An unknown error occurred"), null);
            return;
        }

        var process = result.Value;

        if (process.HasExited)
        {
            ProcessStatus = ProcessStatus.NotRunning;
            return;
        }


        process.Exited += OnProcessOnExited;

        _process = process;
    }


    private void OnProcessOnExited(object? sender, EventArgs args)
    {
        ProcessStatus = ProcessStatus.NotRunning;
        _logger.LogDebug("{ProcessName} exited with exit code: {ExitCode}", ProcessName,
            _process?.ExitCode ?? 13337);
        _process = null;
    }

    /// <summary>检查进程当前是否正在运行，并更新 <see cref="ProcessStatus"/>。</summary>
    public async Task CheckStatus()
    {
        if (_commandDefinition is null)
        {
            ProcessStatus = ProcessStatus.NotInitialized;
            return;
        }

        if (_process is { HasExited: false })
        {
            ProcessStatus = ProcessStatus.Running;
            return;
        }

        var runningCommand = await _commandHandler.GetRunningCommandAsync(_commandDefinition.Id);
        ProcessStatus = runningCommand.Any() ? ProcessStatus.Running : ProcessStatus.NotRunning;
    }

    /// <summary>若进程仍在运行则将其结束。</summary>
    public async Task StopProcess()
    {
        if (_process is { HasExited: false })
        {
            _logger.LogInformation($"Killing {ProcessName}");
            await _process.KillAsync().ConfigureAwait(false);
            _logger.LogDebug($"{ProcessName} killed");
        }
    }

    /// <summary>保存新的命令定义，并将其标记为对应类型的特殊命令（游戏启动或模型导入）。</summary>
    /// <param name="commandDefinition">要保存的命令定义。</param>
    public async Task SetCommandAsync(CommandDefinition commandDefinition)
    {
        await ResetProcessOptions();
        await _commandService.SaveCommandDefinitionAsync(commandDefinition);
        await _commandService.SetSpecialCommands(commandDefinition.Id,
            gameStart: GetType() == typeof(GenshinProcessManager),
            modelImporterStart: GetType() == typeof(ThreeDMigtoProcessManager));
        await TryInitialize();
    }
}

/// <summary>进程的运行状态。</summary>
public enum ProcessStatus
{
    /// <summary>
    /// 未设置进程路径且进程未运行
    /// </summary>
    NotInitialized,

    /// <summary>
    /// 已设置路径但进程未运行
    /// </summary>
    NotRunning,

    /// <summary>
    /// 已设置路径且进程正在运行
    /// </summary>
    Running
}

/// <summary>游戏（原神）进程管理器。</summary>
public class GenshinProcessManager(
    ILanguageLocalizer localizer,
    CommandService commandService,
    CommandHandlerService commandHandler,
    NotificationManager notificationManager,
    ILogger<GenshinProcessManager> logger)
    : BaseProcessManager<GenshinProcessOptions>(localizer, commandService, commandHandler, notificationManager,
        logger);

/// <summary>3DMigoto（模型导入器）进程管理器。</summary>
public class ThreeDMigtoProcessManager(
    ILanguageLocalizer localizer,
    CommandService commandService,
    CommandHandlerService commandHandler,
    NotificationManager notificationManager,
    ILogger<ThreeDMigtoProcessManager> logger)
    : BaseProcessManager<MigotoProcessOptions>(localizer, commandService, commandHandler, notificationManager,
        logger);

/// <summary>进程管理器接口，统一游戏进程与模型导入器进程的操作。</summary>
public interface IProcessManager
{
    /// <summary>是否用于管理游戏进程。</summary>
    public bool IsGameProcessManager { get; }
    /// <summary>进程显示名称。</summary>
    public string ProcessName { get; }
    /// <summary>进程可执行文件路径。</summary>
    public string? ProcessPath { get; }
    /// <summary>当前进程状态。</summary>
    public ProcessStatus ProcessStatus { get; }

    /// <summary>尝试初始化进程信息。</summary>
    public Task<bool> TryInitialize();
    /// <summary>重置进程选项。</summary>
    public Task ResetProcessOptions();
    /// <summary>启动进程。</summary>
    public Task StartProcess();
    /// <summary>检查进程状态。</summary>
    public Task CheckStatus();
    /// <summary>设置进程对应的命令定义。</summary>
    public Task SetCommandAsync(CommandDefinition commandDefinition);
}