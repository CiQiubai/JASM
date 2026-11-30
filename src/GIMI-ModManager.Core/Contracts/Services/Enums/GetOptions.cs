namespace GIMI_ModManager.Core.Contracts.Services;

/// <summary>
/// Filter applied by <see cref="ISkinManagerService.GetAllMods"/>.
/// </summary>
public enum GetOptions
{
    All,
    Enabled,
    Disabled
}
