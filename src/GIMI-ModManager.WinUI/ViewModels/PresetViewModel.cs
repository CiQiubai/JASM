using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.GamesService;
using GIMI_ModManager.Core.Helpers;
using GIMI_ModManager.Core.Services;
using GIMI_ModManager.Core.Services.ModPresetService;
using GIMI_ModManager.Core.Services.ModPresetService.Models;
using GIMI_ModManager.WinUI.Contracts.Services;
using GIMI_ModManager.WinUI.Contracts.ViewModels;
using GIMI_ModManager.WinUI.Models.Settings;
using GIMI_ModManager.WinUI.Services;
using GIMI_ModManager.WinUI.Services.AppManagement;
using GIMI_ModManager.WinUI.Services.ModHandling;
using GIMI_ModManager.WinUI.Services.Notifications;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.ComponentModel;

namespace GIMI_ModManager.WinUI.ViewModels;

public partial class PresetViewModel
    : ObservableRecipient, INavigationAware
{
    [Inject]
    public partial ElevatorService ElevatorService { get; set; }
    [Inject]
    public partial BusyService BusyService { get; set; }
    [Inject]
    public partial CharacterSkinService CharacterSkinService { get; set; }
    [Inject]
    public partial IWindowManagerService WindowManagerService { get; set; }
    [Inject]
    public partial ISkinManagerService SkinManagerService { get; set; }
    [Inject]
    public partial ModPresetService ModPresetService { get; set; }
    [Inject]
    public partial UserPreferencesService UserPreferencesService { get; set; }
    [Inject]
    public partial NotificationManager NotificationManager { get; set; }
    [Inject]
    public partial IGameService GameService { get; set; }
    [Inject]
    public partial INavigationService NavigationService { get; set; }
    [Inject]
    public partial ILogger<PresetViewModel> Logger { get; set; }
    [Inject]
    public partial ILocalSettingsService LocalSettingsService { get; set; }
    [Inject]
    public partial ModPresetHandlerService ModPresetHandlerService { get; set; }
    [Inject]
    public partial ModRandomizationService ModRandomizationService { get; set; }


    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreatePresetCommand), nameof(DeletePresetCommand), nameof(ApplyPresetCommand),
        nameof(DuplicatePresetCommand), nameof(RenamePresetCommand), nameof(ReorderPresetsCommand),
        nameof(SaveActivePreferencesCommand), nameof(ApplyPresetCommand), nameof(NavigateToPresetDetailsCommand),
        nameof(ToggleAutoSyncCommand))]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    public partial bool IsBusy { get; set; }

    public bool IsNotBusy => !IsBusy;


    [ObservableProperty]
    public partial ObservableCollection<ModPresetVm> Presets { get; set; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreatePresetCommand))]
    public partial string NewPresetNameInput { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool CreateEmptyPresetInput { get; set; }

    [ObservableProperty]
    public partial bool ShowManualControls { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ToggleAutoSyncCommand))]
    public partial bool ElevatorIsRunning { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AutoSync3DMigotoConfigIsDisabled))]
    public partial bool AutoSync3DMigotoConfig { get; set; }

    public bool AutoSync3DMigotoConfigIsDisabled => !AutoSync3DMigotoConfig;

    [ObservableProperty]
    public partial bool ResetOnlyEnabledMods { get; set; } = true;
    [ObservableProperty]
    public partial bool AlsoReset3DmigotoConfig { get; set; } = true;

    private bool CanCreatePreset()
    {
        return !IsBusy &&
               !NewPresetNameInput.IsNullOrEmpty() &&
               Presets.All(p => !p.Name.Trim().Equals(NewPresetNameInput.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    [RelayCommand(CanExecute = nameof(CanCreatePreset))]
    private async Task CreatePreset()
    {
        IsBusy = true;
        try
        {
            if (CanAutoSync())
                await Task.Run(async () =>
                {
                    await ElevatorService.RefreshGenshinMods().ConfigureAwait(false);
                    await Task.Delay(2000).ConfigureAwait(false);
                });


            await Task.Run(() => UserPreferencesService.SaveModPreferencesAsync());
            await Task.Run(() => ModPresetService.CreatePresetAsync(NewPresetNameInput, CreateEmptyPresetInput));
        }
        catch (Exception e)
        {
            NotificationManager.ShowNotification("Failed to create preset", e.Message, TimeSpan.FromSeconds(5));
        }

        ReloadPresets();
        NewPresetNameInput = string.Empty;
        CreateEmptyPresetInput = false;
        IsBusy = false;
    }

    private bool CanDuplicatePreset() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanDuplicatePreset))]
    private async Task DuplicatePreset(ModPresetVm preset)
    {
        IsBusy = true;

        try
        {
            await ModPresetService.DuplicatePresetAsync(preset.Name);
        }
        catch (Exception e)
        {
            NotificationManager.ShowNotification("Failed to duplicate preset", e.Message, TimeSpan.FromSeconds(5));
        }

        ReloadPresets();
        IsBusy = false;
    }

    private bool CanDeletePreset() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanDeletePreset))]
    private async Task DeletePreset(ModPresetVm preset)
    {
        IsBusy = true;

        try
        {
            await Task.Run(() => ModPresetService.DeletePresetAsync(preset.Name));
        }
        catch (Exception e)
        {
            NotificationManager.ShowNotification("Failed to delete preset", e.Message, TimeSpan.FromSeconds(5));
        }

        ReloadPresets();
        IsBusy = false;
    }


    private bool CanApplyPreset() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanApplyPreset))]
    private async Task ApplyPreset(ModPresetVm? preset)
    {
        if (preset is null)
            return;
        IsBusy = true;

        try
        {
            await Task.Run(async () =>
            {
                await ModPresetService.ApplyPresetAsync(preset.Name).ConfigureAwait(false);
                await UserPreferencesService.SetModPreferencesAsync().ConfigureAwait(false);


                if (CanAutoSync())
                {
                    await ElevatorService.RefreshGenshinMods().ConfigureAwait(false);
                    if (preset.Mods.Count == 0)
                        return;
                    await Task.Delay(5000).ConfigureAwait(false);
                    await UserPreferencesService.SetModPreferencesAsync().ConfigureAwait(false);
                }


                if (CanAutoSync())
                {
                    //await ElevatorService.RefreshGenshinMods().ConfigureAwait(false); // Wait and check for changes timout 5 seconds
                    //await Task.Delay(5000).ConfigureAwait(false);
                    await ElevatorService.RefreshAndWaitForUserIniChangesAsync().ConfigureAwait(false);
                    await Task.Delay(1000).ConfigureAwait(false);
                    await UserPreferencesService.SetModPreferencesAsync().ConfigureAwait(false);
                }


                if (CanAutoSync())
                {
                    await Task.Delay(2000).ConfigureAwait(false);
                    await ElevatorService.RefreshGenshinMods().ConfigureAwait(false);
                }
            });

            NotificationManager.ShowNotification("Preset applied", $"Preset '{preset.Name}' has been applied",
                TimeSpan.FromSeconds(5));
        }
        catch (Exception e)
        {
            NotificationManager.ShowNotification("Failed to apply preset", e.Message, TimeSpan.FromSeconds(5));
        }
        finally
        {
            ReloadPresets();
            IsBusy = false;
        }
    }

    private bool CanRenamePreset()
    {
        return !IsBusy;
    }

    [RelayCommand(CanExecute = nameof(CanRenamePreset))]
    private async Task RenamePreset(ModPresetVm preset)
    {
        IsBusy = true;

        try
        {
            await Task.Run(() => ModPresetService.RenamePresetAsync(preset.Name, preset.NameInput.Trim()));
        }
        catch (Exception e)
        {
            NotificationManager.ShowNotification("Failed to rename preset", e.Message, TimeSpan.FromSeconds(5));
        }

        ReloadPresets();
        IsBusy = false;
    }

    [RelayCommand(CanExecute = nameof(IsNotBusy))]
    private async Task ReorderPresets()
    {
        IsBusy = true;

        try
        {
            await Task.Run(() => ModPresetService.SavePresetOrderAsync(Presets.Select(p => p.Name)));
        }
        catch (Exception e)
        {
            NotificationManager.ShowNotification("Failed to save preset order", e.Message, TimeSpan.FromSeconds(5));
        }

        ReloadPresets();
        IsBusy = false;
    }

    [RelayCommand(CanExecute = nameof(IsNotBusy))]
    private async Task SaveActivePreferences()
    {
        using var _ = StartBusy();

        var result = await Task.Run(() => ModPresetHandlerService.SaveActiveModPreferencesAsync());

        if (result.HasNotification)
            NotificationManager.ShowNotification(result.Notification);
    }

    [RelayCommand(CanExecute = nameof(IsNotBusy))]
    private async Task ApplySavedModPreferences()
    {
        using var _ = StartBusy();

        var result = await Task.Run(() => ModPresetHandlerService.ApplyActiveModPreferencesAsync());

        if (result.HasNotification)
            NotificationManager.ShowNotification(result.Notification);
    }

    [RelayCommand(CanExecute = nameof(IsNotBusy))]
    private async Task ToggleReadOnly(ModPresetVm? modPresetVm)
    {
        if (modPresetVm is null)
            return;

        using var _ = StartBusy();

        try
        {
            await Task.Run(() => ModPresetService.ToggleReadOnlyAsync(modPresetVm.Name));
        }
        catch (Exception e)
        {
            NotificationManager.ShowNotification("Failed to toggle read only", e.Message, TimeSpan.FromSeconds(5));
        }

        ReloadPresets();
    }

    [RelayCommand]
    private Task RandomizeMods() => ModRandomizationService.ShowRandomizeModsDialog();


    [RelayCommand]
    private async Task StartElevator()
    {
        IsBusy = true;

        try
        {
            var isStarted = await Task.Run(() => ElevatorService.StartElevator());

            if (!isStarted)
                NotificationManager.ShowNotification("Failed to start elevator",
                    "Elevator failed to start",
                    TimeSpan.FromSeconds(5));

            AutoSync3DMigotoConfig = ElevatorService.ElevatorStatus == ElevatorStatus.Running &&
                                     (await LocalSettingsService.ReadOrCreateSettingAsync<ModPresetSettings>(
                                         ModPresetSettings.Key)).AutoSyncMods;
        }
        catch (Exception e)
        {
            NotificationManager.ShowNotification("Failed to start elevator", e.Message, TimeSpan.FromSeconds(5));
        }

        IsBusy = false;
    }

    [RelayCommand]
    private async Task ResetModPreferences()
    {
        using var _ = StartBusy();

        try
        {
            await Task.Run(async () =>
            {
                await UserPreferencesService.ResetPreferencesAsync(ResetOnlyEnabledMods).ConfigureAwait(false);

                if (AlsoReset3DmigotoConfig)
                    await UserPreferencesService.Clear3DMigotoModPreferencesAsync(ResetOnlyEnabledMods)
                        .ConfigureAwait(false);

                NotificationManager.ShowNotification("Mod preferences reset",
                    $"Mod preferences have been removed{(AlsoReset3DmigotoConfig ? $" and {Constants.UserIniFileName} have been cleared" : "")}",
                    TimeSpan.FromSeconds(5));
            });
        }
        catch (Exception e)
        {
            NotificationManager.ShowNotification("Failed to reset mod preferences", e.Message,
                TimeSpan.FromSeconds(5));
        }
    }


    [RelayCommand(CanExecute = nameof(IsNotBusy))]
    private void NavigateToPresetDetails(ModPresetVm? modPresetVm)
    {
        if (modPresetVm is null)
            return;

        NavigationService.NavigateTo(typeof(PresetDetailsViewModel).FullName!,
            new PresetDetailsNavigationParameter(modPresetVm.Name));
    }


    private bool CanToggleAutoSync()
    {
        return ElevatorIsRunning && IsNotBusy;
    }

    [RelayCommand(CanExecute = nameof(CanToggleAutoSync))]
    private async Task ToggleAutoSync()
    {
        AutoSync3DMigotoConfig = !AutoSync3DMigotoConfig;

        var settings = await LocalSettingsService.ReadOrCreateSettingAsync<ModPresetSettings>(ModPresetSettings.Key);
        settings.AutoSyncMods = AutoSync3DMigotoConfig;
        await LocalSettingsService.SaveSettingAsync(ModPresetSettings.Key, settings);
    }

    public async void OnNavigatedTo(object parameter)
    {
        ReloadPresets();
        ElevatorService.PropertyChanged += ElevatorStatusChangedHandler;
        ElevatorService.CheckStatus();
        ElevatorIsRunning = ElevatorService.ElevatorStatus == ElevatorStatus.Running;

        AutoSync3DMigotoConfig = ElevatorService.ElevatorStatus == ElevatorStatus.Running &&
                                 (await LocalSettingsService.ReadOrCreateSettingAsync<ModPresetSettings>(
                                     ModPresetSettings.Key)).AutoSyncMods;
    }

    private void ElevatorStatusChangedHandler(object? o, PropertyChangedEventArgs propertyChangedEventArgs)
    {
        App.MainWindow.DispatcherQueue.TryEnqueue(() =>
            ElevatorIsRunning = ElevatorService.ElevatorStatus == ElevatorStatus.Running);
    }

    public void OnNavigatedFrom()
    {
        ElevatorService.PropertyChanged -= ElevatorStatusChangedHandler;
    }

    private void ReloadPresets()
    {
        var presets = ModPresetService.GetPresets().OrderBy(i => i.Index);
        Presets.Clear();
        foreach (var preset in presets)
        {
            Presets.Add(new ModPresetVm(preset)
            {
                ToggleReadOnlyCommand = ToggleReadOnlyCommand,
                RenamePresetCommand = RenamePresetCommand,
                DuplicatePresetCommand = DuplicatePresetCommand,
                DeletePresetCommand = DeletePresetCommand,
                ApplyPresetCommand = ApplyPresetCommand,
                NavigateToPresetDetailsCommand = NavigateToPresetDetailsCommand
            });
        }
    }

    public sealed class StartOperation(Action setIsDone) : IDisposable
    {
        public void Dispose()
        {
            setIsDone();
        }
    }

    private StartOperation StartBusy()
    {
        IsBusy = true;
        return new StartOperation(() => IsBusy = false);
    }

    private bool CanAutoSync()
    {
        return ElevatorIsRunning && AutoSync3DMigotoConfig && ElevatorService.ElevatorStatus == ElevatorStatus.Running;
    }
}

