using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI;
using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.Services;
using JASM.ModManager.Core.Services.ModPresetService;
using JASM.ModManager.Core.Services.ModPresetService.Models;
using JASM.ModManager.WinUI.Contracts.Services;
using JASM.ModManager.WinUI.Contracts.ViewModels;
using JASM.ModManager.WinUI.Helpers;
using JASM.ModManager.WinUI.Services;
using JASM.ModManager.WinUI.Services.AppManagement;
using JASM.ModManager.WinUI.Services.Notifications;
using JASM.ModManager.WinUI.ViewModels.CharacterDetailsViewModels;
using JASM.ModManager.WinUI.Views;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System.Collections.ObjectModel;

namespace JASM.ModManager.WinUI.ViewModels;

/// <summary>
/// 预设详情页视图模型：展示预设中包含的 Mod，支持搜索、跳转到 Mod 详情、移除 Mod、
/// 添加 Mod、替换丢失的 Mod 以及保存 Mod 偏好。
/// </summary>
public sealed partial class PresetDetailsViewModel
    : ObservableRecipient, INavigationAware
{
    [Inject]
    public partial ILanguageLocalizer Localizer { get; set; }

    /// <summary>图片处理服务，用于提供占位图。</summary>
    [Inject]
    public partial ImageHandlerService ImageHandlerService { get; set; }
    /// <summary>Mod 管理服务，用于按 Id 查找 Mod。</summary>
    [Inject]
    public partial ISkinManagerService SkinManagerService { get; set; }
    /// <summary>导航服务。</summary>
    [Inject]
    public partial INavigationService NavigationService { get; set; }
    /// <summary>预设服务，负责预设与预设条目的增删改查。</summary>
    [Inject]
    public partial ModPresetService ModPresetService { get; set; }
    /// <summary>通知管理器。</summary>
    [Inject]
    public partial NotificationManager NotificationManager { get; set; }
    /// <summary>窗口管理服务，用于创建 Mod 选择窗口。</summary>
    [Inject]
    public partial IWindowManagerService WindowManagerService { get; set; }
    /// <summary>忙碌状态服务，用于在主窗口繁忙时加锁。</summary>
    [Inject]
    public partial BusyService BusyService { get; set; }
    /// <summary>Elevator 服务，用于等待游戏内 Mod 状态同步。</summary>
    [Inject]
    public partial ElevatorService ElevatorService { get; set; }
    /// <summary>用户偏好服务，用于保存 Mod 的偏好设置。</summary>
    [Inject]
    public partial UserPreferencesService UserPreferencesService { get; set; }

    /// <summary>UI 线程调度接缝。</summary>
    [Inject]
    public partial IUiDispatcher UiDispatcher { get; set; }

    // Mod 选择窗口的标识键，用于避免重复创建同一窗口
    private const string SelectModsWindowKey = "SelectModsWindow";

    // 逐条读取 Mod 设置时的并发上限，避免同时打开过多文件句柄
    private const int MaxSettingsReadConcurrency = 8;

    private CancellationTokenSource? _cancellationTokenSource;

    /// <summary>是否正在处理中；变化时刷新相关命令的可执行状态。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    [NotifyCanExecuteChangedFor(nameof(RemoveModFromPresetCommand), nameof(NavigateToModCommand),
        nameof(AddModsToPresetCommand), nameof(ReadAndSavePreferencesCommand))]
    public partial bool IsBusy { get; set; }

    /// <summary>是否空闲，供命令的 CanExecute 使用。</summary>
    public bool IsNotBusy => !IsBusy;

    /// <summary>当前预设名称；变化时同步刷新页面标题。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GetPageTitle))]
    public partial string PresetName { get; set; } = string.Empty;

    /// <summary>当前搜索文本。</summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary>页面标题，包含预设名、Mod 数量与只读标记。</summary>
    public string GetPageTitle => GetPageTiltFunc();

    // 未经过滤的完整条目列表，用于搜索时重建显示集合
    private List<ModPresetEntryDetailedVm> _backendModEntries = new();
    /// <summary>界面绑定的预设条目集合（可能已被搜索过滤）。</summary>
    public ObservableCollection<ModPresetEntryDetailedVm> ModEntries { get; } = new();


    // 拼接页面标题，例如 “Preset Details: xxx (3 mods) (Read-Only)”
    private string GetPageTiltFunc()
    {
        var preset = ModPresetService.GetPresets().FirstOrDefault(p => p.Name == PresetName);

        var modCountText = Localizer.GetFormattedStringOrDefault("/Dialogs/ModCount", "{0} mods",
            preset?.Mods.Count ?? 0);

        var isReadOnly = preset?.IsReadOnly ?? false;

        var readOnlyText = isReadOnly
            ? Localizer.GetLocalizedStringOrDefault("/Dialogs/ReadOnlySuffix", " (Read-Only)")
            : string.Empty;

        return Localizer.GetFormattedStringOrDefault("/Dialogs/PresetDetailsTitle",
            "Preset Details: {0} ({1}){2}", PresetName, modCountText, readOnlyText);
    }

    /// <summary>
    /// 导航到本页面时重新加载预设，并构建条目列表（丢失的 Mod 使用占位图）。
    /// </summary>
    /// <param name="parameter">必须是 <see cref="PresetDetailsNavigationParameter"/>。</param>
    public async Task OnNavigatedToAsync(object parameter)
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

            // 每个条目都需要读取一次 Mod 设置文件，放到后台线程并行完成后
            // 再一次性挂到 UI 集合，避免在 UI 线程上做 N 次磁盘往返。
            var entries = await Task.Run(async () =>
            {
                var sortedEntries = SortDefaultOrder(preset.Mods).ToArray();
                var built = new ModPresetEntryDetailedVm[sortedEntries.Length];
                var readFailed = 0;

                // 命令由源生成器惰性创建，先在此单线程取出，避免并行循环中重复构造
                var navigateToModCommand = NavigateToModCommand;
                var removeModFromPresetCommand = RemoveModFromPresetCommand;
                var replaceMissingModCommand = ReplaceMissingModCommand;
                var readAndSavePreferencesCommand = ReadAndSavePreferencesCommand;

                await Parallel.ForEachAsync(
                    Enumerable.Range(0, sortedEntries.Length),
                    new ParallelOptions { MaxDegreeOfParallelism = MaxSettingsReadConcurrency },
                    async (index, _) =>
                    {
                        var modPresetEntry = sortedEntries[index];
                        var characterSkinEntry = SkinManagerService.GetModEntryById(modPresetEntry.ModId);

                        // Mod 已不存在（丢失）时仍展示条目，以便用户移除或替换
                        if (characterSkinEntry is null)
                        {
                            built[index] = new ModPresetEntryDetailedVm(modPresetEntry,
                                ImageHandlerService.PlaceholderImageUri)
                            {
                                NavigateToModCommand = navigateToModCommand,
                                RemoveModFromPresetCommand = removeModFromPresetCommand,
                                ReplaceMissingModCommand = replaceMissingModCommand,
                                ReadAndSavePreferencesCommand = readAndSavePreferencesCommand
                            };
                            return;
                        }

                        var modSettings = await characterSkinEntry.Mod.Settings
                            .TryReadSettingsAsync(cancellationToken: ct).ConfigureAwait(false);

                        if (modSettings is null)
                        {
                            Interlocked.Exchange(ref readFailed, 1);
                            return;
                        }

                        var presetModEntryVm = new ModPresetEntryDetailedVm(modPresetEntry,
                                modSettings.ImagePath ?? ImageHandlerService.PlaceholderImageUri)
                        {
                            NavigateToModCommand = navigateToModCommand,
                            RemoveModFromPresetCommand = removeModFromPresetCommand,
                            ReplaceMissingModCommand = replaceMissingModCommand,
                            ReadAndSavePreferencesCommand = readAndSavePreferencesCommand
                        }
                            .WithModdableObject(characterSkinEntry.ModList.Character);

                        if (modSettings.ModUrl is not null && presetModEntryVm.SourceUrl is null)
                        {
                            presetModEntryVm.SourceUrl = modSettings.ModUrl;
                        }

                        built[index] = presetModEntryVm;
                    }).ConfigureAwait(false);

                return readFailed == 0 ? built : null;
            }, ct);

            if (entries is null)
            {
                ErrorNavigateBack(); //TODO:
                return;
            }

            ModEntries.AddRange(entries);
            _backendModEntries.AddRange(ModEntries);
            // 加载完成后释放 CTS，避免继续持有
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


    /// <summary>导航到该 Mod 所属对象的详情页。</summary>
    [RelayCommand(CanExecute = nameof(IsNotBusy))]
    private void NavigateToMod(ModPresetEntryDetailedVm? vm)
    {
        if (vm is null || !vm.HasConnectedCharacter)
            return;

        IsBusy = true;
        NavigationService.NavigateTo(typeof(CharacterDetailsViewModel).FullName!, vm.ModdableObject);
    }

    /// <summary>从当前预设中移除指定 Mod 条目。</summary>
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

            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ModRemovedFromPreset", "Mod removed from preset"),
                $"Removed {(modPresetEntryVm.IsMissing ? "missing" : "")} mod '{modPresetEntryVm.Name}' from preset {PresetName}",
                null);
        }
        catch (Exception e)
        {
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToRemoveModFromPreset", "Failed to remove mod from preset"), e.Message, null);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>弹出 Mod 选择窗口，将选中的 Mod 添加到当前预设。</summary>
    [RelayCommand(CanExecute = nameof(IsNotBusy))]
    private async Task AddModsToPreset()
    {
        // 打开选择窗口期间锁住主窗口，避免用户重复操作
        var mainWindowLock = BusyService.SetMainWindowBusy();
        try
        {
            IsBusy = true;
            var presetModIds = ModEntries.Select(m => m.ModId).ToList();
            // 已在预设中的 Mod 不再可选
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

            // 新添加的条目插入到列表顶部
            ModEntries.Insert(0, modEntryVm);
            _backendModEntries.Insert(0, modEntryVm);

            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ModAddedToPreset", "Mod added to preset"),
                $"Added mod '{modEntryVm.Name}' to preset {PresetName}",
                null);
        }
        catch (Exception e)
        {
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToAddModToPreset", "Failed to add mod to preset"), e.Message, null);
        }
        finally
        {
            mainWindowLock.Dispose();
            IsBusy = false;
        }
    }


    // 仅丢失的 Mod 条目才允许替换
    private bool CanReplaceMissingMod(ModPresetEntryDetailedVm? vm) => vm is not null && vm.IsMissing && IsNotBusy;

    /// <summary>为丢失的 Mod 条目选择新的 Mod 并替换。</summary>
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


            // 先添加新条目再删除旧条目，避免预设中条目序号发生变化
            await Task.Run(() => ModPresetService.DeleteModEntryAsync(PresetName, vm.ModId));

            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ModAddedToPreset", "Mod added to preset"),
                $"Added mod '{modEntryVm.Name}' to preset {PresetName}",
                null);
        }
        catch (Exception e)
        {
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToAddModToPreset", "Failed to add mod to preset"), e.Message, null);
        }
        finally
        {
            mainWindowLock.Dispose();
            IsBusy = false;
        }
    }

    // 只有存在且未丢失的 Mod 才能读取/保存偏好
    private bool CanReadAndSavePreferences(ModPresetEntryDetailedVm? vm) =>
        vm is not null && IsNotBusy && vm.IsNotMissing;

    /// <summary>从游戏当前状态读取该 Mod 的偏好设置，并写回预设条目。</summary>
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
                // Elevator 运行时需先等待用户对 ini 的修改写入磁盘
                if (ElevatorService.ElevatorStatus == ElevatorStatus.Running)
                    await ElevatorService.RefreshAndWaitForUserIniChangesAsync().ConfigureAwait(false);

                await UserPreferencesService.SaveModPreferencesAsync(presetEntryDetailedVm.ModId)
                    .ConfigureAwait(false);

                var modEntry = await ModPresetService.UpdateModEntry(PresetName, presetEntryDetailedVm.ModId)
                    .ConfigureAwait(false);

                return await CreateModEntryVm(modEntry).ConfigureAwait(false);
            });

            // 就地替换条目，保持列表位置不变
            var index = ModEntries.IndexOf(presetEntryDetailedVm);
            ModEntries[index] = updatedModEntry;

            var backendIndex = _backendModEntries.IndexOf(presetEntryDetailedVm);
            _backendModEntries[backendIndex] = updatedModEntry;


            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/PreferencesSavedForMod", "Preferences saved for mod"),
                $"Preferences saved successfully for mod {presetEntryDetailedVm.Name}", null);
        }
        catch (Exception e)
        {
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToSaveModPreferences", "Failed to save mod preferences"), e.Message, null);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// 根据搜索文本过滤条目：同时匹配 Mod 名称与角色名称。
    /// 文本为空时恢复完整列表。
    /// </summary>
    /// <param name="searchText">搜索文本。</param>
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


    // 创建并显示单选模式的 Mod 选择窗口，等待用户选择结果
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
            Title = Localizer.GetLocalizedStringOrDefault("/Dialogs/SelectMods", "Select Mods"),
            Content = modSelector,
            Width = 1200,
            Height = 750,
            MinHeight = 415,
            MinWidth = 1024
        };

        // 选择器请求关闭时同步关闭宿主窗口
        modSelector.CloseRequested += (_, _) => { window.Close(); };

        WindowManagerService.CreateWindow(window, SelectModsWindowKey);

        return await task.ConfigureAwait(false);
    }

    /// <summary>离开页面时取消仍在进行的加载操作。</summary>
    public void OnNavigatedFrom()
    {
        _cancellationTokenSource?.Cancel();
    }


    // 页面参数无效或数据缺失时，稍后回退到预设列表页并清理回退栈
    private void ErrorNavigateBack()
    {
        UiDispatcher.EnqueueAsync(async () =>
        {
            // 延迟以避开页面导航/加载尚未完成时的冲突
            await Task.Delay(500);
            NavigationService.NavigateTo(typeof(PresetViewModel).FullName!);
            NavigationService.ClearBackStack(2);
        });
    }

    // 根据预设条目构建界面条目视图模型；Mod 不存在时使用占位图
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

    // 默认排序：丢失的 Mod 优先（方便处理），其次按添加时间倒序，最后按名称
    private IEnumerable<ModPresetEntry> SortDefaultOrder(IEnumerable<ModPresetEntry> modPresetEntries) =>
        modPresetEntries.OrderByDescending(m => m.IsMissing).ThenByDescending(m => m.AddedAt).ThenBy(m => m.CustomName);
}

