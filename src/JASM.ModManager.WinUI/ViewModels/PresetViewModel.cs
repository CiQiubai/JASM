using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.Helpers;
using JASM.ModManager.Core.Services;
using JASM.ModManager.Core.Services.ModPresetService;
using JASM.ModManager.Core.Services.ModPresetService.Models;
using JASM.ModManager.WinUI.Contracts.Services;
using JASM.ModManager.WinUI.Contracts.ViewModels;
using JASM.ModManager.WinUI.Models.Settings;
using JASM.ModManager.WinUI.Services;
using JASM.ModManager.WinUI.Services.AppManagement;
using JASM.ModManager.WinUI.Services.ModHandling;
using JASM.ModManager.WinUI.Services.Notifications;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.ComponentModel;

namespace JASM.ModManager.WinUI.ViewModels;

/// <summary>
/// 预设管理页视图模型：列出所有预设，支持创建、复制、删除、重命名、排序、应用预设，
/// 以及保存/重置 Mod 偏好、启动 Elevator 与切换自动同步。
/// </summary>
public partial class PresetViewModel
    : ObservableRecipient, INavigationAware
{
    [Inject]
    public partial ILanguageLocalizer Localizer { get; set; }

    /// <summary>Elevator 服务，负责启动游戏内 Mod 同步工具。</summary>
    [Inject]
    public partial ElevatorService ElevatorService { get; set; }
    /// <summary>忙碌状态服务。</summary>
    [Inject]
    public partial BusyService BusyService { get; set; }
    /// <summary>角色皮肤服务。</summary>
    [Inject]
    public partial CharacterSkinService CharacterSkinService { get; set; }
    /// <summary>窗口管理服务。</summary>
    [Inject]
    public partial IWindowManagerService WindowManagerService { get; set; }
    /// <summary>Mod 管理服务。</summary>
    [Inject]
    public partial ISkinManagerService SkinManagerService { get; set; }
    /// <summary>预设服务，负责预设的持久化与操作。</summary>
    [Inject]
    public partial ModPresetService ModPresetService { get; set; }
    /// <summary>用户偏好服务，负责 Mod 偏好的保存与应用。</summary>
    [Inject]
    public partial UserPreferencesService UserPreferencesService { get; set; }
    /// <summary>通知管理器。</summary>
    [Inject]
    public partial NotificationManager NotificationManager { get; set; }
    /// <summary>游戏数据服务。</summary>
    [Inject]
    public partial IGameService GameService { get; set; }
    /// <summary>导航服务。</summary>
    [Inject]
    public partial INavigationService NavigationService { get; set; }
    /// <summary>日志记录器。</summary>
    [Inject]
    public partial ILogger<PresetViewModel> Logger { get; set; }
    /// <summary>本地设置服务，用于读写自动同步开关。</summary>
    [Inject]
    public partial ILocalSettingsService LocalSettingsService { get; set; }
    /// <summary>预设处理服务，用于保存/应用当前激活的 Mod 偏好。</summary>
    [Inject]
    public partial ModPresetHandlerService ModPresetHandlerService { get; set; }
    /// <summary>Mod 随机化服务。</summary>
    [Inject]
    public partial ModRandomizationService ModRandomizationService { get; set; }

    /// <summary>UI 线程调度接缝。</summary>
    [Inject]
    public partial IUiDispatcher UiDispatcher { get; set; }


    /// <summary>是否正在处理中；变化时刷新所有相关命令的可执行状态。</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreatePresetCommand), nameof(DeletePresetCommand), nameof(ApplyPresetCommand),
        nameof(DuplicatePresetCommand), nameof(RenamePresetCommand), nameof(ReorderPresetsCommand),
        nameof(SaveActivePreferencesCommand), nameof(ApplyPresetCommand), nameof(NavigateToPresetDetailsCommand),
        nameof(ToggleAutoSyncCommand))]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    public partial bool IsBusy { get; set; }

    /// <summary>是否空闲，供命令的 CanExecute 使用。</summary>
    public bool IsNotBusy => !IsBusy;


    /// <summary>当前所有预设的视图模型集合。</summary>
    [ObservableProperty]
    public partial ObservableCollection<ModPresetVm> Presets { get; set; } = new();

    /// <summary>新建预设时输入的名称。</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreatePresetCommand))]
    public partial string NewPresetNameInput { get; set; } = string.Empty;

    /// <summary>是否创建空预设（不包含当前已启用的 Mod）。</summary>
    [ObservableProperty]
    public partial bool CreateEmptyPresetInput { get; set; }

    /// <summary>是否显示手动控制区域。</summary>
    [ObservableProperty]
    public partial bool ShowManualControls { get; set; }

    /// <summary>Elevator 是否正在运行。</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ToggleAutoSyncCommand))]
    public partial bool ElevatorIsRunning { get; set; }

    /// <summary>是否自动同步 3DMigoto 配置。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AutoSync3DMigotoConfigIsDisabled))]
    public partial bool AutoSync3DMigotoConfig { get; set; }

    /// <summary>自动同步开关是否处于不可用状态（即未开启）。</summary>
    public bool AutoSync3DMigotoConfigIsDisabled => !AutoSync3DMigotoConfig;

    /// <summary>重置偏好时是否只处理已启用的 Mod。</summary>
    [ObservableProperty]
    public partial bool ResetOnlyEnabledMods { get; set; } = true;
    /// <summary>重置偏好时是否同时清除 3DMigoto 的 ini 配置。</summary>
    [ObservableProperty]
    public partial bool AlsoReset3DmigotoConfig { get; set; } = true;

    // 名称非空且不与现有预设重名时才允许创建
    private bool CanCreatePreset()
    {
        return !IsBusy &&
               !NewPresetNameInput.IsNullOrEmpty() &&
               Presets.All(p => !p.Name.Trim().Equals(NewPresetNameInput.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>根据输入名称创建新预设，可选择仅包含空列表或包含当前已启用的 Mod。</summary>
    [RelayCommand(CanExecute = nameof(CanCreatePreset))]
    private async Task CreatePreset()
    {
        IsBusy = true;
        try
        {
            // 开启自动同步时，先刷新游戏内 Mod 状态，确保保存的偏好是最新的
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
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToCreatePreset", "Failed to create preset"), e.Message, TimeSpan.FromSeconds(5));
        }

        ReloadPresets();
        NewPresetNameInput = string.Empty;
        CreateEmptyPresetInput = false;
        IsBusy = false;
    }

    private bool CanDuplicatePreset() => !IsBusy;

    /// <summary>复制指定预设（包括其所有 Mod 条目）。</summary>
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
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToDuplicatePreset", "Failed to duplicate preset"), e.Message, TimeSpan.FromSeconds(5));
        }

        ReloadPresets();
        IsBusy = false;
    }

    private bool CanDeletePreset() => !IsBusy;

    /// <summary>删除指定预设。</summary>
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
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToDeletePreset", "Failed to delete preset"), e.Message, TimeSpan.FromSeconds(5));
        }

        ReloadPresets();
        IsBusy = false;
    }


    private bool CanApplyPreset() => !IsBusy;

    /// <summary>
    /// 应用指定预设：写入 Mod 启用状态与偏好，并在开启自动同步时与游戏内状态进行多次同步。
    /// </summary>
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


                // 第一轮：刷新游戏内 Mod，空预设无需等待
                if (CanAutoSync())
                {
                    await ElevatorService.RefreshGenshinMods().ConfigureAwait(false);
                    if (preset.Mods.Count == 0)
                        return;
                    await Task.Delay(5000).ConfigureAwait(false);
                    await UserPreferencesService.SetModPreferencesAsync().ConfigureAwait(false);
                }


                // 第二轮：等待用户在游戏中手动修改 ini 后再保存一次
                if (CanAutoSync())
                {
                    //await ElevatorService.RefreshGenshinMods().ConfigureAwait(false); // Wait and check for changes timout 5 seconds
                    //await Task.Delay(5000).ConfigureAwait(false);
                    await ElevatorService.RefreshAndWaitForUserIniChangesAsync().ConfigureAwait(false);
                    await Task.Delay(1000).ConfigureAwait(false);
                    await UserPreferencesService.SetModPreferencesAsync().ConfigureAwait(false);
                }


                // 第三轮：最后一次刷新，使游戏内状态与预设保持一致
                if (CanAutoSync())
                {
                    await Task.Delay(2000).ConfigureAwait(false);
                    await ElevatorService.RefreshGenshinMods().ConfigureAwait(false);
                }
            });

            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/PresetApplied", "Preset applied"), $"Preset '{preset.Name}' has been applied",
                TimeSpan.FromSeconds(5));
        }
        catch (Exception e)
        {
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToApplyPreset", "Failed to apply preset"), e.Message, TimeSpan.FromSeconds(5));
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

    /// <summary>将预设重命名为用户输入的新名称。</summary>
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
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToRenamePreset", "Failed to rename preset"), e.Message, TimeSpan.FromSeconds(5));
        }

        ReloadPresets();
        IsBusy = false;
    }

    /// <summary>将当前列表顺序保存为预设的持久化排序。</summary>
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
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToSavePresetOrder", "Failed to save preset order"), e.Message, TimeSpan.FromSeconds(5));
        }

        ReloadPresets();
        IsBusy = false;
    }

    /// <summary>保存当前已启用 Mod 的偏好设置。</summary>
    [RelayCommand(CanExecute = nameof(IsNotBusy))]
    private async Task SaveActivePreferences()
    {
        using var _ = StartBusy();

        var result = await Task.Run(() => ModPresetHandlerService.SaveActiveModPreferencesAsync());

        if (result.HasNotification)
            NotificationManager.ShowNotification(result.Notification);
    }

    /// <summary>应用已保存的 Mod 偏好设置。</summary>
    [RelayCommand(CanExecute = nameof(IsNotBusy))]
    private async Task ApplySavedModPreferences()
    {
        using var _ = StartBusy();

        var result = await Task.Run(() => ModPresetHandlerService.ApplyActiveModPreferencesAsync());

        if (result.HasNotification)
            NotificationManager.ShowNotification(result.Notification);
    }

    /// <summary>切换指定预设的只读状态。</summary>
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
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToToggleReadOnly", "Failed to toggle read only"), e.Message, TimeSpan.FromSeconds(5));
        }

        ReloadPresets();
    }

    /// <summary>打开 Mod 随机化对话框。</summary>
    [RelayCommand]
    private Task RandomizeMods() => ModRandomizationService.ShowRandomizeModsDialog();


    /// <summary>启动 Elevator，并根据运行状态与设置同步自动同步开关。</summary>
    [RelayCommand]
    private async Task StartElevator()
    {
        IsBusy = true;

        try
        {
            var isStarted = await Task.Run(() => ElevatorService.StartElevator());

            if (!isStarted)
                NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToStartElevator", "Failed to start elevator"),
                    Localizer.GetLocalizedStringOrDefault("/Notifications/ElevatorFailedToStart", "Elevator failed to start"),
                    TimeSpan.FromSeconds(5));

            AutoSync3DMigotoConfig = ElevatorService.ElevatorStatus == ElevatorStatus.Running &&
                                     (await LocalSettingsService.ReadOrCreateSettingAsync<ModPresetSettings>(
                                         ModPresetSettings.Key)).AutoSyncMods;
        }
        catch (Exception e)
        {
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToStartElevator", "Failed to start elevator"), e.Message, TimeSpan.FromSeconds(5));
        }

        IsBusy = false;
    }

    /// <summary>重置 Mod 偏好，可选择是否仅处理已启用的 Mod 以及是否同时清除 3DMigoto 配置。</summary>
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

                NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ModPreferencesReset", "Mod preferences reset"),
                    $"Mod preferences have been removed{(AlsoReset3DmigotoConfig ? $" and {Constants.UserIniFileName} have been cleared" : "")}",
                    TimeSpan.FromSeconds(5));
            });
        }
        catch (Exception e)
        {
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToResetModPreferences", "Failed to reset mod preferences"), e.Message,
                TimeSpan.FromSeconds(5));
        }
    }


    /// <summary>导航到指定预设的详情页。</summary>
    [RelayCommand(CanExecute = nameof(IsNotBusy))]
    private void NavigateToPresetDetails(ModPresetVm? modPresetVm)
    {
        if (modPresetVm is null)
            return;

        NavigationService.NavigateTo(typeof(PresetDetailsViewModel).FullName!,
            new PresetDetailsNavigationParameter(modPresetVm.Name));
    }


    // 仅在 Elevator 运行且不忙时允许切换自动同步
    private bool CanToggleAutoSync()
    {
        return ElevatorIsRunning && IsNotBusy;
    }

    /// <summary>切换自动同步 3DMigoto 配置，并持久化到本地设置。</summary>
    [RelayCommand(CanExecute = nameof(CanToggleAutoSync))]
    private async Task ToggleAutoSync()
    {
        AutoSync3DMigotoConfig = !AutoSync3DMigotoConfig;

        var settings = await LocalSettingsService.ReadOrCreateSettingAsync<ModPresetSettings>(ModPresetSettings.Key);
        settings.AutoSyncMods = AutoSync3DMigotoConfig;
        await LocalSettingsService.SaveSettingAsync(ModPresetSettings.Key, settings);
    }

    /// <summary>进入页面时加载预设、订阅 Elevator 状态变化并初始化自动同步开关。</summary>
    public async Task OnNavigatedToAsync(object parameter)
    {
        ReloadPresets();
        ElevatorService.PropertyChanged += ElevatorStatusChangedHandler;
        ElevatorService.CheckStatus();
        ElevatorIsRunning = ElevatorService.ElevatorStatus == ElevatorStatus.Running;

        AutoSync3DMigotoConfig = ElevatorService.ElevatorStatus == ElevatorStatus.Running &&
                                 (await LocalSettingsService.ReadOrCreateSettingAsync<ModPresetSettings>(
                                     ModPresetSettings.Key)).AutoSyncMods;
    }

    // Elevator 状态变化可能来自后台线程，需切回 UI 线程更新绑定属性
    private void ElevatorStatusChangedHandler(object? o, PropertyChangedEventArgs propertyChangedEventArgs)
    {
        UiDispatcher.TryEnqueue(() =>
            ElevatorIsRunning = ElevatorService.ElevatorStatus == ElevatorStatus.Running);
    }

    /// <summary>离开页面时取消对 Elevator 状态变化的订阅，避免内存泄漏。</summary>
    public void OnNavigatedFrom()
    {
        ElevatorService.PropertyChanged -= ElevatorStatusChangedHandler;
    }

    // 按预设 Index 升序重建列表，并为每个预设注入所需命令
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

    /// <summary>一次性操作令牌，释放时自动结束忙碌状态。</summary>
    public sealed class StartOperation(Action setIsDone) : IDisposable
    {
        /// <summary>结束忙碌状态。</summary>
        public void Dispose()
        {
            setIsDone();
        }
    }

    // 开始忙碌状态，配合 using 在作用域结束时自动复位
    private StartOperation StartBusy()
    {
        IsBusy = true;
        return new StartOperation(() => IsBusy = false);
    }

    // 需同时满足：Elevator 运行中、用户开启了自动同步、且当前状态确为 Running
    private bool CanAutoSync()
    {
        return ElevatorIsRunning && AutoSync3DMigotoConfig && ElevatorService.ElevatorStatus == ElevatorStatus.Running;
    }
}

