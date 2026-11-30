using GIMI_ModManager.Core.Contracts.Entities;
using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.WinUI.Models;

namespace GIMI_ModManager.WinUI.Services.ModHandling;

/// <summary>
/// Handle on the modal mod-installer window. Exists so that <see cref="ModInstallerService"/> and
/// <see cref="InstallMonitor"/> can drive the window without referencing <c>Views</c>.
/// </summary>
public interface IModInstallerWindow
{
    /// <summary>Raised when the hosted page asks to be closed, before the window is actually closed.</summary>
    event EventHandler<CloseRequestedArgs>? CloseRequested;

    /// <summary>Raised when the window has been closed, for any reason.</summary>
    event EventHandler? Closed;

    void Close();
}

public interface IModInstallerWindowFactory
{
    Task<IModInstallerWindow> CreateAsync(ICharacterModList modList, DirectoryInfo modFolder,
        ICharacterSkin? inGameSkin, InstallOptions? options);
}
