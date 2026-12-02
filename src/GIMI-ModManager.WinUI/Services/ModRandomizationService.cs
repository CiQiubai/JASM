using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.GamesService;
using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.WinUI.Services.AppManagement;
using GIMI_ModManager.WinUI.Services.ModHandling;
using GIMI_ModManager.WinUI.Services.Notifications;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace GIMI_ModManager.WinUI.Services;

/// <summary>
/// 模组随机化服务：弹出选择对话框，按分类为每个模组文件夹随机启用一个模组。
/// </summary>
public partial class ModRandomizationService
{
    [Inject]
    public partial ILanguageLocalizer Localizer { get; set; }

    /// <summary>日志记录器。</summary>
    [Inject]
    public partial ILogger<ModRandomizationService> Logger { get; set; }

    private readonly IGameService _gameService;
    private readonly ISkinManagerService _skinManagerService;
    private readonly IWindowManagerService _windowManagerService;
    private readonly CharacterSkinService _characterSkinService;
    private readonly ElevatorService _elevatorService;
    private readonly NotificationManager _notificationManager;
    private static readonly Random _random = new();

    /// <summary>创建模组随机化服务。</summary>
    /// <param name="gameService">提供分类信息的游戏服务。</param>
    /// <param name="skinManagerService">提供角色模组列表的服务。</param>
    /// <param name="windowManagerService">用于显示对话框的窗口管理服务。</param>
    /// <param name="characterSkinService">提供按皮肤分组模组能力的服务。</param>
    /// <param name="elevatorService">提权辅助进程服务，用于刷新模组。</param>
    /// <param name="notificationManager">通知管理器。</param>
    public ModRandomizationService(
        IGameService gameService,
        ISkinManagerService skinManagerService,
        IWindowManagerService windowManagerService,
        CharacterSkinService characterSkinService,
        ElevatorService elevatorService,
        NotificationManager notificationManager)
    {
        _gameService = gameService;
        _skinManagerService = skinManagerService;
        _windowManagerService = windowManagerService;
        _characterSkinService = characterSkinService;
        _elevatorService = elevatorService;
        _notificationManager = notificationManager;
    }

