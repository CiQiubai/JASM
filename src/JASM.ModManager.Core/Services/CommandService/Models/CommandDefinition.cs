using JASM.ModManager.Core.Services.CommandService.JsonModels;

namespace JASM.ModManager.Core.Services.CommandService.Models;

/// <summary>
/// 命令定义：描述一条可执行命令的显示名、执行选项及用途标记。
/// </summary>
public sealed class CommandDefinition
{
    /// <summary>命令唯一标识。</summary>
    public Guid Id { get; private set; } = Guid.NewGuid();

    /// <summary>命令创建时间。</summary>
    public DateTime CreateTime { get; private init; } = DateTime.Now;

    /// <summary>命令的显示名称。</summary>
    public required string CommandDisplayName { get; init; }

    // 若为 true，则应用关闭时会终止该进程
    /// <summary>主应用退出时是否终止该进程。</summary>
    public required bool KillOnMainAppExit { get; init; }

    /// <summary>命令的执行选项。</summary>
    public required CommandExecutionOptions ExecutionOptions { get; init; }

    /// <summary>是否为启动游戏的命令。</summary>
    public bool IsGameStartCommand { get; internal set; }

    /// <summary>是否为启动模型导入器的命令。</summary>
    public bool IsModelImporterCommand { get; internal set; }

    /// <summary>
    /// 返回替换完所有特殊变量后的完整命令与工作目录。
    /// </summary>
    /// <param name="specialVariablesInput">特殊变量取值来源，可为 <c>null</c>。</param>
    /// <returns>完整命令字符串及替换后的工作目录。</returns>
    public (string FullCommand, string? WorkingDirectory) GetFullCommand(
        SpecialVariablesInput? specialVariablesInput)
    {
        var fullCommand = SpecialVariables.ReplaceVariables(
            ExecutionOptions.Command + " " + ExecutionOptions.Arguments,
            specialVariablesInput);

        var workingDirectory = SpecialVariables.ReplaceVariables(ExecutionOptions.WorkingDirectory,
            specialVariablesInput);

        return (fullCommand, workingDirectory);
    }

    // 更新命令标识，供加载或复制时使用。
    internal void UpdateId(Guid newId) => Id = newId;


    /// <summary>
    /// 从 JSON 模型还原命令定义。
    /// </summary>
    internal static CommandDefinition FromJson(JsonCommandDefinition jsonCommandDefinition,
        bool isGameStartCommand = false, bool isModelImporterCommand = false)
    {
        return new CommandDefinition()
        {
            Id = jsonCommandDefinition.Id,
            CreateTime = jsonCommandDefinition.CreateTime,
            CommandDisplayName = jsonCommandDefinition.DisplayName,
            KillOnMainAppExit = jsonCommandDefinition.KillOnMainAppExit,
            IsGameStartCommand = isGameStartCommand,
            IsModelImporterCommand = isModelImporterCommand,
            ExecutionOptions = new CommandExecutionOptions()
            {
                Command = jsonCommandDefinition.Command,
                WorkingDirectory = jsonCommandDefinition.WorkingDirectory,
                UseShellExecute = jsonCommandDefinition.UseShellExecute,
                Arguments = jsonCommandDefinition.Arguments,
                CreateWindow = jsonCommandDefinition.CreateWindow,
                RunAsAdmin = jsonCommandDefinition.RunAsAdmin
            }
        };
    }

    /// <summary>
    /// 转换为可序列化的 JSON 模型。
    /// </summary>
    internal JsonCommandDefinition ToJson()
    {
        return new JsonCommandDefinition
        {
            Id = Id,
            CreateTime = CreateTime,
            DisplayName = CommandDisplayName,
            Command = ExecutionOptions.Command,
            Arguments = ExecutionOptions.Arguments,
            WorkingDirectory = ExecutionOptions.WorkingDirectory,
            UseShellExecute = ExecutionOptions.UseShellExecute,
            CreateWindow = ExecutionOptions.CreateWindow,
            RunAsAdmin = ExecutionOptions.RunAsAdmin,
            KillOnMainAppExit = KillOnMainAppExit
        };
    }
}