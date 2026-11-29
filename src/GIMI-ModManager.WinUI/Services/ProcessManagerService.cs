using CommunityToolkit.Mvvm.ComponentModel;
using GIMI_ModManager.Core.Services.CommandService;
using GIMI_ModManager.Core.Services.CommandService.Models;
using GIMI_ModManager.WinUI.Models.Options;
using GIMI_ModManager.WinUI.Services.Notifications;
using Microsoft.Extensions.Logging;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace GIMI_ModManager.WinUI.Services;

// This is an old class that was its own thing at some point. Now that CommandService is a thing, this class is just a wrapper for CommandService
public abstract partial class BaseProcessManager<TProcessOptions> : ObservableObject, IProcessManager
    where TProcessOptions : ProcessOptionsBase, new()
{
    // The generic base type can't use the [Inject] generator, so the services are resolved lazily here.
    private CommandService CommandService
    {
        get => field ??= InjectServiceLocator.Get<CommandService>();
    }

    private CommandHandlerService CommandHandler
    {
        get => field ??= InjectServiceLocator.Get<CommandHandlerService>();
    }

    private NotificationManager NotificationManager
    {
        get => field ??= InjectServiceLocator.Get<NotificationManager>();
    }

    private CommandDefinition? _commandDefinition;
    private ProcessCommand? _process;


    private ILogger? _logger;


    public string ProcessName { get; protected set; } = string.Empty;

    private ILogger Logger => _logger ??= GetLogger();

    protected abstract ILogger GetLogger();

    [ObservableProperty]
    public partial string? ProcessPath { get; set; }


    [ObservableProperty]
    public partial ProcessStatus ProcessStatus { get; set; } = ProcessStatus.NotInitialized;

    public bool IsGameProcessManager => GetType() == typeof(GenshinProcessManager);

    [MemberNotNullWhen(true, nameof(_commandDefinition), nameof(ProcessPath))]
    public async Task<bool> TryInitialize()
    {
        if (GetType() == typeof(GenshinProcessManager))
        {
            _commandDefinition =
                (await CommandService.GetCommandDefinitionsAsync()).FirstOrDefault(c => c.IsGameStartCommand);
        }
        else if (GetType() == typeof(ThreeDMigtoProcessManager))
        {
            _commandDefinition =
                (await CommandService.GetCommandDefinitionsAsync()).FirstOrDefault(c => c.IsModelImporterCommand);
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

    public async Task ResetProcessOptions()
    {
        if (ProcessStatus == ProcessStatus.NotInitialized || _commandDefinition is null)
            return;

        await CommandService.DeleteCommandDefinitionAsync(_commandDefinition.Id);
        ProcessStatus = ProcessStatus.NotInitialized;
        _commandDefinition = null;
    }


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
            Logger.LogWarning($"{ProcessName} is not initialized");
            return;
        }


        var result = await CommandHandler.RunCommandAsync(_commandDefinition.Id, null);

        if (!result.IsSuccess)
        {
            if (result.Exception is Win32Exception e)
            {
                var message = $"Failed to start {ProcessName}";

                if (e.NativeErrorCode == 1223)
                {
                    message =
                        $"Failed to start {ProcessName}, this can happen due to the user cancelling the UAC (admin) prompt";
                }
                else if (e.NativeErrorCode == 740)
                {
                    message =
                        $"Failed to start {ProcessName}, this can happen if the exe has the 'Run as administrator' option enabled in the exe properties";
                }

                NotificationManager.ShowNotification("Could not start process", message, null);
                return;
            }


            if (result.HasNotification)
            {
                NotificationManager.ShowNotification(result.Notification);
                return;
            }

            NotificationManager.ShowNotification("Could not start process", "An unknown error occurred", null);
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
        Logger.LogDebug("{ProcessName} exited with exit code: {ExitCode}", ProcessName,
            _process?.ExitCode ?? 13337);
        _process = null;
    }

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

        var runningCommand = await CommandHandler.GetRunningCommandAsync(_commandDefinition.Id);
        ProcessStatus = runningCommand.Any() ? ProcessStatus.Running : ProcessStatus.NotRunning;
    }

    public async Task StopProcess()
    {
        if (_process is { HasExited: false })
        {
            Logger.LogInformation($"Killing {ProcessName}");
            await _process.KillAsync().ConfigureAwait(false);
            Logger.LogDebug($"{ProcessName} killed");
        }
    }

    public async Task SetCommandAsync(CommandDefinition commandDefinition)
    {
        await ResetProcessOptions();
        await CommandService.SaveCommandDefinitionAsync(commandDefinition);
        await CommandService.SetSpecialCommands(commandDefinition.Id,
            gameStart: GetType() == typeof(GenshinProcessManager),
            modelImporterStart: GetType() == typeof(ThreeDMigtoProcessManager));
        await TryInitialize();
    }
}

public enum ProcessStatus
{
    /// <summary>
    /// Process path not set and process is not running
    /// </summary>
    NotInitialized,

    /// <summary>
    /// Path set but process not running
    /// </summary>
    NotRunning,

    /// <summary>
    /// Path set and process running
    /// </summary>
    Running
}

public partial class GenshinProcessManager : BaseProcessManager<GenshinProcessOptions>
{
    [Inject]
    public partial ILogger<GenshinProcessManager> Logger { get; set; }

    protected override ILogger GetLogger() => Logger;
}

public partial class ThreeDMigtoProcessManager : BaseProcessManager<MigotoProcessOptions>
{
    [Inject]
    public partial ILogger<ThreeDMigtoProcessManager> Logger { get; set; }

    protected override ILogger GetLogger() => Logger;
}

public interface IProcessManager
{
    public bool IsGameProcessManager { get; }
    public string ProcessName { get; }
    public string? ProcessPath { get; }
    public ProcessStatus ProcessStatus { get; }

    public Task<bool> TryInitialize();
    public Task ResetProcessOptions();
    public Task StartProcess();
    public Task CheckStatus();
    public Task SetCommandAsync(CommandDefinition commandDefinition);
}