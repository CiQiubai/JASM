using JASM.ModManager.Core.Services;

namespace JASM.ModManager.WinUI.Models;

/// <summary>
/// 由模型、视图模型与 <see cref="Services.ImageHandlerService"/> 共用的"无图片"占位图。
/// 它位于 <c>Models</c> 中，使得 <c>Models</c> 无需仅为渲染回退图片而引用 <c>Services</c>。
/// </summary>
public static class PlaceholderImage
{
    /// <summary>
    /// 占位图的绝对地址（位于应用资源目录下的 ModPanePlaceholder.webp）。
    /// </summary>
    public static Uri Uri { get; } =
        new(Path.Combine(AppPathProvider.Default.AssetsDirectory, "ModPanePlaceholder.webp"));
}