    /// <summary>显示随机化对话框，并在用户确认后对选中分类的模组执行随机启用。</summary>
    public async Task ShowRandomizeModsDialog()
    {
        var dialog = new ContentDialog
        {
            Title = Localizer.GetLocalizedStringOrDefault("/Dialogs/RandomizeMods", "Randomize Mods"),
            PrimaryButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Randomize", "Randomize"),
            CloseButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Cancel", "Cancel"),
            DefaultButton = ContentDialogButton.Primary
        };

        var categories = _gameService.GetCategories();
        var stackPanel = new StackPanel();

        stackPanel.Children.Add(new TextBlock
        {
            Text = Localizer.GetLocalizedStringOrDefault("/Dialogs/SelectCategoriesToRandomizeText",
                "Select the categories you want to randomize mods for:")
        });

        stackPanel.Children.Add(new TextBlock
        {
            Text = Localizer.GetLocalizedStringOrDefault("/Dialogs/RandomizeModsNoteText",
                "Note: This will only randomize mod folders that are meant to only have one mod active. So 'Others __' folders will not be randomized. While only one mod wil be enabled per in game character skin"),
            TextWrapping = TextWrapping.WrapWholeWords,
            Margin = new Thickness(0, 0, 0, 10)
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

        stackPanel.Children.Add(new CheckBox
        {
            Margin = new Thickness(0, 10, 0, 0),
            Content = Localizer.GetLocalizedStringOrDefault("/Dialogs/AllowNoModsAsAResultThisMeansItIsPossibleForNoModsToBeEnable", "Allow no mods as a result. This means it is possible for no mods to be enabled for a mod folder"),
            IsChecked = false
        });

        stackPanel.Children.Add(new TextBlock
        {
            Text = Localizer.GetLocalizedStringOrDefault("/Dialogs/RandomizeModsPresetSuggestionText",
                "I suggest creating a preset (or a backup) of your mods before randomizing if you have a lot of enabled mods"),
            TextWrapping = TextWrapping.WrapWholeWords,
            Margin = new Thickness(0, 10, 0, 0)
        });

        dialog.Content = stackPanel;

        var result = await _windowManagerService.ShowDialogAsync(dialog);
        if (result != ContentDialogResult.Primary)
        {
            return;
        }

        // 最后一个 CheckBox 是“允许不启用任何模组”选项，不属于分类选项
        var selectedCategories = stackPanel.Children
            .OfType<CheckBox>()
            .SkipLast(1)
            .Where(c => c.IsChecked == true)
            .Select(c => categories.First(cat => cat.DisplayNamePlural.Equals(c.Content)))
            .ToList();

        var allowNoMods = stackPanel.Children
            .OfType<CheckBox>()
            .Last()
            .IsChecked == true;

        if (selectedCategories.Count == 0)
        {
            _notificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/NoCategoriesSelected", "No categories selected"), Localizer.GetLocalizedStringOrDefault("/Notifications/NoCategoriesWereSelectedToRandomize", "No categories were selected to randomize."),
                TimeSpan.FromSeconds(5));
            return;
        }

        try
        {
            await Task.Run(async () =>
            {
                var modLists = _skinManagerService.CharacterModLists
                    .Where(modList => selectedCategories.Contains(modList.Character.ModCategory))
                    .Where(modList => !modList.Character.IsMultiMod)
                    .ToList();

                foreach (var modList in modLists)
                {
                    var mods = modList.Mods.ToList();

                    if (mods.Count == 0)
                        continue;

                    // 角色需要特殊处理，因为它们拥有游戏内皮肤
                    if (modList.Character is ICharacter { Skins.Count: > 1 } character)
                    {
                        var skinModMap = await _characterSkinService.GetAllModsBySkinAsync(character)
                            .ConfigureAwait(false);
                        if (skinModMap is null)
                            continue;

                        // 不知道如何处理无法检测的模组
                        skinModMap.UndetectableMods.ForEach(mod => modList.DisableMod(mod.Id));

                        foreach (var (_, skinMods) in skinModMap.ModsBySkin)
                        {
                            if (skinMods.Count == 0)
                                continue;

                            foreach (var mod in skinMods.Where(mod => modList.IsModEnabled(mod)))
                            {
                                modList.DisableMod(mod.Id);
                            }

                            // 允许“不启用任何模组”时，额外多出一个表示“不选”的索引
                            var randomModIndex = _random.Next(0, skinMods.Count + (allowNoMods ? 1 : 0));

                            if (randomModIndex == skinMods.Count)
                                continue;

                            modList.EnableMod(skinMods.ElementAt(randomModIndex).Id);
                        }

                        continue;
                    }

                    foreach (var characterSkinEntry in mods.Where(characterSkinEntry => characterSkinEntry.IsEnabled))
                    {
                        modList.DisableMod(characterSkinEntry.Id);
                    }

                    var randomIndex = _random.Next(0, mods.Count + (allowNoMods ? 1 : 0));
                    if (randomIndex == mods.Count)
                        continue;

                    modList.EnableMod(mods[randomIndex].Id);
                }
            });
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Failed to randomize mods");
            _notificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToRandomizeMods", "Failed to randomize mods"), e.Message, TimeSpan.FromSeconds(5));
            return;
        }

        // 提权进程在运行时通知其重新加载模组，使改动立即生效
        if (_elevatorService.ElevatorStatus == ElevatorStatus.Running)
        {
            await Task.Run(() => _elevatorService.RefreshGenshinMods());
        }

        _notificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ModsRandomized", "Mods randomized"),
            "Mods have been randomized for the categories: " +
            string.Join(", ", selectedCategories.Select(c => c.DisplayNamePlural)),
            TimeSpan.FromSeconds(5));
    }
}