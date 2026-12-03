using CommunityToolkit.Mvvm.Input;
using JASM.ModManager.Core.Helpers;
using Microsoft.UI.Xaml.Media.Animation;

namespace JASM.ModManager.WinUI.ViewModels.CharacterGalleryViewModels;

public partial class CharacterGalleryViewModel
{
    /// <summary>
    /// 判断是否可以导航到指定对象：对象存在、未在导航或忙碌中，且尚未被选中。
    /// </summary>
    private bool CanNavigateToModObject(SelectableModdableObjectVm? selectableModdableObject)
    {
        return selectableModdableObject is not null && !IsNavigating && !IsBusy && !selectableModdableObject.IsSelected;
    }

    /// <summary>
    /// 导航到指定可改装对象的画廊页面。
    /// </summary>
    /// <param name="selectableModdableObject">目标对象列表项。</param>
    [RelayCommand(CanExecute = nameof(CanNavigateToModObject))]
    private Task NavigateToModObject(SelectableModdableObjectVm selectableModdableObject)
    {
        IsNavigating = true;

        // 先清除其它对象的选中状态，保证同时只有一个对象处于选中
        ModdableObjectVms.ForEach(m => m.IsSelected = false);
        selectableModdableObject.IsSelected = true;


        NavigationService.NavigateTo(typeof(CharacterGalleryViewModel).FullName!,
            selectableModdableObject.ModdableObject, transitionInfo: new SuppressNavigationTransitionInfo());

        IsNavigating = false;
        return Task.CompletedTask;
    }
}