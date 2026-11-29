using GIMI_ModManager.WinUI.ViewModels.CharacterManagerViewModels;
using Microsoft.UI.Xaml.Controls;

namespace GIMI_ModManager.WinUI.Views.CharacterManager;

public sealed partial class CreateCharacterPage : Page
{
    [Inject]
    public partial CreateCharacterViewModel ViewModel { get; }

    public CreateCharacterPage()
    {
        this.InitializeComponent();
    }
}