/// <summary>导航到预设详情页时传递的参数。</summary>
/// <param name="PresetName">预设名称。</param>
public record PresetDetailsNavigationParameter(string PresetName);

/// <summary>预设详情页中单个 Mod 条目的视图模型，额外携带角色信息与操作命令。</summary>
public partial class ModPresetEntryDetailedVm : ModPresetEntryVm
{
    /// <summary>条目缩略图；Mod 丢失时为占位图。</summary>
    [ObservableProperty]
    public partial Uri ImageUri { get; set; }


    /// <summary>是否已关联到角色/对象且可以跳转。</summary>
    public bool HasConnectedCharacter =>
        (CharacterUri != null || CharacterName != null) && ModdableObject is not null;

    /// <summary>该 Mod 所属的可修改对象。</summary>
    public IModdableObject? ModdableObject { get; set; }

    /// <summary>角色头像。</summary>
    [ObservableProperty]
    public partial Uri? CharacterUri { get; set; }

    /// <summary>角色显示名称。</summary>
    [ObservableProperty]
    public partial string? CharacterName { get; set; }


    /// <summary>来源链接的主机名（如 gamebanana.com）。</summary>
    public string? ModUrlName => SourceUrl?.Host;

    /// <summary>是否存在来源链接。</summary>
    public bool HasSourceUrl => SourceUrl is not null;

