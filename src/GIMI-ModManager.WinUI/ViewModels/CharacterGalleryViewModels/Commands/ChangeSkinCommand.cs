using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.Core.Helpers;
using GIMI_ModManager.WinUI.Models.CustomControlTemplates;

namespace GIMI_ModManager.WinUI.ViewModels.CharacterGalleryViewModels;

public partial class CharacterGalleryViewModel
{
    /// <summary>
    /// 判断是否可以切换皮肤：需为角色对象、已有皮肤列表、已选中皮肤且未在导航或忙碌中。
    /// </summary>
    private bool CanChangeSkin()
    {
        return !IsNavigating && !IsBusy && CharacterSkins.Count > 0 && _selectedSkin != null &&
               _moddableObject is ICharacter;
    }

    /// <summary>
    /// 将当前角色切换到指定皮肤，并重新加载该皮肤的模组列表。
    /// </summary>
    /// <param name="characterSkin">要切换到的皮肤模板。</param>
    [RelayCommand(CanExecute = nameof(CanChangeSkin))]
    private async Task ChangeSkin(SelectCharacterTemplate characterSkin)
    {
        var character = (ICharacter)_moddableObject!;
        var selectedSkin = character.Skins.FirstOrDefault(sk => sk.InternalNameEquals(characterSkin.InternalName));

        // 未找到匹配的皮肤时不做任何处理
        if (selectedSkin is null)
            return;

        _selectedSkin = selectedSkin;
        characterSkin.IsSelected = true;
        // 保证其它皮肤项的选中状态被清除
        CharacterSkins.Where(c => !selectedSkin.InternalNameEquals(c.InternalName)).ForEach(c => c.IsSelected = false);

        OnPropertyChanged(nameof(ModdableObjectImagePath));
        OnPropertyChanged(nameof(ModdableObjectName));

        await ReloadModsAsync();
    }
}