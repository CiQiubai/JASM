using GIMI_ModManager.Core.Contracts.Entities;
using GIMI_ModManager.WinUI.Services.AppManagement;
using GIMI_ModManager.WinUI.Services.ModHandling;

namespace GIMI_ModManager.WinUI.Views;

/// <summary>
/// Composition of <see cref="GbModPageWindow"/> + window-manager registration into the
/// <see cref="IGbModPageWindow"/> handle consumed by the service layer.
/// Lives in <c>Views</c> so that <c>Services</c> does not have to reference <c>Views</c>.
/// </summary>
public sealed class GbModPageWindowFactory(IWindowManagerService windowManagerService) : IGbModPageWindowFactory
{
    public IGbModPageWindow Create(Uri gameBananaUri, IModdableObject moddableObject, string windowKey)
    {
        var window = new GbModPageWindow(gameBananaUri, moddableObject);
        windowManagerService.CreateWindow(window, identifier: windowKey);
        return new Handle(window);
    }

    private sealed class Handle(GbModPageWindow window) : IGbModPageWindow
    {
        public void BringToFront() => window.BringToFront();
    }
}
