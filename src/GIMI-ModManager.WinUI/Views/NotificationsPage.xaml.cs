using GIMI_ModManager.WinUI.ViewModels;
using Microsoft.UI.Xaml.Controls;


namespace GIMI_ModManager.WinUI.Views;

public sealed partial class NotificationsPage : Page
{
    [Inject]
    public partial NotificationsViewModel ViewModel { get; }

    public NotificationsPage()
    {
        InitializeComponent();
    }
}