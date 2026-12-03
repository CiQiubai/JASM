using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.GamesService.Models;
using JASM.ModManager.Core.GamesService.Requests;
using JASM.ModManager.Core.Helpers;
using JASM.ModManager.WinUI.Services.AppManagement;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using WinRT.Interop;

//using NativeFileDialogs.Net;

namespace JASM.ModManager.WinUI.Views;

/// <summary>
/// 调试页面，提供用于手动验证角色增删改流程的按钮（仅供开发调试使用）。
/// </summary>
public sealed partial class DebugPage : Page
{
    /// <summary>
    /// 由依赖注入容器提供的游戏服务。
    /// </summary>
    [Inject]
    public partial IGameService GameService { get; }

    /// <summary>
    /// 由依赖注入容器提供的皮肤/模组管理服务。
    /// </summary>
    [Inject]
    public partial ISkinManagerService SkinManagerService { get; }

    /// <summary>
    /// 由依赖注入容器提供的窗口管理服务，用于给文件选择器绑定窗口句柄。
    /// </summary>
    [Inject]
    public partial IWindowManagerService WindowManagerService { get; }

    /// <summary>
    /// 初始化页面组件。
    /// </summary>
    public DebugPage()
    {
        InitializeComponent();
    }


    /// <summary>
    /// 创建一个名为 DebugTest 的测试角色（可选附带选择的图片），并启用其模组列表。
    /// </summary>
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
        // WinUI 3 的拾取器需要显式关联到主窗口句柄
        var hwnd = WindowNative.GetWindowHandle(WindowManagerService.MainWindow);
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

    /// <summary>
    /// 在 DebugTest 与 NewName 之间切换测试角色的显示名称。
    /// </summary>
    private async void ButtonBase_OnClick1(object sender, RoutedEventArgs e)
    {
        // 两种名称都尝试查找，便于反复切换测试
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

    /// <summary>
    /// 删除测试角色并禁用其模组列表。
    /// </summary>
    private async void ButtonBase_OnClick2(object sender, RoutedEventArgs e)
    {
        // 两种名称都尝试查找，与编辑按钮保持一致
        var character = GameService.GetCharacterByIdentifier("DebugTest");

        character ??= GameService.GetCharacterByIdentifier("NewName");
        if (character is null)
            return;

        await GameService.DeleteCustomCharacterAsync(character.InternalName);
        await SkinManagerService.DisableModListAsync(character);
    }
}