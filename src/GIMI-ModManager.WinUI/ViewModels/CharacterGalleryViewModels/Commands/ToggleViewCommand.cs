using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.WinUI.Models.Settings;
using GIMI_ModManager.WinUI.Services;

namespace GIMI_ModManager.WinUI.ViewModels.CharacterGalleryViewModels;

public partial class CharacterGalleryViewModel
{
    private bool CanToggleView()
    {
        return !IsNavigating && !IsBusy;
    }

    [RelayCommand(CanExecute = nameof(CanToggleView))]
    private async Task ToggleView()
    {
        var settings =
            await LocalSettingsService
                .ReadOrCreateSettingAsync<CharacterDetailsSettings>(CharacterDetailsSettings.Key, SettingScope.App);

        settings.GalleryView = !settings.GalleryView;

        await LocalSettingsService.SaveSettingAsync(CharacterDetailsSettings.Key, settings, SettingScope.App);

        NavigationService.NavigateToCharacterDetails(_moddableObject!.InternalName);
        NavigationService.ClearBackStack(1);
    }
}