using GIMI_ModManager.Core.Contracts.Entities;

namespace GIMI_ModManager.WinUI.Services.ModHandling;

/// <summary>
/// Handle on a GameBanana mod-details window, so <see cref="ModDragAndDropService"/> can create one
/// without referencing <c>Views</c>.
/// </summary>
public interface IGbModPageWindow
{
    void BringToFront();
}

public interface IGbModPageWindowFactory
{
    IGbModPageWindow Create(Uri gameBananaUri, IModdableObject moddableObject, string windowKey);
}
