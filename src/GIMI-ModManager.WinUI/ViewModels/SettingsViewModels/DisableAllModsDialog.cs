using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.GamesService;
using GIMI_ModManager.WinUI.Services.AppManagement;
using GIMI_ModManager.WinUI.Services.Notifications;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Text;

namespace GIMI_ModManager.WinUI.ViewModels.SettingsViewModels;

/// <summary>
/// “按分类禁用所有模组”对话框，按用户选择的分类批量禁用已启用的模组。
/// </summary>
public partial class DisableAllModsDialog
{
    [Inject]
    public partial ILanguageLocalizer Localizer { get; set; }

    /// <summary>
    /// 获取或设置皮肤管理服务（依赖注入）。
    /// </summary>
    [Inject]
    public partial ISkinManagerService SkinManagerService { get; set; }

    /// <summary>
    /// 获取或设置游戏服务（依赖注入）。
    /// </summary>
    [Inject]
    public partial IGameService GameService { get; set; }

    /// <summary>
    /// 获取或设置通知管理器（依赖注入）。
    /// </summary>
    [Inject]
    public partial NotificationManager NotificationManager { get; set; }

    /// <summary>
    /// 获取或设置窗口管理服务（依赖注入）。
    /// </summary>
    [Inject]
    public partial IWindowManagerService WindowManagerService { get; set; }

    /// <summary>
    /// 获取或设置日志记录器（依赖注入）。
    /// </summary>
    [Inject]
    public partial ILogger<DisableAllModsDialog> Logger { get; set; }

    /// <summary>
    /// 显示分类选择对话框，并对选中分类下所有已启用的模组执行禁用操作。
    /// </summary>
    public async Task ShowDialogAsync()
    {
        var dialog = new ContentDialog
        {
            Title = Localizer.GetLocalizedStringOrDefault("/Dialogs/DisableMods", "Disable Mods"),
            PrimaryButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/DisableModsInCategories", "Disable Mods in Categories"),
            CloseButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Cancel", "Cancel"),
            DefaultButton = ContentDialogButton.Primary
        };


        var categories = GameService.GetCategories();

        var stackPanel = new StackPanel();

        stackPanel.Children.Add(new TextBlock
        {
            Text = Localizer.GetLocalizedStringOrDefault("/Dialogs/SelectCategoriesToDisableText",
                "Select the categories you want to disable mods for:"),
            IsTextSelectionEnabled = true
        });


        foreach (var category in categories)
        {
            var checkBox = new CheckBox
            {
                Content = category.DisplayNamePlural,
                IsChecked = true
            };

            stackPanel.Children.Add(checkBox);
        }


        stackPanel.Children.Add(new TextBlock
        {
            Text = Localizer.GetLocalizedStringOrDefault("/Dialogs/DisableModsPresetSuggestionText",
                "I suggest creating a preset (or a backup) of your mods before disabling mods if you have a lot of enabled mods.\n\n" +
                "Only mods tracked by JASM will be disabled within the selected categories"),
            IsTextSelectionEnabled = true,
            TextWrapping = TextWrapping.WrapWholeWords,
            Margin = new Thickness(0, 10, 0, 0)
        });


        dialog.Content = stackPanel;

        var result = await WindowManagerService.ShowDialogAsync(dialog);


        if (result != ContentDialogResult.Primary)
        {
            return;
        }


        var selectedCategories = stackPanel.Children
            .OfType<CheckBox>()
            .Where(c => c.IsChecked == true)
            .Select(c => categories.First(cat => cat.DisplayNamePlural.Equals(c.Content)))
            .ToList();

        if (selectedCategories.Count == 0)
        {
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/NoCategoriesSelected", "No categories selected"), Localizer.GetLocalizedStringOrDefault("/Notifications/NoCategoriesWereSelectedToDisableMods", "No categories were selected to disable mods."),
                TimeSpan.FromSeconds(5));
            return;
        }


        var modLists = SkinManagerService.CharacterModLists.Where(m => selectedCategories.Contains(m.Character.ModCategory)).ToList();

        var modListDisableTask = new List<Task<List<string>>>();


        // 每个角色的模组列表并行禁用，单个模组失败不影响其它模组，错误会被收集
        foreach (var modList in modLists)
        {
            var task = Task.Run(() =>
            {
                var modsToDisable = modList.Mods.Where(m => m.IsEnabled).ToArray();
                var errors = new List<string>();
                foreach (var modEntry in modsToDisable)
                {
                    try
                    {
                        modList.DisableMod(modEntry.Id);
                    }
                    catch (Exception e)
                    {
                        Logger.LogError(e, "Error while disabling mod.");
                        errors.Add($"{modEntry.Mod.FullPath}: {e.Message}");
                    }
                }

                return errors;
            });

            modListDisableTask.Add(task);
        }

        var errorsList = await Task.WhenAll(modListDisableTask);
        var errors = errorsList.SelectMany(e => e).ToArray();

        if (errors.Length == 0)
        {
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ModsDisabled2", "Mods disabled"),
                $"All tracked mods have been disabled for the selected categories: {string.Join(',', selectedCategories.Select(c => c.DisplayNamePlural))}",
                TimeSpan.FromSeconds(5));
            return;
        }


        var sb = new StringBuilder();
        sb.AppendLine("An error occured for the following mods:");

        foreach (var error in errors)
        {
            sb.AppendLine(error);
        }


        NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ErrorsWhileDisablingMods", "Errors while disabling mods"), sb.ToString(), TimeSpan.FromSeconds(10));
    }
}