    /// <summary>“跳转”按钮文本，根据对象分类名称拼接。</summary>
    public string GoToText => $"Go to {ModdableObject?.ModCategory.DisplayName ?? string.Empty}";

    /// <summary>使用预设条目与缩略图创建视图模型。</summary>
    public ModPresetEntryDetailedVm(ModPresetEntry modEntry, Uri imageUri) : base(modEntry)
    {
        ImageUri = imageUri;
    }

    /// <summary>关联可修改对象，并同步角色头像与名称。</summary>
    public ModPresetEntryDetailedVm WithModdableObject(IModdableObject moddableObject)
    {
        ModdableObject = moddableObject;
        CharacterUri = moddableObject.ImageUri;
        CharacterName = moddableObject.DisplayName;
        return this;
    }


    /// <summary>导航到 Mod 详情页的命令。</summary>
    public required IRelayCommand NavigateToModCommand { get; set; }
    /// <summary>从预设移除该 Mod 的命令。</summary>
    public required IAsyncRelayCommand RemoveModFromPresetCommand { get; set; }
    /// <summary>替换丢失 Mod 的命令。</summary>
    public required IAsyncRelayCommand ReplaceMissingModCommand { get; set; }
    /// <summary>读取并保存 Mod 偏好的命令。</summary>
    public required IAsyncRelayCommand ReadAndSavePreferencesCommand { get; set; }
}