public partial class ModPresetVm : ObservableObject
{
    public ModPresetVm(ModPreset preset)
    {
        Name = preset.Name;
        NameInput = Name;
        EnabledModsCount = preset.Mods.Count;
        foreach (var mod in preset.Mods)
        {
            Mods.Add(new ModPresetEntryVm(mod));
        }

        CreatedAt = preset.Created;
        IsReadOnly = preset.IsReadOnly;
    }

    public string Name { get; }
    public int EnabledModsCount { get; set; }

    public DateTime CreatedAt { get; set; }

    public ObservableCollection<ModPresetEntryVm> Mods { get; } = new();

    [ObservableProperty]
    public partial string NameInput { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsEditingName { get; set; }

    [ObservableProperty]
    public partial string RenameButtonText { get; set; } = RenameText;
    [ObservableProperty]
    public partial bool IsReadOnly { get; set; }

    [RelayCommand]
    private async Task StartEditingName()
    {
        if (IsEditingName && RenameButtonText == ConfirmText)
        {
            if (NameInput.Trim().IsNullOrEmpty() || NameInput.Trim() == Name)
            {
                ResetInput();
                return;
            }

            if (RenamePresetCommand.CanExecute(this))
            {
                await RenamePresetCommand.ExecuteAsync(this);
                ResetInput();
                return;
            }

            ResetInput();
            return;
        }


        IsEditingName = true;
        NameInput = Name;
        RenameButtonText = ConfirmText;

        void ResetInput()
        {
            NameInput = Name;
            IsEditingName = false;
            RenameButtonText = RenameText;
        }
    }

    public required IAsyncRelayCommand ToggleReadOnlyCommand { get; init; }
    public required IAsyncRelayCommand RenamePresetCommand { get; init; }
    public required IAsyncRelayCommand DuplicatePresetCommand { get; init; }
    public required IAsyncRelayCommand DeletePresetCommand { get; init; }
    public required IAsyncRelayCommand ApplyPresetCommand { get; init; }
    public required IRelayCommand NavigateToPresetDetailsCommand { get; init; }

    private const string RenameText = "Rename";
    private const string ConfirmText = "Save New Name";
}

public partial class ModPresetEntryVm : ObservableObject
{
    public ModPresetEntryVm(ModPresetEntry modEntry)
    {
        ModId = modEntry.ModId;
        Name = modEntry.CustomName ?? modEntry.Name;
        IsMissing = modEntry.IsMissing;
        FullPath = modEntry.FullPath;
        AddedAt = modEntry.AddedAt ?? DateTime.MinValue;
        SourceUrl = modEntry.SourceUrl;
    }

    [ObservableProperty]
    public partial Guid ModId { get; set; }

    [ObservableProperty]
    public partial string Name { get; set; }

    [ObservableProperty]
    public partial string FullPath { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotMissing))]
    public partial bool IsMissing { get; set; }

    public bool IsNotMissing => !IsMissing;

    [ObservableProperty]
    public partial DateTime AddedAt { get; set; }

    [ObservableProperty]
    public partial Uri? SourceUrl { get; set; }
}