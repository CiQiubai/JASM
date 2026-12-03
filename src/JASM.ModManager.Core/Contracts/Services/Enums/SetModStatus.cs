namespace JASM.ModManager.Core.Contracts.Services;

/// <summary>
/// 导出时对每个模组应用的启用状态。
/// </summary>
public enum SetModStatus
{
    /// <summary>保持模组当前状态。</summary>
    KeepCurrent,

    /// <summary>启用所有导出的模组。</summary>
    EnableAllMods,

    /// <summary>禁用所有导出的模组。</summary>
    DisableAllMods
}
