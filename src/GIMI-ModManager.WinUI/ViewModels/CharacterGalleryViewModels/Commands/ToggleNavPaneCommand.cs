using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.WinUI.Models.Settings;

namespace GIMI_ModManager.WinUI.ViewModels.CharacterGalleryViewModels;

public partial class CharacterGalleryViewModel
{
    [ObservableProperty]
    public partial bool IsNavPaneVisible { get; set; }

    private bool CanToggleNavPane()
    {
        return !IsNavigating && !IsBusy;
    }

    [RelayCommand(CanExecute = nameof(CanToggleNavPane))]
    private async Task ToggleNavPane()
    {
        var settings = await LocalSettingsService
            .ReadOrCreateSettingAsync<CharacterGallerySettings>(CharacterGallerySettings.Key);

        settings.IsNavPaneOpen = !IsNavPaneVisible;

        await LocalSettingsService.SaveSettingAsync(CharacterGallerySettings.Key, settings);

        IsNavPaneVisible = settings.IsNavPaneOpen;
    }
}