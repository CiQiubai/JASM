using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.WinUI.Models.Settings;
using GIMI_ModManager.WinUI.Services;

namespace GIMI_ModManager.WinUI.ViewModels.CharacterGalleryViewModels;

public partial class CharacterGalleryViewModel
{
    /// <summary>
    /// 判断当前是否允许切换视图：导航中或忙碌时禁用。
    /// </summary>
    private bool CanToggleView()
    {
        return !IsNavigating && !IsBusy;
    }

    /// <summary>
    /// 在画廊视图与详情视图之间切换，保存设置后重新导航到当前对象的详情页。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanToggleView))]
    private async Task ToggleView()
    {
        var settings =
            await LocalSettingsService
                .ReadOrCreateSettingAsync<CharacterDetailsSettings>(CharacterDetailsSettings.Key, SettingScope.App);

        settings.GalleryView = !settings.GalleryView;

        await LocalSettingsService.SaveSettingAsync(CharacterDetailsSettings.Key, settings, SettingScope.App);

        NavigationService.NavigateToCharacterDetails(_moddableObject!.InternalName);
        // 清除刚加入的导航记录，避免回退栈中残留旧视图
        NavigationService.ClearBackStack(1);
    }
}