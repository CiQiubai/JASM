using JASM.ModManager.Core.Services.CommandService.JsonModels;
using JASM.ModManager.Core.Services.CommandService.Models;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using static JASM.ModManager.Core.Services.CommandService.RunningCommandChangedEventArgs;

namespace JASM.ModManager.Core.Services.CommandService;

/// <summary>
/// 命令服务：负责命令定义的持久化（commands.json）以及运行时进程的创建、跟踪与清理。
/// </summary>
public sealed class CommandService
{
    private readonly ILogger<CommandService> _logger;

    /// <summary>
    /// 创建命令服务实例。
    /// </summary>
    /// <param name="logger">日志记录器。</param>
    public CommandService(ILogger<CommandService> logger)
    {
        _logger = logger;
    }

    private List<CommandDefinition> _commands = new();

    private readonly ConcurrentDictionary<Guid, ProcessCommand> _runningCommands = [];

    private string _jsonCommandFilePath = "";

    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true
    };

    /// <summary>是否已完成初始化。</summary>
    public bool IsInitialized { get; private set; }

    /// <summary>运行中的命令集合发生变化时触发（新增或移除）。</summary>
    public event EventHandler<RunningCommandChangedEventArgs>? RunningCommandsChanged;

    /// <summary>
    /// 初始化服务：确保数据目录与命令配置文件存在，并加载其中的命令定义。
    /// </summary>
    /// <param name="appDataDirectoryPath">存放 commands.json 的应用数据目录。</param>
    public async Task InitializeAsync(string appDataDirectoryPath)
    {
        if (IsInitialized)
            return;

        if (!Directory.Exists(appDataDirectoryPath))
            Directory.CreateDirectory(appDataDirectoryPath);

        _jsonCommandFilePath = Path.Combine(appDataDirectoryPath, "commands.json");

        if (File.Exists(_jsonCommandFilePath))
        {
            try
            {
                var json = await File.ReadAllTextAsync(_jsonCommandFilePath).ConfigureAwait(false);
                var jsonCommands = JsonSerializer.Deserialize<JsonCommandRoot>(json) ?? new JsonCommandRoot();

                _commands = jsonCommands.Commands.Select(j => CommandDefinition.FromJson(j)).ToList();
                if (jsonCommands.StartGameCommand is not null)
                    _commands.Add(CommandDefinition.FromJson(jsonCommands.StartGameCommand, isGameStartCommand: true));

                if (jsonCommands.StartGameModelImporter is not null)
                    _commands.Add(CommandDefinition.FromJson(jsonCommands.StartGameModelImporter,
                        isModelImporterCommand: true));
            }
            catch (Exception e)
            {
                // 配置文件损坏：先备份为 .invalid，再写入一个全新的空配置，避免服务无法启动。
                _logger.LogError(e, "Failed to read command root json. Creating new one");
                File.Move(_jsonCommandFilePath, _jsonCommandFilePath + ".invalid", overwrite: true);
                await File.WriteAllTextAsync(_jsonCommandFilePath,
                        JsonSerializer.Serialize(new JsonCommandRoot(), _jsonOptions))
                    .ConfigureAwait(false);
            }
        }
        else
        {
            _logger.LogInformation("No command root json found, creating new one");
            await File.WriteAllTextAsync(_jsonCommandFilePath,
                    JsonSerializer.Serialize(new JsonCommandRoot(), _jsonOptions))
                .ConfigureAwait(false);
        }


        Debug.Assert(File.Exists(_jsonCommandFilePath));

        IsInitialized = true;
    }


    // 根据选项构建底层进程对象，并挂接运行状态跟踪事件。
    private ProcessCommand InternalCreateCommand(InternalCreateCommandOptions options)
    {
        var commandContext = new CommandContext
        {
            SpecialVariables = options.SpecialVariablesInput
        };

        // 锁定执行选项，防止命令启动后仍被修改。
        options.ExecutionOptions.IsReadOnly = true;

        var startInfo = new ProcessStartInfo
        {
            FileName = SpecialVariables.ReplaceVariables(options.ExecutionOptions.Command,
                options.SpecialVariablesInput),
            Arguments = SpecialVariables.ReplaceVariables(options.ExecutionOptions.Arguments,
                options.SpecialVariablesInput),
            WorkingDirectory = SpecialVariables.ReplaceVariables(options.ExecutionOptions.WorkingDirectory,
                options.SpecialVariablesInput),
            UseShellExecute = options.ExecutionOptions.UseShellExecute,
            CreateNoWindow = !options.ExecutionOptions.CreateWindow,
            Verb = options.ExecutionOptions.RunAsAdmin ? "runas" : null
        };

        var process = new Process
        {
            StartInfo = startInfo,
            EnableRaisingEvents = true
        };


        if (options.ExecutionOptions.CanRedirectInputOutput())
        {
            process.StartInfo.RedirectStandardOutput = true;
            process.StartInfo.RedirectStandardError = true;
            process.StartInfo.RedirectStandardInput = true;
        }

        var command = new ProcessCommand(process, options, commandContext);

        command.Started += (_, _) =>
        {
            _runningCommands.TryAdd(commandContext.RunId, command);
            RunningCommandsChanged?.Invoke(this,
                new RunningCommandChangedEventArgs(CommandChangeType.Added, command));
        };
        command.Exited += (_, _) =>
        {
            var removed = _runningCommands.TryRemove(commandContext.RunId, out _);
            if (removed)
                RunningCommandsChanged?.Invoke(this,
                    new RunningCommandChangedEventArgs(CommandChangeType.Removed, command));
        };

        return command;
    }

    /// <summary>
    /// 根据命令定义创建一个可执行命令对象（尚未启动）。
    /// </summary>
    /// <param name="definition">命令定义。</param>
    /// <param name="specialVariables">可选的本次执行特殊变量；提供后会被锁定为只读。</param>
    public ProcessCommand CreateCommand(CommandDefinition definition, SpecialVariablesInput? specialVariables = null)
    {
        if (specialVariables is not null)
            specialVariables.IsReadOnly = true;

        return InternalCreateCommand(new InternalCreateCommandOptions
        {
            DisplayName = definition.CommandDisplayName,
            CommandDefinitionId = definition.Id,
            KillOnMainAppExit = definition.KillOnMainAppExit,
            SpecialVariablesInput = specialVariables,
            ExecutionOptions = definition.ExecutionOptions.Clone()
        });
    }

    /// <summary>
    /// 新增命令定义并持久化。
    /// </summary>
    /// <param name="commandDefinition">要保存的命令定义。</param>
    public Task SaveCommandDefinitionAsync(CommandDefinition commandDefinition)
    {
        commandDefinition.ExecutionOptions.IsReadOnly = true;
        _commands.Add(commandDefinition);

        return SaveCommandsAsync();
    }

    /// <summary>
    /// 将指定命令标记为启动游戏或启动模型导入器的特殊命令（两者互斥，会清除原有标记）。
    /// </summary>
    /// <param name="commandDefinitionId">目标命令定义标识。</param>
    /// <param name="gameStart">是否设为启动游戏命令。</param>
    /// <param name="modelImporterStart">是否设为启动模型导入器命令。</param>
    /// <exception cref="InvalidOperationException">命令不存在。</exception>
    public Task SetSpecialCommands(Guid commandDefinitionId, bool gameStart, bool modelImporterStart)
    {
        if (gameStart)
        {
            var existingGameStartCommand = _commands.FirstOrDefault(c => c.IsGameStartCommand);
            if (existingGameStartCommand is not null)
                existingGameStartCommand.IsGameStartCommand = false;

            var command = _commands.FirstOrDefault(c => c.Id == commandDefinitionId);
            if (command is null)
                throw new InvalidOperationException("Command does not exist");
            command.IsGameStartCommand = true;
        }

        if (modelImporterStart)
        {
            var existingModelImporterCommand = _commands.FirstOrDefault(c => c.IsModelImporterCommand);
            if (existingModelImporterCommand is not null)
                existingModelImporterCommand.IsModelImporterCommand = false;

            var command = _commands.FirstOrDefault(c => c.Id == commandDefinitionId);
            if (command is null)
                throw new InvalidOperationException("Command does not exist");
            command.IsModelImporterCommand = true;
        }

        return SaveCommandsAsync();
    }


    /// <summary>
    /// 删除指定命令定义并持久化；命令不存在时直接返回。
    /// </summary>
    /// <param name="commandId">要删除的命令定义标识。</param>
    public Task DeleteCommandDefinitionAsync(Guid commandId)
    {
        var command = _commands.FirstOrDefault(c => c.Id == commandId);

        if (command is null)
            return Task.CompletedTask;

        _commands.Remove(command);

        return SaveCommandsAsync();
    }

    /// <summary>
    /// 更新已有命令定义，保留原有的特殊命令标记。
    /// 若保存失败则回滚到旧定义并重新持久化。
    /// </summary>
    /// <param name="existingCommandId">被替换的命令定义标识。</param>
    /// <param name="newCommandDefinition">新的命令定义。</param>
    /// <returns>更新后的命令定义。</returns>
    /// <exception cref="InvalidOperationException">命令不存在，或更新失败。</exception>
    public async Task<CommandDefinition> UpdateCommandDefinitionAsync(Guid existingCommandId,
        CommandDefinition newCommandDefinition)
    {
        var existingCommand = _commands.FirstOrDefault(c => c.Id == existingCommandId);

        if (existingCommand is null)
            throw new InvalidOperationException("Command does not exist");

        newCommandDefinition.ExecutionOptions.IsReadOnly = true;
        newCommandDefinition.UpdateId(newCommandDefinition.Id);

        newCommandDefinition.IsGameStartCommand = existingCommand.IsGameStartCommand;
        newCommandDefinition.IsModelImporterCommand = existingCommand.IsModelImporterCommand;

        _commands.Remove(existingCommand);
        _commands.Add(newCommandDefinition);

        try
        {
            await SaveCommandsAsync().ConfigureAwait(false);
            return newCommandDefinition;
        }
        catch (Exception e)
        {
            // 保存新定义失败：把内存中的列表恢复为旧定义，再尝试持久化回滚结果。
            _logger.LogError(e, "Failed to update command, reverting...");
            _commands.Remove(newCommandDefinition);
            _commands.Add(existingCommand);
        }

        try
        {
            await SaveCommandsAsync().ConfigureAwait(false);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to revert command update");
            throw;
        }

        throw new InvalidOperationException("Failed to update command ");
    }

    /// <summary>
    /// 获取全部命令定义的快照。
    /// </summary>
    public Task<IReadOnlyList<CommandDefinition>> GetCommandDefinitionsAsync(
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IReadOnlyList<CommandDefinition>>(_commands.ToList());
    }

    /// <summary>
    /// 按标识获取单个命令定义；不存在时返回 <c>null</c>。
    /// </summary>
    public Task<CommandDefinition?> GetCommandDefinitionAsync(Guid commandId,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_commands.FirstOrDefault(c => c.Id == commandId));
    }

    /// <summary>
    /// 获取当前正在运行的命令集合。
    /// </summary>
    public Task<IReadOnlyList<ProcessCommand>> GetRunningCommandsAsync()
    {
        return Task.FromResult<IReadOnlyList<ProcessCommand>>(_runningCommands.Values.ToList());
    }


    // 将内存中的命令列表写回 JSON 文件，并把启动游戏/模型导入器命令单独归位。
    private async Task SaveCommandsAsync()
    {
        var jsonRoot = new JsonCommandRoot
        {
            Commands = _commands
                .Where(c => c is { IsGameStartCommand: false, IsModelImporterCommand: false })
                .Select(c => c.ToJson())
                .ToArray()
        };

        var gameStartCommand = _commands.FirstOrDefault(c => c.IsGameStartCommand);
        if (gameStartCommand is not null)
            jsonRoot.StartGameCommand = gameStartCommand.ToJson();

        var modelImporterCommand = _commands.FirstOrDefault(c => c.IsModelImporterCommand);
        if (modelImporterCommand is not null)
            jsonRoot.StartGameModelImporter = modelImporterCommand.ToJson();


        await File.WriteAllTextAsync(_jsonCommandFilePath, JsonSerializer.Serialize(jsonRoot, _jsonOptions))
                .ConfigureAwait(false);
    }


    /// <summary>
    /// 应用退出时清理：终止所有标记了“主应用退出即终止”的运行中命令（不等待完成）。
    /// </summary>
    public void Cleanup()
    {
        var runningCommands = _runningCommands.Values.ToArray();

        foreach (var command in runningCommands)
        {
            if (command is { IsRunning: true, InternalCreateOptions.KillOnMainAppExit: true })
                _ = command.KillAsync();
        }
    }
}

