using GIMI_ModManager.WinUI.Contracts.Services;
using GIMI_ModManager.WinUI.Helpers;

using Microsoft.UI.Xaml;

namespace GIMI_ModManager.WinUI.Services;

/// <summary>
/// 主题选择服务：负责读取/保存用户选择的背景主题，并将其应用到主窗口与标题栏。
/// </summary>
public class ThemeSelectorService : IThemeSelectorService
{
    private const string SettingsKey = "AppBackgroundRequestedTheme";

    /// <summary>当前应用的主题，默认跟随系统。</summary>
    public ElementTheme Theme { get; set; } = ElementTheme.Default;

    private readonly ILocalSettingsService _localSettingsService;
    private readonly MainWindow _mainWindow;

    /// <summary>创建主题选择服务。</summary>
    /// <param name="localSettingsService">用于持久化主题设置的本地设置服务。</param>
    /// <param name="mainWindow">应用主窗口；主题将应用到它的根元素。</param>
    public ThemeSelectorService(ILocalSettingsService localSettingsService, MainWindow mainWindow)
    {
        _localSettingsService = localSettingsService;
        _mainWindow = mainWindow;
    }

    /// <summary>从本地设置加载上次保存的主题。</summary>
    public async Task InitializeAsync()
    {
        Theme = await LoadThemeFromSettingsAsync();
        await Task.CompletedTask;
    }

    /// <summary>设置主题：应用到界面并保存到本地设置。</summary>
    /// <param name="theme">要应用的主题。</param>
    public async Task SetThemeAsync(ElementTheme theme)
    {
        Theme = theme;

        await SetRequestedThemeAsync();
        await SaveThemeInSettingsAsync(Theme);
    }

    /// <summary>将当前主题应用到主窗口根元素，并同步更新标题栏颜色。</summary>
    public async Task SetRequestedThemeAsync()
    {
        if (_mainWindow.Content is FrameworkElement rootElement)
        {
            rootElement.RequestedTheme = Theme;

            TitleBarHelper.UpdateTitleBar(_mainWindow, Theme);
        }

        await Task.CompletedTask;
    }

    private async Task<ElementTheme> LoadThemeFromSettingsAsync()
    {
        var themeName = await _localSettingsService.ReadSettingAsync<string>(SettingsKey);

        if (Enum.TryParse(themeName, out ElementTheme cacheTheme))
        {
            return cacheTheme;
        }

        return ElementTheme.Default;
    }

    private async Task SaveThemeInSettingsAsync(ElementTheme theme)
    {
        await _localSettingsService.SaveSettingAsync(SettingsKey, theme.ToString());
    }
}