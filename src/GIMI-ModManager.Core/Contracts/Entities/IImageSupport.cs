namespace GIMI_ModManager.Core.Contracts.Entities;

/// <summary>
/// 表示该对象支持关联一张图片（如模组预览图）。
/// </summary>
public interface IImageSupport
{
    /// <summary>
    /// 关联图片的地址；没有可用图片时为 <c>null</c>。
    /// </summary>
    public Uri? ImageUri { get; internal set; }
}
