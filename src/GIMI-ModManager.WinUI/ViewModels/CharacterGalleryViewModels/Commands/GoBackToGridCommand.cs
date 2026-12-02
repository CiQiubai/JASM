using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.WinUI.Views;

namespace GIMI_ModManager.WinUI.ViewModels.CharacterGalleryViewModels;

public partial class CharacterGalleryViewModel
{
    /// <summary>
    /// 返回角色网格页面。若导航回退栈顶部已是角色页则直接回退，否则重新导航到角色列表。
    /// </summary>
    [RelayCommand]
    private void GoBackToGrid()
    {
        var gridLastStack = NavigationService.GetBackStackItems().LastOrDefault();

        // 若上一页正是角色网格页，直接回退以保留原有导航历史
        if (gridLastStack is not null && gridLastStack.SourcePageType == typeof(CharactersPage))
        {
            NavigationService.GoBack();
            return;
        }

        // 否则重新导航到角色列表，并带上当前分类作为参数
        NavigationService.NavigateTo(typeof(CharactersViewModel).FullName!, _category);
    }
}