using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI;
using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.Core.Services;
using GIMI_ModManager.Core.Services.ModPresetService;
using GIMI_ModManager.Core.Services.ModPresetService.Models;
using GIMI_ModManager.WinUI.Contracts.Services;
using GIMI_ModManager.WinUI.Contracts.ViewModels;
using GIMI_ModManager.WinUI.Services;
using GIMI_ModManager.WinUI.Services.AppManagement;
using GIMI_ModManager.WinUI.Services.Notifications;
using GIMI_ModManager.WinUI.ViewModels.CharacterDetailsViewModels;
using GIMI_ModManager.WinUI.Views;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System.Collections.ObjectModel;

namespace GIMI_ModManager.WinUI.ViewModels;

public sealed partial class PresetDetailsViewModel
    : ObservableRecipient, INavigationAware
{
    [Inject]
    public partial ImageHandlerService ImageHandlerService { get; set; }
    [Inject]
    public partial ISkinManagerService SkinManagerService { get; set; }
    [Inject]
    public partial INavigationService NavigationService { get; set; }
    [Inject]
    public partial ModPresetService ModPresetService { get; set; }
    [Inject]
    public partial NotificationManager NotificationManager { get; set; }
    [Inject]
    public partial IWindowManagerService WindowManagerService { get; set; }
    [Inject]
    public partial BusyService BusyService { get; set; }
    [Inject]
    public partial ElevatorService ElevatorService { get; set; }
    [Inject]
    public partial UserPreferencesService UserPreferencesService { get; set; }

    private const string SelectModsWindowKey = "SelectModsWindow";

    private CancellationTokenSource? _cancellationTokenSource;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    [NotifyCanExecuteChangedFor(nameof(RemoveModFromPresetCommand), nameof(NavigateToModCommand),
        nameof(AddModsToPresetCommand), nameof(ReadAndSavePreferencesCommand))]
    public partial bool IsBusy { get; set; }

    public bool IsNotBusy => !IsBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GetPageTitle))]
    public partial string PresetName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    public string GetPageTitle => GetPageTiltFunc();

    private List<ModPresetEntryDetailedVm> _backendModEntries = new();
    public ObservableCollection<ModPresetEntryDetailedVm> ModEntries { get; } = new();


    private string GetPageTiltFunc()
    {
        var preset = ModPresetService.GetPresets().FirstOrDefault(p => p.Name == PresetName);

        var modCountText = $"{preset?.Mods.Count ?? 0} mods";

        var isReadOnly = preset?.IsReadOnly ?? false;

        var readOnlyText = isReadOnly ? " (Read-Only)" : string.Empty;

        return $"Preset Details: {PresetName} ({modCountText}){readOnlyText}";
    }

    public async void OnNavigatedTo(object parameter)
    {
        IsBusy = true;
        if (parameter is not PresetDetailsNavigationParameter navigationParameter)
        {
            ErrorNavigateBack();
            return;
        }

        _cancellationTokenSource = new CancellationTokenSource();
        var ct = _cancellationTokenSource.Token;
        try
        {
            await Task.Run(() => ModPresetService.RefreshAsync(ct), ct);
            var preset = ModPresetService.GetPresets().FirstOrDefault(p => p.Name == navigationParameter.PresetName);

            if (preset is null)
            {
                ErrorNavigateBack();
                return;
            }

            PresetName = preset.Name;

            foreach (var modPresetEntry in SortDefaultOrder(preset.Mods))
            {
                var characterSkinEntry = SkinManagerService.GetModEntryById(modPresetEntry.ModId);

                if (characterSkinEntry is null)
                {
                    var modEntry = new ModPresetEntryDetailedVm(modPresetEntry,
                        ImageHandlerService.PlaceholderImageUri)
                    {
                        NavigateToModCommand = NavigateToModCommand,
                        RemoveModFromPresetCommand = RemoveModFromPresetCommand,
                        ReplaceMissingModCommand = ReplaceMissingModCommand,
                        ReadAndSavePreferencesCommand = ReadAndSavePreferencesCommand
                    };

                    ModEntries.Add(modEntry);
                    continue;
                }

                var modSettings = await characterSkinEntry.Mod.Settings.TryReadSettingsAsync(cancellationToken: ct);

                if (modSettings is null)
                {
                    ErrorNavigateBack(); //TODO:
                    return;
                }


                var presetModEntryVm = new ModPresetEntryDetailedVm(modPresetEntry,
                        modSettings.ImagePath ?? ImageHandlerService.PlaceholderImageUri)
                {
                    NavigateToModCommand = NavigateToModCommand,
                    RemoveModFromPresetCommand = RemoveModFromPresetCommand,
                    ReplaceMissingModCommand = ReplaceMissingModCommand,
                    ReadAndSavePreferencesCommand = ReadAndSavePreferencesCommand
                }
                    .WithModdableObject(characterSkinEntry.ModList.Character);

                if (modSettings.ModUrl is not null && presetModEntryVm.SourceUrl is null)
                {
                    presetModEntryVm.SourceUrl = modSettings.ModUrl;
                }

                ModEntries.Add(presetModEntryVm);
            }

            _backendModEntries.AddRange(ModEntries);
            var cts = _cancellationTokenSource;
            _cancellationTokenSource = null;
            cts.Dispose();
        }
        catch (TaskCanceledException)
        {
        }
        catch (OperationCanceledException)
        {
        }

        IsBusy = false;
    }


    [RelayCommand(CanExecute = nameof(IsNotBusy))]
    private void NavigateToMod(ModPresetEntryDetailedVm? vm)
    {
        if (vm is null || !vm.HasConnectedCharacter)
            return;

        IsBusy = true;
        NavigationService.NavigateTo(typeof(CharacterDetailsViewModel).FullName!, vm.ModdableObject);
    }

    [RelayCommand(CanExecute = nameof(IsNotBusy))]
    private async Task RemoveModFromPreset(ModPresetEntryDetailedVm? modPresetEntryVm)
    {
        if (modPresetEntryVm is null)
            return;


        IsBusy = true;
        try
        {
            await Task.Run(() => ModPresetService.DeleteModEntryAsync(PresetName, modPresetEntryVm.ModId));

            ModEntries.Remove(modPresetEntryVm);

            NotificationManager.ShowNotification("Mod removed from preset",
                $"Removed {(modPresetEntryVm.IsMissing ? "missing" : "")} mod '{modPresetEntryVm.Name}' from preset {PresetName}",
                null);
        }
        catch (Exception e)
        {
            NotificationManager.ShowNotification("Failed to remove mod from preset", e.Message, null);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(IsNotBusy))]
    private async Task AddModsToPreset()
    {
        var mainWindowLock = BusyService.SetMainWindowBusy();
        try
        {
            IsBusy = true;
            var presetModIds = ModEntries.Select(m => m.ModId).ToList();
            var selectableMods = SkinManagerService
                .GetAllMods(GetOptions.All)
                .Where(mod => !presetModIds.Contains(mod.Id))
                .ToList();

            var result = await CreateModSelectorWindow(selectableMods.Select(m => m.Id));

            if (result is null || result.ModIds.Count == 0)
                return;

            var modId = result.ModIds.First();

            var modEntry = await Task.Run(() => ModPresetService.AddModEntryAsync(PresetName, modId));

            var modSettings = await selectableMods.First(m => m.Id == modId).Mod.Settings.TryReadSettingsAsync();

            var modEntryVm = new ModPresetEntryDetailedVm(modEntry,
                modSettings?.ImagePath ?? ImageHandlerService.PlaceholderImageUri)
            {
                NavigateToModCommand = NavigateToModCommand,
                RemoveModFromPresetCommand = RemoveModFromPresetCommand,
                ReplaceMissingModCommand = ReplaceMissingModCommand,
                ReadAndSavePreferencesCommand = ReadAndSavePreferencesCommand
            };

            ModEntries.Insert(0, modEntryVm);
            _backendModEntries.Insert(0, modEntryVm);

            NotificationManager.ShowNotification("Mod added to preset",
                $"Added mod '{modEntryVm.Name}' to preset {PresetName}",
                null);
        }
        catch (Exception e)
        {
            NotificationManager.ShowNotification("Failed to add mod to preset", e.Message, null);
        }
        finally
        {
            mainWindowLock.Dispose();
            IsBusy = false;
        }
    }


    private bool CanReplaceMissingMod(ModPresetEntryDetailedVm? vm) => vm is not null && vm.IsMissing && IsNotBusy;

    [RelayCommand(CanExecute = nameof(CanReplaceMissingMod))]
    private async Task ReplaceMissingMod(ModPresetEntryDetailedVm? vm)
    {
        if (vm is null || !vm.IsMissing)
            return;

        var mainWindowLock = BusyService.SetMainWindowBusy();
        try
        {
            IsBusy = true;
            var presetModIds = ModEntries.Select(m => m.ModId).ToList();
            var selectableMods = SkinManagerService
                .GetAllMods(GetOptions.All)
                .Where(mod => !presetModIds.Contains(mod.Id))
                .ToList();

            var result = await CreateModSelectorWindow(selectableMods.Select(m => m.Id));

            if (result is null || result.ModIds.Count == 0)
                return;

            var modId = result.ModIds.First();

            var modEntry = await Task.Run(() => ModPresetService.AddModEntryAsync(PresetName, modId));

            var modSettings = await selectableMods.First(m => m.Id == modId).Mod.Settings.TryReadSettingsAsync();

            var modEntryVm = new ModPresetEntryDetailedVm(modEntry,
                modSettings?.ImagePath ?? ImageHandlerService.PlaceholderImageUri)
            {
                NavigateToModCommand = NavigateToModCommand,
                RemoveModFromPresetCommand = RemoveModFromPresetCommand,
                ReplaceMissingModCommand = ReplaceMissingModCommand,
                ReadAndSavePreferencesCommand = ReadAndSavePreferencesCommand
            };

            ModEntries.Remove(vm);
            _backendModEntries.Remove(vm);


            ModEntries.Insert(0, modEntryVm);
            _backendModEntries.Insert(0, modEntryVm);


            await Task.Run(() => ModPresetService.DeleteModEntryAsync(PresetName, vm.ModId));

            NotificationManager.ShowNotification("Mod added to preset",
                $"Added mod '{modEntryVm.Name}' to preset {PresetName}",
                null);
        }
        catch (Exception e)
        {
            NotificationManager.ShowNotification("Failed to add mod to preset", e.Message, null);
        }
        finally
        {
            mainWindowLock.Dispose();
            IsBusy = false;
        }
    }

    private bool CanReadAndSavePreferences(ModPresetEntryDetailedVm? vm) =>
        vm is not null && IsNotBusy && vm.IsNotMissing;

    [RelayCommand(CanExecute = nameof(CanReadAndSavePreferences))]
    private async Task ReadAndSavePreferences(ModPresetEntryDetailedVm? presetEntryDetailedVm)
    {
        if (presetEntryDetailedVm is null)
            return;

        IsBusy = true;

        try
        {
            var updatedModEntry = await Task.Run(async () =>
            {
                if (ElevatorService.ElevatorStatus == ElevatorStatus.Running)
                    await ElevatorService.RefreshAndWaitForUserIniChangesAsync().ConfigureAwait(false);

                await UserPreferencesService.SaveModPreferencesAsync(presetEntryDetailedVm.ModId)
                    .ConfigureAwait(false);

                var modEntry = await ModPresetService.UpdateModEntry(PresetName, presetEntryDetailedVm.ModId)
                    .ConfigureAwait(false);

                return await CreateModEntryVm(modEntry).ConfigureAwait(false);
            });

            var index = ModEntries.IndexOf(presetEntryDetailedVm);
            ModEntries[index] = updatedModEntry;

            var backendIndex = _backendModEntries.IndexOf(presetEntryDetailedVm);
            _backendModEntries[backendIndex] = updatedModEntry;


            NotificationManager.ShowNotification("Preferences saved for mod",
                $"Preferences saved successfully for mod {presetEntryDetailedVm.Name}", null);
        }
        catch (Exception e)
        {
            NotificationManager.ShowNotification("Failed to save mod preferences", e.Message, null);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void OnTextChanged(string searchText)
    {
        if (string.IsNullOrWhiteSpace(searchText))
        {
            ModEntries.Clear();
            _backendModEntries.ForEach(m => ModEntries.Add(m));
            return;
        }

        ModEntries.Clear();

        foreach (var modEntry in _backendModEntries)
        {
            if (modEntry.Name.Contains(searchText, StringComparison.OrdinalIgnoreCase))
            {
                ModEntries.Add(modEntry);
                continue;
            }

            if (modEntry.CharacterName?.Contains(searchText, StringComparison.OrdinalIgnoreCase) == true)
            {
                ModEntries.Add(modEntry);
                continue;
            }
        }
    }


    private async Task<SelectionResult?> CreateModSelectorWindow(IEnumerable<Guid> selectableMods)
    {
        var options = new InitOptions
        {
            SelectableMods = selectableMods.ToArray(),
            SelectionMode = ListViewSelectionMode.Single
        };

        var (modSelector, task) = ModSelector.Create(options);

        var window = new WindowEx()
        {
            SystemBackdrop = new MicaBackdrop(),
            Title = "Select Mods",
            Content = modSelector,
            Width = 1200,
            Height = 750,
            MinHeight = 415,
            MinWidth = 1024
        };

        modSelector.CloseRequested += (_, _) => { window.Close(); };

        WindowManagerService.CreateWindow(window, SelectModsWindowKey);

        return await task.ConfigureAwait(false);
    }

    public void OnNavigatedFrom()
    {
        _cancellationTokenSource?.Cancel();
    }


    private void ErrorNavigateBack()
    {
        App.MainWindow.DispatcherQueue.EnqueueAsync(async () =>
        {
            await Task.Delay(500);
            NavigationService.NavigateTo(typeof(PresetViewModel).FullName!);
            NavigationService.ClearBackStack(2);
        });
    }

    private async Task<ModPresetEntryDetailedVm> CreateModEntryVm(ModPresetEntry modPresetEntry,
        CancellationToken cancellationToken = default)
    {
        var characterSkinEntry = SkinManagerService.GetModEntryById(modPresetEntry.ModId);

        if (characterSkinEntry is null)
        {
            return new ModPresetEntryDetailedVm(modPresetEntry,
                ImageHandlerService.PlaceholderImageUri)
            {
                NavigateToModCommand = NavigateToModCommand,
                RemoveModFromPresetCommand = RemoveModFromPresetCommand,
                ReplaceMissingModCommand = ReplaceMissingModCommand,
                ReadAndSavePreferencesCommand = ReadAndSavePreferencesCommand
            };
        }

        var modSettings =
            await characterSkinEntry.Mod.Settings.TryReadSettingsAsync(cancellationToken: cancellationToken);


        var presetModEntryVm = new ModPresetEntryDetailedVm(modPresetEntry,
                modSettings?.ImagePath ?? ImageHandlerService.PlaceholderImageUri)
        {
            NavigateToModCommand = NavigateToModCommand,
            RemoveModFromPresetCommand = RemoveModFromPresetCommand,
            ReplaceMissingModCommand = ReplaceMissingModCommand,
            ReadAndSavePreferencesCommand = ReadAndSavePreferencesCommand
        }
            .WithModdableObject(characterSkinEntry.ModList.Character);

        if (modSettings?.ModUrl is not null && presetModEntryVm.SourceUrl is null)
        {
            presetModEntryVm.SourceUrl = modSettings.ModUrl;
        }

        return presetModEntryVm;
    }

    private IEnumerable<ModPresetEntry> SortDefaultOrder(IEnumerable<ModPresetEntry> modPresetEntries) =>
        modPresetEntries.OrderByDescending(m => m.IsMissing).ThenByDescending(m => m.AddedAt).ThenBy(m => m.CustomName);
}

public record PresetDetailsNavigationParameter(string PresetName);

public partial class ModPresetEntryDetailedVm : ModPresetEntryVm
{
    [ObservableProperty]
    public partial Uri ImageUri { get; set; }


    public bool HasConnectedCharacter =>
        (CharacterUri != null || CharacterName != null) && ModdableObject is not null;

    public IModdableObject? ModdableObject { get; set; }

    [ObservableProperty]
    public partial Uri? CharacterUri { get; set; }

    [ObservableProperty]
    public partial string? CharacterName { get; set; }


    public string? ModUrlName => SourceUrl?.Host;

    public bool HasSourceUrl => SourceUrl is not null;

    public string GoToText => $"Go to {ModdableObject?.ModCategory.DisplayName ?? string.Empty}";

    public ModPresetEntryDetailedVm(ModPresetEntry modEntry, Uri imageUri) : base(modEntry)
    {
        ImageUri = imageUri;
    }

    public ModPresetEntryDetailedVm WithModdableObject(IModdableObject moddableObject)
    {
        ModdableObject = moddableObject;
        CharacterUri = moddableObject.ImageUri;
        CharacterName = moddableObject.DisplayName;
        return this;
    }


    public required IRelayCommand NavigateToModCommand { get; set; }
    public required IAsyncRelayCommand RemoveModFromPresetCommand { get; set; }
    public required IAsyncRelayCommand ReplaceMissingModCommand { get; set; }
    public required IAsyncRelayCommand ReadAndSavePreferencesCommand { get; set; }
}