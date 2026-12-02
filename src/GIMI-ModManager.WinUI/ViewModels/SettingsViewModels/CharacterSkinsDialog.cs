using GIMI_ModManager.WinUI.Services.AppManagement;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace GIMI_ModManager.WinUI.ViewModels.SettingsViewModels;

/// <summary>
/// “将角色皮肤作为独立角色处理”开关的确认对话框。
/// </summary>
internal partial class CharacterSkinsDialog
{
    [Inject]
    public partial ILanguageLocalizer Localizer { get; set; }

    /// <summary>
    /// 获取或设置窗口管理服务（依赖注入）。
    /// </summary>
    [Inject]
    public partial IWindowManagerService WindowManagerService { get; set; }

    /// <summary>
    /// 根据当前开关状态显示启用或禁用确认对话框。
    /// </summary>
    /// <param name="isEnabled">当前是否已启用“皮肤作为角色”。</param>
    /// <returns>对话框的关闭结果。</returns>
    public async Task<ContentDialogResult> ShowDialogAsync(bool isEnabled)
    {
        var dialog = new ContentDialog()
        {
            Title = isEnabled ? DisableTitle : EnableTitle,
            Content = new TextBlock()
            {
                Text = isEnabled ? DisableContent : EnableContent,
                TextWrapping = TextWrapping.WrapWholeWords,
                IsTextSelectionEnabled = true
            },
            DefaultButton = ContentDialogButton.Primary,
            PrimaryButtonText = isEnabled ? DisablePrimaryButtonText : EnablePrimaryButtonText,
            CloseButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Cancel", "Cancel")
        };


        return await WindowManagerService.ShowDialogAsync(dialog).ConfigureAwait(false);
    }

    /// <summary>启用时的对话框标题。</summary>
    private const string EnableTitle = "Enable Character Skins as Characters?";

    /// <summary>启用时显示的说明内容。</summary>
    private const string EnableContent =
        "Enabling this will make JASM treat in game skins as separate characters in the character overview.\n" +
        "This could potentially become the default setting of JASM in the future.\n" +
        "JASM will not move any of your mods nor will it delete any.\n\n" +
        "Are you sure you want to enable character skins as characters? JASM will restart afterwards...";

    /// <summary>启用时的主按钮文本。</summary>
    private const string EnablePrimaryButtonText = "Enable";

    /// <summary>禁用时的对话框标题。</summary>
    private const string DisableTitle = "Disable Character Skins as Characters?";

    /// <summary>禁用时显示的说明内容。</summary>
    private const string DisableContent =
        "Disabling this will make JASM treat in game skins as skins of the base character in the character overview.\n" +
        "This is currently the default setting of JASM\n" +
        "JASM will not move any of your mods nor will it delete any.\n\n" +
        "Are you sure you want to disable character skins as characters? JASM will restart afterwards...";

    /// <summary>禁用时的主按钮文本。</summary>
    private const string DisablePrimaryButtonText = "Disable";
}