namespace GIMI_ModManager.Core.Contracts.Entities;

/// <summary>
/// Has image support
/// </summary>
public interface IImageSupport
{
    /// <summary>
    /// This is null if no image is available
    /// </summary>
    public Uri? ImageUri { get; internal set; }
}
