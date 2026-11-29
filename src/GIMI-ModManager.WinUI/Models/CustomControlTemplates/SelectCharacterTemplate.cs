using CommunityToolkit.Mvvm.ComponentModel;
using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.WinUI.Models.ViewModels;
using GIMI_ModManager.WinUI.Services;

namespace GIMI_ModManager.WinUI.Models.CustomControlTemplates;

public partial class SelectCharacterTemplate : ObservableObject
{
    [ObservableProperty]
    public partial string ImagePath { get; set; } = string.Empty;
    [ObservableProperty]
    public partial string DisplayName { get; set; } = string.Empty;
    [ObservableProperty]
    public partial string InternalName { get; set; } = string.Empty;
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public SelectCharacterTemplate(SkinVM skinVm)
    {
        ImagePath = skinVm.ImageUri.ToString();
        DisplayName = skinVm.DisplayName;
        InternalName = skinVm.InternalName;
    }

    public SelectCharacterTemplate(ICharacterSkin skinVm)
    {
        ImagePath = skinVm.ImageUri?.ToString() ?? ImageHandlerService.StaticPlaceholderImageUri.ToString();
        DisplayName = skinVm.DisplayName;
        InternalName = skinVm.InternalName;
    }

    public SelectCharacterTemplate(string displayName, string internalName, string image)
    {
        DisplayName = displayName;
        InternalName = internalName;
        ImagePath = image;
    }
}