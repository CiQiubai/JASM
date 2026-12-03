using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml.Controls;
using System.Text;

namespace JASM.ModManager.WinUI.ViewModels.CharacterDetailsViewModels;

public partial class CharacterDetailsViewModel
{
    // 静态字段用于在多次删除操作之间记住用户的选项
    private static bool _removeFromPresetCheckBox = false;
    private static bool _moveToRecycleBinCheckBox = true;

    /// <summary>
    /// 待删除模组的描述信息，可附带删除过程中产生的异常与关联预设名称。
    /// </summary>
    private record ModToDelete(Guid Id, string DisplayName, string FolderPath, string FolderName)
    {
        /// <summary>
        /// 基于已有描述创建带异常信息的删除记录。
        /// </summary>
        /// <param name="m">原删除记录。</param>
        /// <param name="e">删除过程中产生的异常。</param>
        /// <param name="presetName">关联的预设名称。</param>
        public ModToDelete(ModToDelete m, Exception e, string? presetName = null) : this(m.Id, m.DisplayName, m.FolderPath, m.FolderName)
        {
            Exception = e;
            PresetName = presetName;
        }

        /// <summary>
        /// 获取删除过程中产生的异常；无异常时为 <c>null</c>。
        /// </summary>
        public Exception? Exception { get; }

        /// <summary>
        /// 获取关联的预设名称；不涉及预设时为 <c>null</c>。
        /// </summary>
        public string? PresetName { get; }
    }

    private bool CanDeleteMods() => IsNavigationFinished && !IsHardBusy && !IsSoftBusy && ModGridVM.SelectedMods.Count > 0;

    /// <summary>
    /// 删除当前选中的模组，可按需移入回收站并从预设中移除，结束后汇报结果或错误。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanDeleteMods))]
    private async Task DeleteModsAsync()
    {
        var selectedMods = ModGridVM.SelectedMods.Select(m => new ModToDelete(m.Id, m.DisplayName, m.AbsFolderPath, m.FolderName)).ToList();

        if (selectedMods.Count == 0)
            return;


        var shownCharacterName = ShownModObject.DisplayName;
        var selectedModsCount = selectedMods.Count;

        var modsToDeleteErrored = new List<ModToDelete>();
        var modsToDeletePresetError = new List<ModToDelete>();

        var modsDeleted = new List<ModToDelete>(selectedModsCount);

        var moveToRecycleBinCheckBox = new CheckBox()
        {
            Content = Localizer.GetLocalizedStringOrDefault("/Dialogs/MoveToRecycleBin", "Move to Recycle Bin?"),
            IsChecked = _moveToRecycleBinCheckBox
        };

        var removeFromPresetsCheckBox = new CheckBox()
        {
            Content = Localizer.GetLocalizedStringOrDefault("/Dialogs/RemoveFromPresets", "Remove from Presets?"),
            IsChecked = _removeFromPresetCheckBox
        };


        var mods = new ListView()
        {
            ItemsSource = selectedMods.Select(m => m.DisplayName + " - " + m.FolderName),
            SelectionMode = ListViewSelectionMode.None
        };

        var scrollViewer = new ScrollViewer()
        {
            Content = mods,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Height = 400
        };
        var stackPanel = new StackPanel()
        {
            Children =
            {
                moveToRecycleBinCheckBox,
                removeFromPresetsCheckBox,
                scrollViewer
            }
        };

        var contentWrapper = new Grid()
        {
            MinWidth = 500,
            Children =
            {
                stackPanel
            }
        };

        var dialog = new ContentDialog()
        {
            Title = Localizer.GetFormattedStringOrDefault("/Dialogs/DeleteTheseModsTitle", "Delete These {0} Mods?",
                selectedModsCount),
            Content = contentWrapper,
            PrimaryButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Delete", "Delete"),
            SecondaryButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Cancel", "Cancel"),
            DefaultButton = ContentDialogButton.Primary
        };


        var result = await WindowManagerService.ShowDialogAsync(dialog);

        var recycleMods = moveToRecycleBinCheckBox.IsChecked == true;
        var removeFromPresets = removeFromPresetsCheckBox.IsChecked == true;
        // 记住本次选择，下次打开对话框时作为默认值
        _moveToRecycleBinCheckBox = recycleMods;
        _removeFromPresetCheckBox = removeFromPresets;


        if (result != ContentDialogResult.Primary)
            return;


        await CommandWrapperAsync(true, async () =>
        {
            await Task.Run(async () =>
            {
                if (removeFromPresets)
                {
                    var modIdToPresetMap = await PresetService.FindPresetsForModsAsync(selectedMods.Select(m => m.Id), CancellationToken.None)
                        .ConfigureAwait(false);

                    foreach (var mod in selectedMods)
                    {
                        if (!modIdToPresetMap.TryGetValue(mod.Id, out var presets))
                            continue;

                        foreach (var preset in presets)
                        {
                            try
                            {
                                await PresetService.DeleteModEntryAsync(preset.Name, mod.Id, CancellationToken.None).ConfigureAwait(false);
                            }
                            catch (Exception e)
                            {
                                Logger.LogError(e, "Error removing mod: {ModName} from preset: {PresetName} | mod path: {ModPath} ", mod.DisplayName,
                                    mod.FolderPath,
                                    preset.Name);
                                modsToDeletePresetError.Add(new ModToDelete(mod, e));
                            }
                        }
                    }
                }

                foreach (var mod in selectedMods)
                {
                    try
                    {
                        _modList.DeleteModBySkinEntryId(mod.Id, recycleMods);
                        modsDeleted.Add(mod);
                    }
                    catch (Exception e)
                    {
                        Logger.LogError(e, "Error deleting mod {ModName} | {ModPath}", mod.DisplayName, mod.FolderPath);

                        modsToDeleteErrored.Add(new ModToDelete(mod, e));
                    }
                }
            });

            ModGridVM.QueueModRefresh();


            if (modsToDeleteErrored.Count > 0 || modsToDeletePresetError.Count > 0)
            {
                var content = new StringBuilder();

                content.AppendLine("Error deleting mods:");


                if (modsToDeletePresetError.Count > 0)
                {
                    content.AppendLine("Preset error Mods:");
                    foreach (var mod in modsToDeletePresetError)
                    {
                        content.AppendLine($"- {mod.DisplayName}");
                        content.AppendLine($"  - {mod.Exception?.Message}");
                        content.AppendLine($"  - {mod.PresetName}");
                    }
                }

                if (modsToDeleteErrored.Count > 0)
                {
                    content.AppendLine("Delete error Mods:");
                    foreach (var mod in modsToDeleteErrored)
                    {
                        content.AppendLine($"- {mod.DisplayName}");
                        content.AppendLine($"  - {mod.Exception?.Message}");
                    }
                }

                NotificationService.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ErrorDeletingMods", "Error Deleting Mods"), content.ToString(), TimeSpan.FromSeconds(10));
                return;
            }


            NotificationService.ShowNotification($"{modsDeleted.Count} Mods Deleted",
                $"Successfully deleted {string.Join(", ", selectedMods.Select(m => m.DisplayName))} in {shownCharacterName} Mods Folder",
                TimeSpan.FromSeconds(5));
        }).ConfigureAwait(false);
    }
}