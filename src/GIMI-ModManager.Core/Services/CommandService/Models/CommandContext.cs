namespace GIMI_ModManager.Core.Services.CommandService.Models;

/// <summary>
/// 单次命令执行上下文，记录运行标识、时间戳及本次执行使用的特殊变量。
/// </summary>
public sealed class CommandContext
{
    /// <summary>本次运行的唯一标识。</summary>
    public Guid RunId { get; } = Guid.NewGuid();

    /// <summary>上下文创建时间。</summary>
    public DateTime CreateTime { get; } = DateTime.Now;

    /// <summary>命令开始执行的时间，尚未开始时为 <c>null</c>。</summary>
    public DateTime? StartTime { get; internal set; }

    /// <summary>命令结束执行的时间，尚未结束时为 <c>null</c>。</summary>
    public DateTime? EndTime { get; internal set; }

    /// <summary>本次执行使用的特殊变量输入。</summary>
    public SpecialVariablesInput? SpecialVariables { get; init; }
}