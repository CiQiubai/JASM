using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.GamesService;
using GIMI_ModManager.Core.GamesService.Models;
using GIMI_ModManager.Core.GamesService.Requests;
using GIMI_ModManager.Core.Helpers;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using WinRT.Interop;

//using NativeFileDialogs.Net;

namespace GIMI_ModManager.WinUI.Views;

public sealed partial class DebugPage : Page
{
    [Inject]
    public partial IGameService GameService { get; }

    [Inject]
    public partial ISkinManagerService SkinManagerService { get; }

    public DebugPage()
    {
        InitializeComponent();
    }


    private async void ButtonBase_OnClick(object sender, RoutedEventArgs e)
    {
        var createCharacterRequest = new CreateCharacterRequest()
        {
            DisplayName = "DebugTest",
            Element = "Pyro",
            Rarity = 5,
            InternalName = new InternalName("DebugTest"),
            IsMultiMod = false,
            ModFilesName = "DebugTest",
            Region = new[] { "Mondstadt" },
            Keys = new[] { "DebugTest", "Debugger" }
        };

        var filePicker = new FileOpenPicker();
        var hwnd = WindowNative.GetWindowHandle(App.MainWindow);
        InitializeWithWindow.Initialize(filePicker, hwnd);

        Constants.SupportedImageExtensions.ForEach(x => filePicker.FileTypeFilter.Add(x));

        var file = await filePicker.PickSingleFileAsync();

        if (file != null)
        {
            createCharacterRequest.Image = new Uri(file.Path);
        }

        var newCharacter = await GameService.CreateCharacterAsync(createCharacterRequest);

        await SkinManagerService.EnableModListAsync(newCharacter);
    }

    private async void ButtonBase_OnClick1(object sender, RoutedEventArgs e)
    {
        var character = GameService.GetCharacterByIdentifier("DebugTest");

        character ??= GameService.GetCharacterByIdentifier("NewName");
        if (character is null)
            return;

        var editCharacterRequest = new EditCustomCharacterRequest()
        {
            DisplayName = NewValue<string>.Set(character.DisplayName == "DebugTest" ? "NewName" : "DebugTest")
        };

        await GameService.EditCustomCharacterAsync(character.InternalName, editCharacterRequest);
    }

    private async void ButtonBase_OnClick2(object sender, RoutedEventArgs e)
    {
        var character = GameService.GetCharacterByIdentifier("DebugTest");

        character ??= GameService.GetCharacterByIdentifier("NewName");
        if (character is null)
            return;

        await GameService.DeleteCustomCharacterAsync(character.InternalName);
        await SkinManagerService.DisableModListAsync(character);
    }
}