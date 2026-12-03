using CommunityToolkit.Mvvm.ComponentModel;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.WinUI.Models.ViewModels;

namespace JASM.ModManager.WinUI.Models.CustomControlTemplates;

/// <summary>
/// 角色选择控件中单个可选项的界面模型。
/// </summary>
public partial class SelectCharacterTemplate : ObservableObject
{
    /// <summary>
    /// 选项显示的图片路径。
    /// </summary>
    [ObservableProperty]
    public partial string ImagePath { get; set; } = string.Empty;

    /// <summary>
    /// 显示名称。
    /// </summary>
    [ObservableProperty]
    public partial string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// 内部名称，用于标识角色或皮肤。
    /// </summary>
    [ObservableProperty]
    public partial string InternalName { get; set; } = string.Empty;

    /// <summary>
    /// 是否被选中。
    /// </summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>
    /// 从皮肤视图模型创建选项。
    /// </summary>
    /// <param name="skinVm">皮肤视图模型。</param>
    public SelectCharacterTemplate(SkinVM skinVm)
    {
        ImagePath = skinVm.ImageUri.ToString();
        DisplayName = skinVm.DisplayName;
        InternalName = skinVm.InternalName;
    }

    /// <summary>
    /// 从角色皮肤创建选项；皮肤没有图片时使用占位图。
    /// </summary>
    /// <param name="skinVm">角色皮肤。</param>
    public SelectCharacterTemplate(ICharacterSkin skinVm)
    {
        ImagePath = skinVm.ImageUri?.ToString() ?? PlaceholderImage.Uri.ToString();
        DisplayName = skinVm.DisplayName;
        InternalName = skinVm.InternalName;
    }

    /// <summary>
    /// 使用显式提供的显示名称、内部名称与图片路径创建选项。
    /// </summary>
    /// <param name="displayName">显示名称。</param>
    /// <param name="internalName">内部名称。</param>
    /// <param name="image">图片路径。</param>
    public SelectCharacterTemplate(string displayName, string internalName, string image)
    {
        DisplayName = displayName;
        InternalName = internalName;
        ImagePath = image;
    }
}