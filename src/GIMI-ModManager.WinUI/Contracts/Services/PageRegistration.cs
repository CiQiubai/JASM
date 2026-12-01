namespace GIMI_ModManager.WinUI.Contracts.Services;

/// <summary>
/// A navigable page. <see cref="Key"/> is the ViewModel's <see cref="Type.FullName"/>, the string used by
/// <c>NavigationService.NavigateTo</c> and the <c>NavigationHelper.NavigateTo</c> XAML attribute.
/// </summary>
public sealed record PageRegistration(string Key, Type ViewModelType, Type PageType);