/// <summary>
/// 运行中命令集合发生变化时携带的事件参数。
/// </summary>
public class RunningCommandChangedEventArgs(
    CommandChangeType commandChangeType,
    ProcessCommand command)
    : EventArgs
{
    /// <summary>变化类型（新增或移除）。</summary>
    public CommandChangeType ChangeType { get; } = commandChangeType;

    /// <summary>发生变化的命令。</summary>
    public ProcessCommand Command { get; } = command;

    /// <summary>命令集合的变化类型。</summary>
    public enum CommandChangeType
    {
        /// <summary>命令被加入运行集合。</summary>
        Added,

        /// <summary>命令从运行集合中移除。</summary>
        Removed
    }
}

/// <summary>
/// 创建命令时使用的内部选项集合。
/// </summary>
internal class InternalCreateCommandOptions
{
    /// <summary>对应的命令定义标识。</summary>
    public required Guid CommandDefinitionId { get; init; }

    /// <summary>本次执行使用的特殊变量输入。</summary>
    public required SpecialVariablesInput? SpecialVariablesInput { get; init; }

    private readonly string? _displayName;

    /// <summary>
    /// 命令显示名称；未显式指定时由替换变量后的命令与参数拼成。
    /// </summary>
    public string DisplayName
    {
        get =>
            _displayName ??
            SpecialVariables.ReplaceVariables(ExecutionOptions.Command + " " + ExecutionOptions.Arguments,
                SpecialVariablesInput ?? new SpecialVariablesInput());

        init => _displayName = value;
    }


    /// <summary>主应用退出时是否终止该命令进程。</summary>
    public bool KillOnMainAppExit { get; init; }

    /// <summary>命令的执行选项。</summary>
    public required CommandExecutionOptions ExecutionOptions { get; set; }
}