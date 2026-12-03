using Microsoft.UI.Xaml;

namespace JASM.ModManager.WinUI.Contracts.Services;

/// <summary>
/// 主题选择服务：读取并应用应用主题（浅色 / 深色 / 跟随系统）。
/// </summary>
public interface IThemeSelectorService
{
    /// <summary>当前生效的主题。</summary>
    ElementTheme Theme
    {
        get;
    }

    /// <summary>从设置中读取已保存的主题并应用。</summary>
    Task InitializeAsync();

    /// <summary>保存并应用指定主题。</summary>
    /// <param name="theme">要应用的主题。</param>
    Task SetThemeAsync(ElementTheme theme);

    /// <summary>将当前主题应用到主窗口根元素，并同步更新标题栏颜色。</summary>
    Task SetRequestedThemeAsync();
}