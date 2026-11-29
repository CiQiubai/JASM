using GIMI_ModManager.WinUI.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace GIMI_ModManager.WinUI.Views;

public sealed partial class PresetDetailsPage : Page
{
    [Inject]
    public partial PresetDetailsViewModel ViewModel { get; }

    public PresetDetailsPage()
    {
        InitializeComponent();
    }

    private void SearchBox_OnTextChanged(object sender, TextChangedEventArgs e)
    {
        ViewModel.SearchText = SearchBox.Text;
        ViewModel.OnTextChanged(SearchBox.Text);
    }
}