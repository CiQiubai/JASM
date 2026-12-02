namespace GIMI_ModManager.Core.Contracts.Services;

/// <summary>
/// <see cref="ISkinManagerService.GetAllMods"/> 使用的过滤选项。
/// </summary>
public enum GetOptions
{
    /// <summary>返回全部模组。</summary>
    All,

    /// <summary>仅返回已启用的模组。</summary>
    Enabled,

    /// <summary>仅返回已禁用的模组。</summary>
    Disabled
}