/// <summary>预设列表中单个预设的视图模型，包含重命名与操作命令。</summary>
public partial class ModPresetVm : ObservableObject
{
    /// <summary>根据预设数据创建视图模型，并构建其 Mod 条目集合。</summary>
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

    /// <summary>预设名称。</summary>
    public string Name { get; }
    /// <summary>预设包含的 Mod 数量。</summary>
    public int EnabledModsCount { get; set; }

    /// <summary>预设创建时间。</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>预设包含的 Mod 条目。</summary>
    public ObservableCollection<ModPresetEntryVm> Mods { get; } = new();

    /// <summary>重命名输入框内容。</summary>
    [ObservableProperty]
    public partial string NameInput { get; set; } = string.Empty;

    /// <summary>是否处于重命名编辑状态。</summary>
    [ObservableProperty]
    public partial bool IsEditingName { get; set; }

    /// <summary>重命名按钮文本（“重命名”/“保存新名称”）。</summary>
    [ObservableProperty]
    public partial string RenameButtonText { get; set; } = RenameText;
    /// <summary>预设是否只读。</summary>
    [ObservableProperty]
    public partial bool IsReadOnly { get; set; }

    /// <summary>在“重命名”与“确认”两种状态间切换，确认时提交重命名。</summary>
    [RelayCommand]
    private async Task StartEditingName()
    {
        if (IsEditingName && RenameButtonText == ConfirmText)
        {
            // 名称为空或未改变时直接退出编辑状态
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

        // 退出编辑状态并恢复原名称
        void ResetInput()
        {
            NameInput = Name;
            IsEditingName = false;
            RenameButtonText = RenameText;
        }
    }

    /// <summary>切换只读状态的命令。</summary>
    public required IAsyncRelayCommand ToggleReadOnlyCommand { get; init; }
    /// <summary>重命名预设的命令。</summary>
    public required IAsyncRelayCommand RenamePresetCommand { get; init; }
    /// <summary>复制预设的命令。</summary>
    public required IAsyncRelayCommand DuplicatePresetCommand { get; init; }
    /// <summary>删除预设的命令。</summary>
    public required IAsyncRelayCommand DeletePresetCommand { get; init; }
    /// <summary>应用预设的命令。</summary>
    public required IAsyncRelayCommand ApplyPresetCommand { get; init; }
    /// <summary>导航到预设详情页的命令。</summary>
    public required IRelayCommand NavigateToPresetDetailsCommand { get; init; }

    private const string RenameText = "Rename";
    private const string ConfirmText = "Save New Name";
}

/// <summary>预设中单个 Mod 条目的视图模型。</summary>
public partial class ModPresetEntryVm : ObservableObject
{
    /// <summary>根据预设条目数据创建视图模型。</summary>
    public ModPresetEntryVm(ModPresetEntry modEntry)
    {
        ModId = modEntry.ModId;
        // 优先使用自定义名称
        Name = modEntry.CustomName ?? modEntry.Name;
        IsMissing = modEntry.IsMissing;
        FullPath = modEntry.FullPath;
        // 未记录添加时间时使用最小时间，保证排序时排在最后
        AddedAt = modEntry.AddedAt ?? DateTime.MinValue;
        SourceUrl = modEntry.SourceUrl;
    }

    /// <summary>Mod 的 Id。</summary>
    [ObservableProperty]
    public partial Guid ModId { get; set; }

    /// <summary>Mod 显示名称。</summary>
    [ObservableProperty]
    public partial string Name { get; set; }

    /// <summary>Mod 的完整路径。</summary>
    [ObservableProperty]
    public partial string FullPath { get; set; }

    /// <summary>Mod 是否已丢失（磁盘上不存在）。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotMissing))]
    public partial bool IsMissing { get; set; }

    /// <summary>Mod 是否存在。</summary>
    public bool IsNotMissing => !IsMissing;

    /// <summary>Mod 添加到预设的时间。</summary>
    [ObservableProperty]
    public partial DateTime AddedAt { get; set; }

    /// <summary>Mod 的来源链接。</summary>
    [ObservableProperty]
    public partial Uri? SourceUrl { get; set; }
}