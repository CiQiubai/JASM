using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.WinUI.Views;

namespace GIMI_ModManager.WinUI.ViewModels.CharacterGalleryViewModels;

public partial class CharacterGalleryViewModel
{
    [RelayCommand]
    private void GoBackToGrid()
    {
        var gridLastStack = NavigationService.GetBackStackItems().LastOrDefault();

        if (gridLastStack is not null && gridLastStack.SourcePageType == typeof(CharactersPage))
        {
            NavigationService.GoBack();
            return;
        }

        NavigationService.NavigateTo(typeof(CharactersViewModel).FullName!, _category);
    }
}