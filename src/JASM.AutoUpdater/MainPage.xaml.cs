using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml.Controls;

namespace JASM.AutoUpdater;

public sealed partial class MainPage : Page
{
    public MainPageVM ViewModel { get; }

    public MainPage(string currentJasmVersion)
    {
        InitializeComponent();

        ViewModel = new MainPageVM(currentJasmVersion, App.LoggerFactory.CreateLogger<MainPageVM>());
    }
}