using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.WinUI.Services;

namespace GIMI_ModManager.WinUI.ViewModels.CharacterGalleryViewModels;

/// <summary>
/// 可选中可改装对象（角色或武器等）的列表项视图模型，用于画廊选择界面。
/// </summary>
public partial class SelectableModdableObjectVm : ObservableObject
{
    private readonly IModdableObject _modObject;

    /// <summary>
    /// 获取或设置该对象是否处于选中状态。
    /// </summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>
    /// 获取底层可改装对象。
    /// </summary>
    public INameable ModdableObject => _modObject;

    /// <summary>
    /// 获取对象显示名称。
    /// </summary>
    public string Name => _modObject.DisplayName;

    /// <summary>
    /// 获取对象图片路径；无图片时回退到静态占位图。
    /// </summary>
    public Uri ImagePath => _modObject.ImageUri ?? ImageHandlerService.StaticPlaceholderImageUri;

    /// <summary>
    /// 初始化可选对象视图模型。
    /// </summary>
    /// <param name="modObject">底层可改装对象。</param>
    /// <param name="navigateToModPageCommand">跳转到该对象模组页面的命令。</param>
    public SelectableModdableObjectVm(IModdableObject modObject, IAsyncRelayCommand navigateToModPageCommand)
    {
        _modObject = modObject;
        NavigateToModPageCommand = navigateToModPageCommand;
    }

    /// <summary>
    /// 获取跳转到该对象模组页面的命令。
    /// </summary>
    public IAsyncRelayCommand NavigateToModPageCommand { get; }
}