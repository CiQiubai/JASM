namespace JASM.ModManager.Core.Contracts.Results;

/// <summary>
/// <see cref="Services.ISkinManagerService.ExportMods"/> 执行过程中抛出的进度报告。
/// </summary>
public sealed class ExportProgress : EventArgs
{
    /// <summary>
    /// 创建进度报告。
    /// </summary>
    /// <param name="progress">完成百分比（0-100），会被四舍五入取整。</param>
    /// <param name="modName">当前处理的模组名；无具体模组时为 <c>null</c>。</param>
    /// <param name="operation">当前正在执行的操作描述。</param>
    public ExportProgress(double progress, string? modName, string operation)
    {
        Progress = (int)Math.Round(progress);
        ModName = modName;
        Operation = operation;
    }

    /// <summary>
    /// 完成百分比（0-100）。
    /// </summary>
    public int Progress { get; }

    /// <summary>
    /// 当前处理的模组名。
    /// </summary>
    public string? ModName { get; }

    /// <summary>
    /// 当前正在执行的操作描述。
    /// </summary>
    public string Operation { get; }
}
