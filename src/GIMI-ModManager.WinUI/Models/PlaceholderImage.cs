using GIMI_ModManager.Core.Services;

namespace GIMI_ModManager.WinUI.Models;

/// <summary>
/// The "no image" placeholder shared by models, view models and <see cref="Services.ImageHandlerService"/>.
/// It lives in <c>Models</c> so that <c>Models</c> does not have to reference <c>Services</c> just to
/// render a fallback image.
/// </summary>
public static class PlaceholderImage
{
    public static Uri Uri { get; } =
        new(Path.Combine(AppPathProvider.Default.AssetsDirectory, "ModPanePlaceholder.webp"));
}
