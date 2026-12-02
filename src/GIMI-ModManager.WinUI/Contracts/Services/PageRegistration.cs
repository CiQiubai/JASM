namespace GIMI_ModManager.WinUI.Contracts.Services;

/// <summary>
/// 一个可导航页面的注册信息。<see cref="Key"/> 是 ViewModel 的 <see cref="Type.FullName"/>，
/// 即 <c>NavigationService.NavigateTo</c> 以及 <c>NavigationHelper.NavigateTo</c> XAML 特性所使用的字符串。
/// </summary>
/// <param name="Key">页面键，通常是 ViewModel 的完整类型名。</param>
/// <param name="ViewModelType">页面绑定的 ViewModel 类型。</param>
/// <param name="PageType">页面类型。</param>
public sealed record PageRegistration(string Key, Type ViewModelType, Type PageType);
