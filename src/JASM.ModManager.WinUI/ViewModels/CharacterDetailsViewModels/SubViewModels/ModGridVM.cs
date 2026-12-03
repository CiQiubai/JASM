using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.WinUI;
using CommunityToolkit.WinUI.UI.Controls;
using JASM.ModManager.Core.Contracts.Entities;
using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.Entities;
using JASM.ModManager.Core.Helpers;
using JASM.ModManager.Core.Services.ModPresetService;
using JASM.ModManager.Core.Services.ModPresetService.Models;
using JASM.ModManager.WinUI.Contracts.Services;
using JASM.ModManager.WinUI.Helpers;
using JASM.ModManager.WinUI.Services.AppManagement;
using JASM.ModManager.WinUI.Services.ModHandling;
using JASM.ModManager.WinUI.Services.Notifications;
using JASM.ModManager.WinUI.Views;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Threading.Channels;
using Windows.System;
using DispatcherQueue = Microsoft.UI.Dispatching.DispatcherQueue;

namespace JASM.ModManager.WinUI.ViewModels.CharacterDetailsViewModels.SubViewModels;

/// <summary>
/// 详情页模组网格的视图模型，负责加载、排序、筛选、刷新模组列表并处理选择与切换操作。
/// </summary>
public partial class ModGridVM
    : ObservableRecipient, IRecipient<ModChangedMessage>
{
    [Inject]
    public partial ILanguageLocalizer Localizer { get; set; }

    [Inject]
    public partial ISkinManagerService SkinManagerService { get; set; }
    [Inject]
    public partial CharacterSkinService CharacterSkinService { get; set; }
    [Inject]
    public partial NotificationManager NotificationManager { get; set; }
    [Inject]
    public partial ModPresetService ModPresetService { get; set; }
    [Inject]
    public partial ILocalSettingsService LocalSettingsService { get; set; }
    [Inject]
    public partial ModNotificationManager ModNotificationManager { get; set; }
    [Inject]
    public partial ModSettingsService ModSettingsService { get; set; }
    [Inject]
    public partial IWindowManagerService WindowManagerService { get; set; }
    [Inject]
    public partial ILogger<ModGridVM> Logger { get; set; }

    private DispatcherQueue _dispatcherQueue = null!;
    private CancellationToken _navigationCt = default;
    private ICharacterModList _modList = null!;
    private ModDetailsPageContext _context = null!;
    // 串行化刷新操作，避免并发重载模组列表
    private readonly AsyncLock _modRefreshLock = new();

    /// <summary>
    /// 获取或设置忙碌状态协调器，用于标记正在执行的刷新操作。
    /// </summary>
    public BusySetter BusySetter { get; set; } = null!;

    /// <summary>
    /// 获取当前是否为降序排序。
    /// </summary>
    public bool IsDescendingSort { get; private set; } = true;

    /// <summary>
    /// 获取当前的模组排序方式。
    /// </summary>
    public ModGridSortingMethod CurrentSortingMethod { get; private set; } = new(ModRowSorter.IsEnabledSorter);


    /// <summary>
    /// 获取或设置网格是否正在加载数据。
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    public partial bool IsBusy { get; set; } = true;

    /// <summary>
    /// 获取网格是否已加载完成。
    /// </summary>
    public bool IsNotBusy => !IsBusy;

    /// <summary>
    /// 获取或设置网格的选择模式（单选或多选）。
    /// </summary>
    [ObservableProperty]
    public partial DataGridSelectionMode GridSelectionMode { get; set; } = DataGridSelectionMode.Extended;
    private bool SingleSelect => GridSelectionMode == DataGridSelectionMode.Single;

    /// <summary>
    /// 获取或设置模组文件夹名称列是否可见。
    /// </summary>
    [ObservableProperty]
    public partial bool IsModFolderNameColumnVisible { get; set; }

    /// <summary>
    /// 获取或设置是否显示“同时启用多个模组”的警告。
    /// </summary>
    [ObservableProperty]
    public partial bool ShowMultipleModsActiveWarning { get; set; }

    /// <summary>
    /// 获取网格是否已完成初始化。
    /// </summary>
    public bool IsInitialized { get; private set; }

    private List<CharacterSkinEntry> _modsBackend = [];

    /// <summary>
    /// 获取后端模组列表的副本。
    /// </summary>
    /// <returns>模组条目副本集合。</returns>
    public List<CharacterSkinEntry> GetModsBackend() => [.. _modsBackend];
    private Dictionary<Guid, ModPreset[]> _modToPresetMapping = [];
    private readonly List<ModRowVM> _gridModsBackend = [];

    /// <summary>
    /// 获取网格模组列表的副本。
    /// </summary>
    /// <returns>模组行视图模型副本集合。</returns>
    public List<ModRowVM> GetGridModsBackend() => [.. _gridModsBackend];

    /// <summary>
    /// 获取当前显示在网格中的模组集合。
    /// </summary>
    public ObservableCollection<ModRowVM> GridMods { get; } = [];

    /// <summary>
    /// 获取当前选中的模组集合。
    /// </summary>
    public ObservableCollection<ModRowVM> SelectedMods { get; } = [];

    /// <summary>
    /// 获取是否仅选中了一个模组。
    /// </summary>
    public bool IsSingleModSelected => SelectedMods.Count == 1;

    /// <summary>
    /// 获取当前对象下是否存在模组。
    /// </summary>
    public bool ModdableObjectHasAnyMods => _modsBackend.Count != 0;

    /// <summary>
    /// 获取当前对象的模组总数。
    /// </summary>
    public int TrackedMods => _modsBackend.Count;

    // 容量为 1 的通道：刷新请求密集时丢弃最旧的请求，保证 UI 线程上的刷新串行执行
    private readonly Channel<QueueRefresh> _modRefreshChannel = Channel.CreateBounded<QueueRefresh>(new BoundedChannelOptions(1)
    {
        AllowSynchronousContinuations = false,
        FullMode = BoundedChannelFullMode.DropOldest,
        SingleReader = true,
        SingleWriter = false
    });

    /// <summary>
    /// 排队中的刷新请求，可指定最短等待时间以让加载状态可见。
    /// </summary>
    /// <param name="minWaitTime">最短等待时间。</param>
    public readonly struct QueueRefresh(TimeSpan? minWaitTime = null)
    {
        /// <summary>
        /// 获取最短等待时间。
        /// </summary>
        public TimeSpan? MinWaitTime { get; } = minWaitTime;
    };

    private async Task ModRefreshLoopAsync()
    {
        // 在 UI 线程上运行；同样不能加 ConfigureAwait(false)，否则 ReloadAllModsAsync 之后的 UI 写入会跨线程
        try
        {
            await foreach (var loadModMessage in _modRefreshChannel.Reader.ReadAllAsync(CancellationToken.None))
            {
                if (_navigationCt.IsCancellationRequested)
                    break;
                try
                {
                    await ReloadAllModsAsync(loadModMessage.MinWaitTime);
                }
                catch (OperationCanceledException)
                {
                }
                catch (Exception e)
                {
                    NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ErrorRefreshingMods", "Error refreshing mods"), e.Message, null);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        // 循环由 fire-and-forget 方式启动，异常不能就此丢失
        catch (Exception e)
        {
            Logger.LogError(e, "Mod refresh loop terminated unexpectedly");
        }
        finally
        {
            // 锁必须在循环退出后才释放，否则正在执行的刷新在 Release() 时会撞上已释放的信号量
            try
            {
                _modRefreshLock.Dispose();
            }
            catch (Exception e)
            {
                Logger.LogWarning(e, "Failed to dispose mod refresh lock");
            }
        }
    }

    /// <summary>
    /// 使用页面上下文初始化网格：读取设置、加载模组、订阅事件并启动刷新循环。
    /// </summary>
    /// <param name="context">详情页共享上下文。</param>
    /// <param name="navigationCt">导航取消令牌。</param>
    public async Task InitializeAsync(ModDetailsPageContext context, CancellationToken navigationCt = default)
    {
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        _navigationCt = navigationCt;
        _context = context;
        _modList = SkinManagerService.GetCharacterModList(_context.ShownModObject);
        var settings = await LocalSettingsService.ReadCharacterDetailsSettingsAsync();
        GridSelectionMode = settings.SingleSelect ? DataGridSelectionMode.Single : DataGridSelectionMode.Extended;
        IsModFolderNameColumnVisible = settings.ModFolderNameColumnVisible;
        await InitModsAsync();
        _modList.ModsChanged += ModListOnModsChanged;
        ModNotificationManager.OnModNotification += _modNotificationManager_OnModNotification;
        Messenger.RegisterAll(this);
        _ = _dispatcherQueue.EnqueueAsync(ModRefreshLoopAsync);
        IsBusy = false;
        IsInitialized = true;
        OnInitialized?.Invoke(this, EventArgs.Empty);
    }

    private void _modNotificationManager_OnModNotification(object? sender, ModNotificationManager.ModNotificationEvent e) => QueueModRefresh();

    /// <summary>
    /// 页面离开时停止刷新循环、取消事件订阅；刷新锁由循环自行释放。
    /// </summary>
    public void OnNavigateFrom()
    {
        // 只负责通知循环退出；锁的释放在 ModRefreshLoopAsync 的 finally 中完成
        _modRefreshChannel.Writer.TryComplete();
        Messenger.UnregisterAll(this);
        _modList.ModsChanged -= ModListOnModsChanged;
        ModNotificationManager.OnModNotification -= _modNotificationManager_OnModNotification;
    }

    private async Task InitModsAsync()
    {
        GridMods.Clear();
        _gridModsBackend.Clear();
        SelectedMods.Clear();

        await Task.Run(async () =>
        {
            var refreshResult = await SkinManagerService
                .RefreshModsAsync(_context.ShownModObject.InternalName, ct: _navigationCt)
                .ConfigureAwait(false);

            await LoadModsAsync().ConfigureAwait(false);

            // 检测到重复模组时，刷新过程会自动重命名，此处汇总并提示用户
            if (refreshResult.ModsDuplicate.Any())
            {
                var message = Localizer.GetFormattedStringOrDefault("/Notifications/DuplicateModsDetectedBody",
                    "Duplicate mods were detected in {0}'s mod folder.\n", _context.ModObjectDisplayName);

                message = refreshResult.ModsDuplicate.Aggregate(message,
                    (current, duplicateMod) =>
                        current +
                        Localizer.GetFormattedStringOrDefault("/Notifications/DuplicateModRenamed",
                            "Mod: '{0}' was renamed to '{1}' to avoid conflicts.\n",
                            duplicateMod.ExistingFolderName, duplicateMod.RenamedFolderName));

                NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/DuplicateModsDetected", "Duplicate Mods Detected"),
                    message,
                    TimeSpan.FromSeconds(10));
            }
        }, _navigationCt);


        GridMods.AddRange(_gridModsBackend);
        SetModSorting(CurrentSortingMethod.SortingMethodType, IsDescendingSort);
    }

    /// <summary>
    /// 请求异步刷新模组列表；通道已满时丢弃最旧的请求。
    /// </summary>
    /// <param name="minWaitTime">刷新过程的最短持续时间。</param>
    /// <returns>请求是否成功写入队列。</returns>
    public bool QueueModRefresh(TimeSpan? minWaitTime = null) => _modRefreshChannel.Writer.TryWrite(new QueueRefresh(minWaitTime));

    /// <summary>
    /// 重新加载全部模组，并在刷新后尽量恢复原先选中的模组。
    /// </summary>
    /// <param name="minimumWaitTime">刷新过程的最短持续时间。</param>
    public async Task ReloadAllModsAsync(TimeSpan? minimumWaitTime = null)
    {
        using var __ = await ModRefreshLockAsync();
        using var _ = BusySetter.StartHardBusy();
        var waitTime = minimumWaitTime is not null ? Task.Delay(minimumWaitTime.Value, _navigationCt) : Task.CompletedTask;

        Guid? selectedModId = SelectedMods.Count == 1 ? SelectedMods.First().Id : null;

        // 暂时直接复用网格初始化逻辑
        await InitModsAsync();

        // 至少持续最短时间，让用户能看到正在刷新的状态
        await waitTime;

        if (selectedModId.HasValue && GridMods.Any(m => m.Id == selectedModId))
        {
            SetSelectedMod(selectedModId.Value);
        }
    }

    /// <summary>
    /// 切换皮肤后重新加载该皮肤对应的模组列表。
    /// </summary>
    /// <param name="context">更新后的详情页上下文。</param>
    public async Task OnChangeSkinAsync(ModDetailsPageContext context)
    {
        using var __ = await ModRefreshLockAsync();
        _context = context;
        _gridModsBackend.Clear();
        GridMods.Clear();
        SelectedMods.Clear();

        await Task.Run(LoadModsAsync, _navigationCt);

        GridMods.AddRange(_gridModsBackend);
        SetModSorting(CurrentSortingMethod.SortingMethodType, IsDescendingSort);
    }

    private bool RefreshMultipleModsActiveWarning() =>
        ShowMultipleModsActiveWarning = !_context.ShownModObject.IsMultiMod && _modsBackend.Count(m => m.IsEnabled) > 1;

    private async Task LoadModsAsync()
    {
        // 多皮肤角色只加载当前皮肤关联的模组，其余情况加载该对象的全部模组
        if (_context.IsCharacter && _context.Skins.Count > 1)
        {
            _modsBackend = await CharacterSkinService
                .GetCharacterSkinEntriesForSkinAsync(_context.SelectedSkin, useSettingsCache: true,
                    cancellationToken: _navigationCt)
                .ToListAsync().ConfigureAwait(false);
        }
        else
        {
            _modsBackend = _modList.Mods.ToList();
        }

        _modToPresetMapping = await ModPresetService
            .FindPresetsForModsAsync(_modsBackend.Select(m => m.Id))
            .ConfigureAwait(false);

        foreach (var x in _modsBackend)
        {
            _navigationCt.ThrowIfCancellationRequested();

            var modVm = await CreateModRowVM(x, _navigationCt).ConfigureAwait(false);
            _gridModsBackend.Add(modVm);
        }

        _dispatcherQueue.TryEnqueue(() =>
        {
            RefreshMultipleModsActiveWarning();
            OnModsReloaded?.Invoke(this, EventArgs.Empty);
        });
    }

    private async Task<ModRowVM> CreateModRowVM(CharacterSkinEntry characterSkinEntry,
        CancellationToken cancellationToken = default)
    {
        var skinModSettings = await characterSkinEntry.Mod.Settings.TryReadSettingsAsync(true, cancellationToken)
            .ConfigureAwait(false);

        var presetNames = _modToPresetMapping.TryGetValue(characterSkinEntry.Id, out var presets)
            ? presets.Select(p => p.Name)
            : [];

        var modNotifications = await ModNotificationManager.GetNotificationsForModAsync(characterSkinEntry.Id);

        return new ModRowVM(characterSkinEntry, skinModSettings, presetNames, modNotifications)
        {
            ToggleEnabledCommand = new AsyncRelayCommand<ModRowVM>(ToggleModAsync),
            UpdateModSettingsCommand = new AsyncRelayCommand<UpdateModSettingsArgument>(UpdateModSettingsAsync)
        };
    }

    private async Task UpdateModVmAsync(CharacterSkinEntry characterSkinEntry, bool useSettingsCache = true,
        CancellationToken cancellationToken = default)
    {
        var existingMod = _gridModsBackend.FirstOrDefault(mod => mod.Id == characterSkinEntry.Id);
        if (existingMod is null)
            throw new InvalidOperationException("Mod not found in grid mods");

        var skinModSettings = await characterSkinEntry.Mod.Settings.TryReadSettingsAsync(useSettingsCache, cancellationToken);

        var presetNames = _modToPresetMapping.TryGetValue(characterSkinEntry.Id, out var presets)
            ? presets.Select(p => p.Name)
            : [];

        var modNotifications = await ModNotificationManager.GetNotificationsForModAsync(characterSkinEntry.Id);


        existingMod.UpdateModel(characterSkinEntry, skinModSettings, presetNames, modNotifications);
    }

    /// <summary>
    /// 按搜索文本筛选可见模组，并返回筛选结果。
    /// </summary>
    /// <param name="searchText">搜索文本。</param>
    /// <returns>当前网格中显示的模组数组。</returns>
    public ModRowVM[] SearchFilterMods(string searchText)
    {
        var modsToShow = _gridModsBackend
            .Where(x => x.SearchableText.Contains(searchText, StringComparison.CurrentCultureIgnoreCase))
            .ToArray();

        var modsToHide = _gridModsBackend.Except(modsToShow).ToArray();

        foreach (var mod in modsToShow)
        {
            if (GridMods.Contains(mod))
                continue;

            GridMods.Add(mod);
        }

        foreach (var modToHide in modsToHide)
            GridMods.Remove(modToHide);

        return GridMods.ToArray();
    }

    /// <summary>
    /// 清除搜索筛选，恢复显示全部模组并尽量保持原有选中项。
    /// </summary>
    public void ResetModView()
    {
        var selectedMod = SelectedMods.FirstOrDefault();
        GridMods.Clear();
        GridMods.AddRange(_gridModsBackend);

        if (selectedMod is not null)
            SetSelectedMod(selectedMod.Id);
    }

    /// <summary>
    /// 处理模组变更消息，刷新对应行的显示数据（忽略自身发出的消息）。
    /// </summary>
    /// <param name="message">模组变更消息。</param>
    public void Receive(ModChangedMessage message)
    {
        if (message.sender == this)
            return;

        var existingMod = _gridModsBackend.FirstOrDefault(mod => mod.Id == message.SkinEntry.Id);
        if (existingMod is null)
            return;
        _ = UpdateModVmAsync(message.SkinEntry, cancellationToken: CancellationToken.None);
    }

    /// <summary>
    /// 通过触发选择事件让视图选中指定的模组。
    /// </summary>
    /// <param name="modId">要选中的模组 ID。</param>
    /// <param name="ignoreFilters">保留参数，当前不支持忽略筛选。</param>
    public void SetSelectedMod(Guid modId, bool ignoreFilters = false)
    {
        if (ignoreFilters)
            throw new NotImplementedException();

        var mod = GridMods.FirstOrDefault(x => x.Id == modId);
        if (mod is null)
            return;

        var index = GridMods.IndexOf(mod);
        SelectModEvent?.Invoke(this, new SelectModRowEventArgs(index));
    }


    private async Task ToggleModAsync(ModRowVM? modVmToToggle)
    {
        if (modVmToToggle is null)
            return;

        using var _ = BusySetter.StartSoftBusy();

        var modEntryToToggle = _modsBackend.FirstOrDefault(x => x.Id == modVmToToggle.Id);
        if (modEntryToToggle is null)
            return;

        // 单选模式下启用一个模组前需先禁用其他已启用的模组
        var otherMods = SingleSelect ? _modsBackend.Where(mod => modVmToToggle.Id != mod.Id && mod.IsEnabled).ToArray() : [];

        try
        {
            await Task.Run(() =>
            {
                try
                {
                    foreach (var skinEntry in otherMods)
                    {
                        if (skinEntry.IsEnabled)
                            _modList.DisableMod(skinEntry.Id);
                    }
                }
                catch (Exception e)
                {
                    NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/AnErrorOccuredDisablingMod", "An error occured disabling mod"), e.Message, TimeSpan.FromSeconds(5));
                }


                _modList.ToggleMod(modEntryToToggle.Id);
            }, CancellationToken.None);


            await UpdateModVmAsync(modEntryToToggle, false, CancellationToken.None);
            foreach (var otherModEntry in otherMods)
            {
                await UpdateModVmAsync(otherModEntry, false, CancellationToken.None);
                Messenger.Send(new ModChangedMessage(this, otherModEntry, null));
            }
        }
        catch (Exception e)
        {
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/AnErrorOccuredTogglingMod", "An error occured toggling mod"), e.Message, TimeSpan.FromSeconds(5));
        }

        RefreshMultipleModsActiveWarning();
        Messenger.Send(new ModChangedMessage(this, modEntryToToggle, null));
    }

    private async Task UpdateModSettingsAsync(UpdateModSettingsArgument? arg)
    {
        if (arg is null)
            return;

        var (modVm, updateSettingsRequest, messageBody) = arg;

        using var _ = BusySetter.StartSoftBusy();

        var mod = _modsBackend.FirstOrDefault(x => x.Id == modVm.Id);
        if (mod is null)
            return;


        var result = await Task.Run(
            async () => await ModSettingsService.SaveSettingsAsync(mod.Id, updateSettingsRequest, CancellationToken.None).ConfigureAwait(false),
            CancellationToken.None);

        if (result.IsError)
        {
            if (result.HasNotification)
                NotificationManager.ShowNotification(result.Notification);
            else
                NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/AnErrorOccuredSavingModSettings", "An error occured saving mod settings"), result.Exception?.ToString() ?? result.ErrorMessage ?? "",
                    TimeSpan.FromSeconds(6));
        }

        if (result.IsSuccess)
        {
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ModSettingsSaved", "Mod settings saved"), messageBody, TimeSpan.FromSeconds(3));
        }

        await UpdateModVmAsync(mod, true, CancellationToken.None);
        Messenger.Send(new ModChangedMessage(this, mod, null));
    }

    /// <summary>
    /// 更新模组设置的请求参数。
    /// </summary>
    /// <param name="ModVm">要更新设置的模组行。</param>
    /// <param name="UpdateSettingsRequest">设置更新请求。</param>
    /// <param name="MessageBody">保存成功后显示的提示内容。</param>
    public record UpdateModSettingsArgument(ModRowVM ModVm, UpdateSettingsRequest UpdateSettingsRequest, string MessageBody = "");

    /// <summary>
    /// 通过触发选择事件清除网格中的选中项（索引 -1 表示无选中）。
    /// </summary>
    public void ClearSelection() => SelectModEvent?.Invoke(this, new SelectModRowEventArgs(-1));

    /// <summary>
    /// 打开“有新模组文件可用”的窗口；窗口已存在时直接将其置于前台。
    /// </summary>
    /// <param name="modNotification">模组更新通知。</param>
    [RelayCommand]
    private async Task OpenNewModsWindowAsync(object? modNotification)
    {
        if (modNotification is not ModRowVM_ModNotificationVM notification)
        {
            Logger.LogWarning("OpenNewModsWindowAsync called with null modModel.");
            return;
        }

        var skinEntry = _modList.Mods.FirstOrDefault(mod => mod.Id == notification.ModId);

        if (skinEntry is null)
        {
            return;
        }

        var existingWindow = WindowManagerService.GetWindow(notification.Id);
        if (existingWindow is not null)
        {
#pragma warning disable CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
            Task.Run(async () =>
#pragma warning restore CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
            {
                await Task.Delay(100);
                existingWindow.BringToFront();
            });
            return;
        }


        var modWindow = new ModUpdateAvailableWindow(notification.Id)
        {
            Title = Localizer.GetFormattedStringOrDefault("/Dialogs/NewModFilesAvailableTitle",
                "New Mod Files Available: {0}",
                ModFolderHelpers.GetFolderNameWithoutDisabledPrefix(skinEntry.Mod.Name))
        };
        WindowManagerService.CreateWindow(modWindow, identifier: notification.Id);
        await Task.Delay(100);
        modWindow.BringToFront();
    }

    // 模组文件夹被外部修改时提示并排队刷新（初始化完成前忽略）
    private void ModListOnModsChanged(object? sender, ModFolderChangedArgs e)
    {
        if (!IsInitialized)
            return;

        NotificationManager.ShowNotification(
            $"Folder Activity Detected in {_context.ShownModObject.DisplayName}'s Mod Folder",
            Localizer.GetLocalizedStringOrDefault("/Notifications/FilesFoldersWereChangedInTheCharactersModFolderAndModsHaveBe", "Files/Folders were changed in the characters mod folder and mods have been refreshed."),
            TimeSpan.FromSeconds(5));


        QueueModRefresh();
    }


    // 仅供代码隐藏（code behind）使用
    // 与我尝试的 MVVM 相悖，但这是从视图获取选中模组的唯一办法
    // DataGrid 在这方面限制很多，因此由它负责选中，视图模型只负责监听
    /// <summary>
    /// 同步网格的选中项变化并通知订阅者。
    /// </summary>
    /// <param name="selectedMods">新增选中的模组。</param>
    /// <param name="removedMods">取消选中的模组。</param>
    public void SelectionChanged_EventHandler(ICollection<ModRowVM> selectedMods, ICollection<ModRowVM> removedMods)
    {
        var anyChanges = false;
        if (selectedMods.Any())
        {
            foreach (var mod in selectedMods)
            {
                if (!SelectedMods.Contains(mod))
                {
                    SelectedMods.Add(mod);
                    anyChanges = true;
                }
            }
        }

        if (removedMods.Any())
        {
            foreach (var mod in removedMods)
            {
                if (SelectedMods.Contains(mod))
                {
                    SelectedMods.Remove(mod);
                    anyChanges = true;
                }
            }
        }

        if (anyChanges)
        {
            OnPropertyChanged(nameof(IsSingleModSelected));
            OnModsSelected?.Invoke(this, new ModRowSelectedEventArgs(SelectedMods));
        }
    }

    // 仅供代码隐藏（code behind）使用
    public async Task OnKeyDown_EventHandlerAsync(VirtualKey key)
    {
        if (BusySetter.IsHardBusy)
            return;

        var selectedMods = SelectedMods.ToArray();
        if (selectedMods.Length == 0)
            return;

        if (SingleSelect && selectedMods.Length > 1)
        {
            selectedMods = selectedMods.Take(1).ToArray();
            Debugger.Break(); // TODO 处理
        }

        if (key == VirtualKey.Delete)
        {
            DeleteModKeyTriggered?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (key == VirtualKey.Space)
        {
            using var _ = BusySetter.StartSoftBusy();
            // 只要有任一模组当前不可切换，就整体放弃本次操作
            if (selectedMods.Any(m => !m.ToggleEnabledCommand.CanExecute(null)))
                return;

            foreach (var mod in selectedMods)
            {
                await mod.ToggleEnabledCommand.ExecuteAsync(mod);
            }
        }
    }

    #region Events

    /// <summary>
    /// 在选中项发生变化时触发。
    /// </summary>
    public event EventHandler<ModRowSelectedEventArgs>? OnModsSelected;

    // 由代码设置单选选中项
    /// <summary>
    /// 请求视图选中指定索引的行。
    /// </summary>
    public event EventHandler<SelectModRowEventArgs>? SelectModEvent;

    /// <summary>
    /// 在网格中按下删除键时触发。
    /// </summary>
    public event EventHandler? DeleteModKeyTriggered;

    /// <summary>
    /// 在排序方式变化时触发。
    /// </summary>
    public event EventHandler<SortEvent>? SortEvent;

    /// <summary>
    /// 在模组列表重新加载完成后触发。
    /// </summary>
    public event EventHandler? OnModsReloaded;

    /// <summary>
    /// 在网格初始化完成后触发。
    /// </summary>
    public event EventHandler? OnInitialized;

    /// <summary>
    /// 选中项变化事件的参数。
    /// </summary>
    /// <param name="mods">当前选中的模组集合。</param>
    public class ModRowSelectedEventArgs(IEnumerable<ModRowVM> mods) : EventArgs
    {
        /// <summary>
        /// 获取当前选中的模组集合。
        /// </summary>
        public ICollection<ModRowVM> Mods { get; } = mods.ToArray();
    }

    /// <summary>
    /// 请求选中指定行的参数；索引为 -1 表示清除选中。
    /// </summary>
    /// <param name="index">行索引。</param>
    public class SelectModRowEventArgs(int index) : EventArgs
    {
        /// <summary>
        /// 获取行索引。
        /// </summary>
        public int Index { get; } = index;
    }

    #endregion

    // 供父视图模型使用

    /// <summary>
    /// 设置排序方式并重新排序；非界面触发时会通知外部保存排序设置。
    /// </summary>
    /// <param name="sortColumn">排序列标识。</param>
    /// <param name="isDescending">是否降序。</param>
    /// <param name="isUiTriggered">是否由界面交互触发。</param>
    public void SetModSorting(string sortColumn, bool isDescending, bool isUiTriggered = false)
    {
        if (sortColumn.IsNullOrEmpty())
            return;

        var sorter = ModGridSortingMethod.AllSorters.FirstOrDefault(x => x.SortingMethodType == sortColumn);

        if (sorter is null)
            return;

        CurrentSortingMethod = new ModGridSortingMethod(sorter);
        IsDescendingSort = isDescending;
        SortMods();

        if (isUiTriggered == false)
            SortEvent?.Invoke(this, new SortEvent(sortColumn, isDescending));
    }

    private void SortMods()
    {
        var sortedBackendMods = CurrentSortingMethod.Sort(_gridModsBackend, IsDescendingSort).ToArray();
        _gridModsBackend.Clear();
        _gridModsBackend.AddRange(sortedBackendMods);

        var sortedVisibleMods = CurrentSortingMethod.Sort(GridMods, IsDescendingSort).ToArray();
        for (var newPosition = 0; newPosition < sortedVisibleMods.Length; newPosition++)
        {
            var mod = sortedVisibleMods[newPosition];
            var oldPosition = GridMods.IndexOf(mod);

            if (oldPosition == newPosition)
                continue;

            GridMods.Move(oldPosition, newPosition);
        }
    }

    private Task<LockReleaser> ModRefreshLockAsync() => _modRefreshLock.LockAsync(null, _navigationCt);
}

/// <summary>
/// 排序变化事件的参数。
/// </summary>
/// <param name="sortColumn">排序列标识。</param>
/// <param name="isDescending">是否降序。</param>
public class SortEvent(string sortColumn, bool isDescending) : EventArgs
{
    /// <summary>
    /// 获取排序列标识。
    /// </summary>
    public string SortColumn { get; } = sortColumn;

    /// <summary>
    /// 获取是否为降序排序。
    /// </summary>
    public bool IsDescending { get; } = isDescending;
}