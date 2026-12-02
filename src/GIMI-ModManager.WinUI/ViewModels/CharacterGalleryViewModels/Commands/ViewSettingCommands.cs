using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.WinUI.Models.Settings;

namespace GIMI_ModManager.WinUI.ViewModels.CharacterGalleryViewModels;

public partial class CharacterGalleryViewModel
{
    /// <summary>
    /// 判断当前是否允许切换单选模式：导航中或忙碌时禁用。
    /// </summary>
    private bool CanToggleSingleSelection()
    {
        return !IsNavigating && !IsBusy;
    }

    /// <summary>
    /// 切换画廊的单选模式，并将结果持久化到本地设置。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanToggleSingleSelection))]
    private async Task ToggleSingleSelection()
    {
        var settings = await LocalSettingsService
            .ReadOrCreateSettingAsync<CharacterGallerySettings>(CharacterGallerySettings.Key);

        settings.IsSingleSelection = !settings.IsSingleSelection;

        await LocalSettingsService.SaveSettingAsync(CharacterGallerySettings.Key, settings);

        IsSingleSelection = settings.IsSingleSelection;
    }

    /// <summary>
    /// 判断当前是否允许调整网格项尺寸：导航中或忙碌时禁用。
    /// </summary>
    private bool CanSetHeightWidth(SetHeightWidth _)
    {
        return !IsNavigating && !IsBusy;
    }

    /// <summary>
    /// 设置画廊网格项的高度与宽度，并持久化到本地设置。
    /// </summary>
    /// <param name="setHeightWidth">包含目标宽度与高度的参数。</param>
    [RelayCommand(CanExecute = nameof(CanSetHeightWidth))]
    private async Task SetHeightWidth(SetHeightWidth setHeightWidth)
    {
        var settings = await LocalSettingsService
            .ReadOrCreateSettingAsync<CharacterGallerySettings>(CharacterGallerySettings.Key);

        settings.ItemHeight = setHeightWidth.Height;
        settings.ItemDesiredWidth = setHeightWidth.Width;

        await LocalSettingsService.SaveSettingAsync(CharacterGallerySettings.Key, settings);


        GridItemHeight = settings.ItemHeight;
        GridItemWidth = settings.ItemDesiredWidth;
    }
}

/// <summary>
/// 设置网格项尺寸时使用的参数对象。
/// </summary>
public class SetHeightWidth
{
    /// <summary>
    /// 初始化尺寸参数。
    /// </summary>
    /// <param name="width">目标宽度。</param>
    /// <param name="height">目标高度。</param>
    public SetHeightWidth(int width, int height)
    {
        Width = width;
        Height = height;
    }

    /// <summary>
    /// 获取或设置目标高度。
    /// </summary>
    public int Height { get; set; }

    /// <summary>
    /// 获取或设置目标宽度。
    /// </summary>
    public int Width { get; set; }
}