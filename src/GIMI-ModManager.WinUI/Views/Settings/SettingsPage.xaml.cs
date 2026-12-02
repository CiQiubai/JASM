using GIMI_ModManager.WinUI.ViewModels;
using GIMI_ModManager.WinUI.Views.Controls;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace GIMI_ModManager.WinUI.Views;

// TODO: Set the URL for your privacy policy by updating SettingsPage_PrivacyTermsLink.NavigateUri in Resources.resw.
/// <summary>
/// 应用设置页面，处理文件夹选择、语言/游戏切换与本地缓存上限等交互。
/// </summary>
public sealed partial class SettingsPage : Page
{
    /// <summary>
    /// 由依赖注入容器提供的设置视图模型。
    /// </summary>
    [Inject]
    public partial SettingsViewModel ViewModel { get; }

    /// <summary>
    /// 初始化页面组件。
    /// </summary>
    public SettingsPage()
    {
        InitializeComponent();
    }

    /// <summary>
    /// GIMI 文件夹路径变化时校验该路径。
    /// </summary>
    private void GimiFolder_OnPathChangedEvent(object? sender, FolderSelector.StringEventArgs e)
        => ViewModel.PathToGIMIFolderPicker.Validate(e.Value);


    /// <summary>
    /// 模组文件夹路径变化时校验该路径。
    /// </summary>
    private void ModsFolder_OnPathChangedEvent(object? sender, FolderSelector.StringEventArgs e)
        => ViewModel.PathToModsFolderPicker.Validate(e.Value);

    /// <summary>
    /// 语言选择变化时通知视图模型切换语言。
    /// </summary>
    private async void LanguageSelectorComboBox_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // 选择被清空时不处理，避免取空引用
        if (e.AddedItems.Count == 0)
            return;
        var item = (string)e.AddedItems[0];
        await ViewModel.SelectLanguageCommand.ExecuteAsync(item).ConfigureAwait(false);
    }

    /// <summary>
    /// 游戏选择变化时通知视图模型切换当前游戏。
    /// </summary>
    private async void GameSelectorComboBox_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count == 0)
            return;
        var item = (string)e.AddedItems[0];
        await ViewModel.SelectGameCommand.ExecuteAsync(item).ConfigureAwait(false);
    }

    /// <summary>
    /// 本地缓存上限滑块变化时提交新的缓存限制（单位由视图模型定义）。
    /// </summary>
    private void LocalCacheSlider_OnValueChanged(object _, RangeBaseValueChangedEventArgs e)
    {
        if (ViewModel.SetCacheLimitCommand.CanExecute((int)e.NewValue))
            ViewModel.SetCacheLimitCommand.ExecuteAsync((int)e.NewValue);
    }
}