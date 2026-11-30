using GIMI_ModManager.Core.Contracts.Entities;
using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.WinUI.Models;
using GIMI_ModManager.WinUI.Models.Settings;
using GIMI_ModManager.WinUI.Services.AppManagement;
using GIMI_ModManager.WinUI.Services.ModHandling;
using Microsoft.UI.Xaml.Media;

namespace GIMI_ModManager.WinUI.Views;

/// <summary>
/// Composition of <see cref="ModInstallerPage"/> + <see cref="WindowEx"/> into the
/// <see cref="IModInstallerWindow"/> handle consumed by the service layer.
/// Lives in <c>Views</c> so that <c>Services</c> does not have to reference <c>Views</c>.
/// </summary>
public sealed class ModInstallerWindowFactory(
    IWindowManagerService windowManagerService,
    ILocalSettingsService localSettingsService)
    : IModInstallerWindowFactory
{
    public async Task<IModInstallerWindow> CreateAsync(ICharacterModList modList, DirectoryInfo modFolder,
        ICharacterSkin? inGameSkin, InstallOptions? options)
    {
        var modTitle = Guid.TryParse(modFolder.Name, out _)
            ? modFolder.EnumerateDirectories().FirstOrDefault()?.Name
            : modFolder.Name;

        modTitle ??= modFolder.Name;

        var modInstallerSettings =
            await localSettingsService.ReadOrCreateSettingAsync<ModInstallerSettings>(ModInstallerSettings.Key);

        var modInstallPage = new ModInstallerPage(modList, modFolder, inGameSkin, options);
        var modInstallWindow = new WindowEx
        {
            SystemBackdrop = new MicaBackdrop(),
            Title = $"Mod Installer Helper: {modTitle}",
            Content = modInstallPage,
            Width = 1200,
            Height = 750,
            MinHeight = 415,
            MinWidth = 1024,
            IsAlwaysOnTop = modInstallerSettings.ModInstallerWindowOnTop
        };
        windowManagerService.CreateWindow(modInstallWindow, modList);

        return new ModInstallerWindowHandle(modInstallPage, modInstallWindow);
    }

    private sealed class ModInstallerWindowHandle : IModInstallerWindow
    {
        private readonly WindowEx _window;

        public event EventHandler<CloseRequestedArgs>? CloseRequested;
        public event EventHandler? Closed;

        public ModInstallerWindowHandle(ModInstallerPage page, WindowEx window)
        {
            _window = window;

            page.CloseRequested += (_, e) =>
            {
                CloseRequested?.Invoke(this, e);
                Close();
            };

            _window.Closed += (_, _) => Closed?.Invoke(this, EventArgs.Empty);
        }

        public void Close() => _window.Close();
    }
}
