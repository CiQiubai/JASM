using GIMI_ModManager.Core.Helpers;
using GIMI_ModManager.Core.Services.CommandService;
using GIMI_ModManager.Core.Services.CommandService.Models;
using GIMI_ModManager.WinUI.Services.ModHandling;
using GIMI_ModManager.WinUI.Services.Notifications;
using Microsoft.Extensions.Logging;
using System.ComponentModel;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace GIMI_ModManager.WinUI.Services;

/// <summary>
/// 命令处理服务：封装外部命令的可执行性检查、启动及运行状态查询。
/// </summary>
public partial class CommandHandlerService(CommandService commandService)
{
    /// <summary>日志记录器。</summary>
    [Inject]
    public partial ILogger<CommandHandlerService> Logger { get; set; }

    private readonly CommandService _commandService = commandService;


    /// <summary>检查指定命令是否可以启动，返回阻止启动的错误列表（为空表示可以启动）。</summary>
    /// <param name="commandId">命令定义标识。</param>
    /// <param name="variablesInput">命令所需特殊变量的输入值。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>错误信息集合；为空表示可以启动。</returns>
    public async Task<ICollection<string>> CanRunCommandAsync(Guid commandId, SpecialVariablesInput? variablesInput,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await InternalCanRunCommandAsync(commandId, variablesInput, cancellationToken);
        }
#if DEBUG
        catch (Exception)
        {
            throw;
        }
#else
        // 发布版本下将异常转换为可展示的错误信息，避免程序崩溃
        catch (Exception e)
        {
            Logger.LogError(e, "An error occured when checking if command can be started");
            return new List<string> { $"An error occured when checking if command can be started: {e.Message}" };
        }
#endif
    }

    private async Task<ICollection<string>> InternalCanRunCommandAsync(Guid commandId,
        SpecialVariablesInput? variablesInput,
        CancellationToken cancellationToken = default)
    {
        var command = await _commandService.GetCommandDefinitionAsync(commandId, cancellationToken: cancellationToken);

        if (command is null)
        {
            return [$"Command with id '{commandId}' not found"];
        }


        var errors = new List<string>();

        if (command.ExecutionOptions.Command.IsNullOrEmpty())
        {
            errors.Add("Executable path value is empty null or empty");
        }


        if (!File.Exists(command.ExecutionOptions.Command) && !IsExeFoundInPath(command))
        {
            errors.Add(
                $"Executable '{command.ExecutionOptions.Command}' not found in $PATH or Executable file does not exist");
        }


        if (command.ExecutionOptions.WorkingDirectory != SpecialVariables.TargetPath &&
            command.ExecutionOptions.WorkingDirectory is not null &&
            !Directory.Exists(command.ExecutionOptions.WorkingDirectory))
        {
            errors.Add(
                $"Working directory '{command.ExecutionOptions.WorkingDirectory}' does not exist");
        }


        // 这个检查有点乱，但目前只有 TargetPath 这一个特殊变量
        // 检查命令是否引用了特殊变量，以及调用方是否提供了对应的变量值
        if (command.ExecutionOptions.HasAnySpecialVariables())
        {
            if (variablesInput is null)
            {
                errors.Add($"Special variables are required for this command");
            }
            else
            {
                var strings = new[]
                {
                    command.ExecutionOptions.Command, command.ExecutionOptions.WorkingDirectory,
                    command.ExecutionOptions.Arguments
                };

                if (strings.Any(x => x is not null && x.Contains(SpecialVariables.TargetPath)) &&
                    !variablesInput.HasSpecialVariable(SpecialVariables.TargetPath))
                {
                    errors.Add($"Special variable '{SpecialVariables.TargetPath}' is required for this command");
                }
            }
        }

        var usesTargetPath = command.ExecutionOptions.HasAnySpecialVariables([SpecialVariables.TargetPath]);

        if (usesTargetPath &&
            (variablesInput is null || !variablesInput.HasSpecialVariable(SpecialVariables.TargetPath)))
        {
            errors.Add($"Special variable '{SpecialVariables.TargetPath}' is required for this command");
        }

        if (usesTargetPath)
        {
            var targetPath = variablesInput?.GetVariable(SpecialVariables.TargetPath);

            if (targetPath is not null && !Directory.Exists(targetPath))
            {
                errors.Add($"Target path '{targetPath}' does not exist");
            }
        }

        return errors;
    }

    /// <summary>启动指定命令。</summary>
    /// <param name="commandId">命令定义标识。</param>
    /// <param name="variablesInput">命令所需特殊变量的输入值。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>包含启动结果与通知信息的 <see cref="Result{T}"/>。</returns>
    public async Task<Result<ProcessCommand>> RunCommandAsync(Guid commandId, SpecialVariablesInput? variablesInput,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await InternalRunCommandAsync(commandId, variablesInput, cancellationToken);
        }
        catch (Exception e)
        {
#if DEBUG
            // 调试时保留非 Win32 异常以便定位问题
            if (e is not Win32Exception)
                throw;
#endif

            Logger.LogError(e, "An error occured when starting command");
            return Result<ProcessCommand>.Error(e, new SimpleNotification("An error occured when starting command",
                e.Message, null));
        }
    }


    private async Task<Result<ProcessCommand>> InternalRunCommandAsync(Guid commandId,
        SpecialVariablesInput? variablesInput,
        CancellationToken cancellationToken)
    {
        var command = await _commandService.GetCommandDefinitionAsync(commandId, cancellationToken: cancellationToken);

        if (command is null)
        {
            return Result<ProcessCommand>.Error(new SimpleNotification("Command not found",
                $"Command with id '{commandId}' not found"));
        }

        var errors = await InternalCanRunCommandAsync(commandId, variablesInput, cancellationToken);

        if (errors.Count > 0)
        {
            return Result<ProcessCommand>.Error(new SimpleNotification("Command cannot be started",
                $"Command '{command.CommandDisplayName}' cannot be started due to the following errors: {string.Join(", ", errors)}"));
        }

        var processCommand = _commandService.CreateCommand(command, variablesInput);

        processCommand.Start();


        return Result<ProcessCommand>.Success(processCommand, new SimpleNotification("Command started",
            $"Command '{command.CommandDisplayName}' started"));
    }

    /// <summary>获取引用了任一指定特殊变量的命令定义。</summary>
    /// <param name="specialVariable">要匹配的特殊变量名。</param>
    /// <returns>包含至少一个指定特殊变量的命令定义列表。</returns>
    public async Task<List<CommandDefinition>> GetCommandsThatContainSpecialVariablesAsync(
        params string[] specialVariable)
    {
        // 没有任何有效的已知特殊变量时直接返回空结果
        if (!specialVariable.Where(s => !s.IsNullOrEmpty()).Any(s => SpecialVariables.AllVariables.Contains(s)))
            return [];


        var commands = await _commandService.GetCommandDefinitionsAsync();

        return commands.Where(x => x.ExecutionOptions.HasAnySpecialVariables(specialVariable)).ToList();
    }

    // 通过 Win32 PathFindOnPath 在 PATH 环境变量中查找可执行文件
    private unsafe bool IsExeFoundInPath(CommandDefinition commandDefinition)
    {
        var index = 0;
        var charBuffer = new Span<char>(new char[500]);

        var command = commandDefinition.ExecutionOptions.Command;

        command = command.EndsWith(".exe") ? command : command + ".exe";

        foreach (var c in command.AsEnumerable().Append('\0'))
        {
            charBuffer[index] = c;
            index++;
        }

        if (!charBuffer.IsEmpty && charBuffer.LastIndexOf('\0') == -1)
            throw new ArgumentException("Required null terminator missing.");

        // 固定字符缓冲区以获得非托管指针，供 Win32 API 写入路径结果
        fixed (char* p = charBuffer)
        {
            var result = PInvoke.PathFindOnPath(new PWSTR(p));

            return result;
        }
    }

    /// <summary>获取属于指定命令定义的正在运行的进程。</summary>
    /// <param name="commandDefinitionId">命令定义标识。</param>
    /// <returns>匹配的正在运行的命令进程。</returns>
    public async Task<IEnumerable<ProcessCommand>> GetRunningCommandAsync(Guid commandDefinitionId)
    {
        return (await _commandService.GetRunningCommandsAsync().ConfigureAwait(false))
            .Where(x => x.CommandDefinitionId == commandDefinitionId)
            .ToArray();
    }
}