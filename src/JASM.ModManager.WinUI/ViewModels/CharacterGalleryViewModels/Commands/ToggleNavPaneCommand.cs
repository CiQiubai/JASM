using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JASM.ModManager.WinUI.Models.Settings;

namespace JASM.ModManager.WinUI.ViewModels.CharacterGalleryViewModels;

public partial class CharacterGalleryViewModel
{
    /// <summary>
    /// 获取或设置导航窗格是否可见。
    /// </summary>
    [ObservableProperty]
    public partial bool IsNavPaneVisible { get; set; }

    /// <summary>
    /// 判断当前是否允许切换导航窗格：导航中或忙碌时禁用。
    /// </summary>
    private bool CanToggleNavPane()
    {
        return !IsNavigating && !IsBusy;
    }

    /// <summary>
    /// 切换导航窗格显隐状态，并将结果持久化到本地设置。
    /// </summary>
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