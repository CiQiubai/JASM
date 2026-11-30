namespace GIMI_ModManager.Core.Contracts.Results;

/// <summary>
/// Progress report raised while <see cref="Services.ISkinManagerService.ExportMods"/> runs.
/// </summary>
public sealed class ExportProgress : EventArgs
{
    public ExportProgress(double progress, string? modName, string operation)
    {
        Progress = (int)Math.Round(progress);
        ModName = modName;
        Operation = operation;
    }

    public int Progress { get; }
    public string? ModName { get; }
    public string Operation { get; }
}
