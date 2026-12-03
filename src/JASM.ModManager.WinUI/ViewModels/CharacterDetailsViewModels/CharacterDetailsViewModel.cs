using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JASM.ModManager.Core.Contracts.Entities;
using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.GamesService.Models;
using JASM.ModManager.Core.Helpers;
using JASM.ModManager.Core.Services.ModPresetService;
using JASM.ModManager.WinUI.Contracts.Services;
using JASM.ModManager.WinUI.Contracts.ViewModels;
using JASM.ModManager.WinUI.Models;
using JASM.ModManager.WinUI.Models.Settings;
using JASM.ModManager.WinUI.Services;
using JASM.ModManager.WinUI.Services.AppManagement;
using JASM.ModManager.WinUI.Services.ModHandling;
using JASM.ModManager.WinUI.Services.Notifications;
using JASM.ModManager.WinUI.ViewModels.CharacterDetailsViewModels.SubViewModels;
using JASM.ModManager.WinUI.ViewModels.CharacterGalleryViewModels;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using System.Collections.Concurrent;
using System.Diagnostics;

namespace JASM.ModManager.WinUI.ViewModels.CharacterDetailsViewModels;

/// <summary>
/// 角色/对象详情页的视图模型，负责加载角色卡片、模组网格、模组详情面板、工具栏与右键菜单。
/// 该类通过多个 partial 文件拆分为卡片、工具栏、右键菜单、拖放、事件与搜索等部分。
/// </summary>
public partial class CharacterDetailsViewModel : ObservableObject, INavigationAware
{
    [Inject]
    public partial ILanguageLocalizer Localizer { get; set; }

    [Inject]
    public partial INavigationService NavigationService { get; set; }
    [Inject]
    public partial IGameService GameService { get; set; }
    [Inject]
    public partial ILogger<CharacterDetailsViewModel> Logger { get; set; }
    [Inject]
    public partial ISkinManagerService SkinManagerService { get; set; }
    [Inject]
    public partial NotificationManager NotificationService { get; set; }
    [Inject]
    public partial ILocalSettingsService LocalSettingsService { get; set; }
    [Inject]
    public partial ModNotificationManager ModNotificationManager { get; set; }
    [Inject]
    public partial ModDragAndDropService ModDragAndDropService { get; set; }
    [Inject]
    public partial IWindowManagerService WindowManagerService { get; set; }
    [Inject]
    public partial ModPresetService PresetService { get; set; }
    [Inject]
    public partial IUiDispatcher UiDispatcher { get; set; }

    /// <summary>
    /// 获取或设置等待模组网格完成数据源加载的回调。
    /// </summary>
    public Func<Task>? GridLoadedAwaiter { get; set; }

    private readonly CancellationTokenSource _navigationCancellationTokenSource = new();

    /// <summary>
    /// 获取或设置页面导航的取消令牌，离开页面时会被取消。
    /// </summary>
    public CancellationToken CancellationToken { get; set; }

    // 页面正在返回或已因错误退出时，后续初始化步骤应直接跳过
    private bool IsReturning => CancellationToken.IsCancellationRequested || _isErrorNavigateBack;
    private bool _isErrorNavigateBack;
    private ICharacterModList _modList = null!;

    /// <summary>
    /// 获取或设置页面初始化是否已完成。
    /// </summary>
    [ObservableProperty]
    public partial bool IsNavigationFinished { get; set; }

    private readonly BusySetter _busySetter;

    /// <summary>
    /// 获取或设置加载遮罩上显示的当前加载项名称。
    /// </summary>
    [ObservableProperty]
    public partial string LoadingItemText { get; set; } = "Character";

    /// <summary>
    /// 获取或设置软忙碌状态：应用正在执行操作，但用户仍可继续交互。
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotSoftBusy), nameof(IsWorking))]
    public partial bool IsSoftBusy { get; set; } // App is doing something, but the user can still do other things


    private bool _isHardBusy; // App is doing something, and the user can't do anything on the page

    /// <summary>
    /// 获取或设置硬忙碌状态：应用正在执行操作，用户无法在页面上进行任何操作。
    /// </summary>
    public bool IsHardBusy
    {
        get => _isHardBusy;
        set
        {
            if (value == _isHardBusy)
                return;
            _isHardBusy = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsNotHardBusy));
            OnPropertyChanged(nameof(IsWorking));
            OnPropertyChanged(nameof(CanChangeInGameSkins));
            NotifyCommands();
        }
    }

    /// <summary>
    /// 获取是否未处于软忙碌状态。
    /// </summary>
    public bool IsNotSoftBusy => !IsSoftBusy;

    /// <summary>
    /// 获取是否未处于硬忙碌状态。
    /// </summary>
    public bool IsNotHardBusy => !IsHardBusy;

    /// <summary>
    /// 获取是否处于任意忙碌状态。
    /// </summary>
    public bool IsWorking => IsSoftBusy || IsHardBusy;


    /// <summary>
    /// 创建视图模型并初始化忙碌状态协调器。
    /// </summary>
    public CharacterDetailsViewModel()
    {
        _busySetter = new BusySetter(this);
    }


    [Inject]
    public partial ModGridVM ModGridVM { get; set; }
    [Inject]
    public partial ModPaneVM ModPaneVM { get; set; }
    [Inject]
    public partial ContextMenuVM ContextMenuVM { get; set; }

    /// <summary>
    /// 页面导航到此视图时执行异步初始化；出错时提示并返回上一页。
    /// </summary>
    /// <param name="parameter">导航参数，用于解析要展示的角色/对象。</param>
    public async Task OnNavigatedToAsync(object parameter)
    {
        try
        {
            // 不能加 ConfigureAwait(false)：catch 分支会调用 ErrorNavigateBack 等 UI 操作
            await InitAsync(parameter, _busySetter.StartHardBusy());
        }
        catch (TaskCanceledException)
        {
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            ErrorNavigateBack(e);
            return;
        }
    }

    private async Task InitAsync(object parameter, BusySetter.CommandTracker commandTracker)
    {
        CancellationToken = _navigationCancellationTokenSource.Token;
        if (IsReturning)
            return;
        OnInitializingStarted?.Invoke(this, EventArgs.Empty);

        // 初始化角色卡片
        InitCharacterCard(parameter);
        LoadingItemText = "Mods";

        // 让出 UI 线程以便先渲染角色卡片（尤其是图片），再继续加载模组
        await Task.Delay(100, CancellationToken);
        if (IsReturning)
            return;


        // 加载模组列表
        await InitModGridAsync();
        LoadingItemText = "ModPane";

        if (IsReturning)
            return;

        // 让出 UI 线程以便渲染网格
        await Task.Delay(50, CancellationToken);
        commandTracker.Finish();
        if (IsReturning)
            return;

        // 初始化模组详情面板
        await InitModPaneAsync();
        LoadingItemText = "Toolbar";
        if (IsReturning)
            return;

        await InitToolbarAsync();
        LoadingItemText = "Context Menu";

        await InitContextMenuAsync();
        LoadingItemText = "Grid";


        // 等待网格完成数据源加载
        if (GridLoadedAwaiter is not null)
            await GridLoadedAwaiter();
        GridLoadedAwaiter = null;

        // 网格加载完成后才能选中第一个模组
        AutoSelectFirstMod();


        // 初始化完成
        IsNavigationFinished = true;
        OnInitializingFinished?.Invoke(this, EventArgs.Empty);
        NotifyCommands();
    }

    // 优先选中第一个已启用的模组，否则退回列表首项
    private void AutoSelectFirstMod()
    {
        var modToSelect = ModGridVM.GridMods.FirstOrDefault(m => m.IsEnabled) ?? ModGridVM.GridMods.FirstOrDefault();

        if (modToSelect is null)
            return;

        ModGridVM.SetSelectedMod(modToSelect.Id);
    }

    // 恢复上次保存的排序方式；未保存过时沿用默认排序
    private async Task SetSortOrder()
    {
        var settings = await ReadSettingsAsync();
        if (settings.SortByDescending == null || settings.SortingMethod == null)
            return;

        ModGridVM.SetModSorting(settings.SortingMethod, settings.SortByDescending.Value);
    }


    private async Task InitModGridAsync()
    {
        ModGridVM.BusySetter = _busySetter;
        ModGridVM.OnModsReloaded += OnModsReloaded;
        ModGridVM.DeleteModKeyTriggered += ModGridVM_DeleteModKeyTriggered;
        await SetSortOrder();
        await ModGridVM.InitializeAsync(CreateContext(), CancellationToken);
        ModGridVM.OnModsSelected += OnModsSelected;
        if (IsReturning)
            return;


        ModGridVM.IsBusy = false;
        OnModsLoaded?.Invoke(this, EventArgs.Empty);
    }

    // 初始化右键菜单，并在模组被移动或皮肤被覆盖时触发网格刷新
    private async Task InitContextMenuAsync()
    {
        await ContextMenuVM.InitializeAsync(CreateContext(), _busySetter, CancellationToken);
        ContextMenuVM.ModsMoved += ContextMenuVM_ModsMoved;
        ContextMenuVM.ModCharactersSkinOverriden += ContextMenuVM_ModsMoved;
    }


    private void ContextMenuVM_ModsMoved(object? sender, EventArgs e)
    {
        ModGridVM.QueueModRefresh();
    }

    // 网格内按下删除快捷键时转发到删除命令
    private void ModGridVM_DeleteModKeyTriggered(object? sender, EventArgs e)
    {
        if (!DeleteModsCommand.CanExecute(null))
            return;
        DeleteModsCommand.ExecuteAsync(null);
    }

    private void OnModsReloaded(object? sender, EventArgs e) => UpdateTrackedMods();

    // 选中项变化时同步右键菜单、模组详情面板，并清除“新添加”提醒
    private async void OnModsSelected(object? sender, ModGridVM.ModRowSelectedEventArgs args)
    {
        ContextMenuVM.SetSelectedMods(args.Mods.Select(m => m.Id));
        IsSingleModSelected = args.Mods.Count == 1;
        DeleteModsCommand.NotifyCanExecuteChanged();
        var selectedMod = args.Mods.FirstOrDefault();

        ModPaneVM.QueueLoadMod(selectedMod?.Id);

        if (selectedMod is null)
            return;

        var recentlyAddedModNotifications = args.Mods.SelectMany(x =>
            x.ModNotifications.Where(notification => notification.AttentionType == AttentionType.Added)).ToArray();

        if (recentlyAddedModNotifications.Length == 0)
            return;


        // 已查看过的新增模组提醒需要同时从持久化存储与界面模型中移除
        foreach (var modNotification in recentlyAddedModNotifications)
        {
            await ModNotificationManager.RemoveModNotificationAsync(modNotification.Id);

            foreach (var newModModel in args.Mods)
            {
                var notification = newModModel.ModNotifications.FirstOrDefault(x => x.Id == modNotification.Id);
                if (notification is not null)
                    newModModel.ModNotifications.Remove(notification);
            }
        }


        // TODO: Handle notification
    }

    private async Task InitModPaneAsync()
    {
        // 初始化模组详情面板
        ModPaneVM.BusySetter = _busySetter;
        await ModPaneVM.OnNavigatedToAsync(DispatcherQueue.GetForCurrentThread(), CancellationToken);
        if (IsReturning)
            return;
    }

    /// <summary>
    /// 页面离开时取消未完成的初始化、解除事件订阅，并异步保存排序设置。
    /// </summary>
    public async void OnNavigatedFrom()
    {
        try
        {
            await _navigationCancellationTokenSource.CancelAsync();
            ModGridVM.OnModsSelected -= OnModsSelected;
            ModGridVM.OnModsReloaded -= OnModsReloaded;
            ContextMenuVM.ModsMoved -= ContextMenuVM_ModsMoved;
            ContextMenuVM.ModCharactersSkinOverriden -= ContextMenuVM_ModsMoved;
            ModGridVM.DeleteModKeyTriggered -= ModGridVM_DeleteModKeyTriggered;

            // 给正在取消的异步任务最多 500 毫秒的收尾时间
            try
            {
                await Task.Run(() => _navigationCancellationTokenSource.Token.WaitHandle.WaitOne(TimeSpan.FromMilliseconds(500)));
            }
            catch (Exception)
            {
                // ignored
            }

            if (ModGridVM.IsInitialized)
                ModGridVM.OnNavigateFrom();
            if (ModPaneVM.IsInitialized)
                ModPaneVM.OnNavigatedFrom();


            // 在后台保存排序设置，并至少等待 2 秒后再释放取消令牌源
            await Task.Run(async () =>
            {
                var delay = Task.Delay(TimeSpan.FromSeconds(2), CancellationToken.None);

                var settings = await ReadSettingsAsync().ConfigureAwait(false);
                settings.SortingMethod = ModGridVM.CurrentSortingMethod.SortingMethodType;
                settings.SortByDescending = ModGridVM.IsDescendingSort;
                await SaveSettingsAsync(settings).ConfigureAwait(false);
                await delay.ConfigureAwait(false);

                try
                {
                    _navigationCancellationTokenSource?.Dispose();
                }
                catch (Exception)
                {
                    // ignored
                }
            }, CancellationToken.None);
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Error while navigating from CharacterDetailsViewModel");
            Debugger.Break();
        }
    }


    // 导航参数可能是多种类型，统一解析为角色内部名称
    private InternalName? ParseNavigationArg(object parameter)
    {
        return parameter switch
        {
            CharacterGridItemModel characterGridItemModel => characterGridItemModel.Character.InternalName,
            INameable iInternalName => iInternalName.InternalName,
            string internalNameString => new InternalName(internalNameString),
            InternalName internalName1 => internalName1,
            _ => null
        };
    }

    // 初始化失败时提示错误并返回上一页（仅执行一次）
    private void ErrorNavigateBack(Exception? exception = null)
    {
        if (_isErrorNavigateBack)
            return;
        _isErrorNavigateBack = true;

        Task.Run(async () =>
        {
            await Task.Delay(500);
            if (exception is not null)
                NotificationService.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/AnErrorOccurredWhileLoadingTheCharacterDetailsPage", "An error occurred while loading the character details page."),
                    exception.Message, null);
            else
                NotificationService.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/AnErrorOccurredWhileLoadingTheCharacterDetailsPage", "An error occurred while loading the character details page."), "",
                    null);
            UiDispatcher.TryEnqueue(() =>
            {
                if (NavigationService.CanGoBack)
                    NavigationService.GoBack();
                else
                    NavigationService.NavigateTo(typeof(CharactersViewModel).FullName!);
            });
        });
    }

    /// <summary>
    /// 切换到图库视图并导航到图库页面，同时清空返回栈中的详情页记录。
    /// </summary>
    [RelayCommand]
    private async Task GoToGalleryScreen()
    {
        var settings = await LocalSettingsService.ReadOrCreateSettingAsync<CharacterDetailsSettings>(
            CharacterDetailsSettings.Key, SettingScope.App);

        settings.GalleryView = true;

        await LocalSettingsService.SaveSettingAsync(CharacterDetailsSettings.Key, settings, SettingScope.App);

        NavigationService.NavigateTo(typeof(CharacterGalleryViewModel).FullName!, ShownModObject.InternalName);
        NavigationService.ClearBackStack(1);
    }

    private Task<CharacterDetailsSettings> ReadSettingsAsync() =>
        LocalSettingsService.ReadOrCreateSettingAsync<CharacterDetailsSettings>(CharacterDetailsSettings.Key,
            SettingScope.App);

    private Task SaveSettingsAsync(CharacterDetailsSettings settings) =>
        LocalSettingsService.SaveSettingAsync(CharacterDetailsSettings.Key, settings, SettingScope.App);


    // 统一包装命令执行：设置忙碌状态、忽略取消异常、其余异常以通知形式提示用户
    private async Task CommandWrapperAsync(bool startHardBusy, Func<Task> command)
    {
        using var _ = startHardBusy ? _busySetter.StartHardBusy() : _busySetter.StartSoftBusy();
        try
        {
            await command();
        }
        catch (TaskCanceledException)
        {
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            NotificationService.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/AnUnknownErrorOccuredWhileExecutingTheCommand", "An unknown error occured while executing the command"), e.Message,
                TimeSpan.FromSeconds(5));
        }
    }

    private IRelayCommand[]? _viewModelCommands;

    // 通过反射缓存所有 IRelayCommand 属性，避免每次通知时重复扫描类型
    private void NotifyCommands()
    {
        if (_viewModelCommands is null)
        {
            var commands = new List<IRelayCommand>();
            foreach (var propertyInfo in GetType()
                         .GetProperties()
                         .Where(p => p.PropertyType.IsAssignableTo(typeof(IRelayCommand))))
            {
                var value = propertyInfo.GetValue(this);

                if (value is IRelayCommand relayCommand)
                    commands.Add(relayCommand);
            }

            _viewModelCommands = commands.ToArray();
        }

        _viewModelCommands.ForEach(c => c.NotifyCanExecuteChanged());
    }
}

/// <summary>
/// 协调详情页的忙碌状态：通过跟踪并发命令的数量来决定软/硬忙碌标志，并同步到主视图模型。
/// </summary>
/// <param name="viewModel">需要同步忙碌状态的详情页视图模型。</param>
public partial class BusySetter(CharacterDetailsViewModel viewModel) : ObservableObject
{
    private readonly CharacterDetailsViewModel _viewModel = viewModel;


    /// <summary>
    /// 获取或设置软忙碌状态：应用正在执行操作，但用户仍可继续交互。
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotSoftBusy), nameof(IsWorking))]
    public partial bool IsSoftBusy { get; set; } // App is doing something, but the user can still do other things

    /// <summary>
    /// 获取或设置硬忙碌状态：应用正在执行操作，用户无法在页面上进行任何操作。
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotHardBusy), nameof(IsWorking))]
    public partial bool IsHardBusy { get; set; } // App is doing something, and the user can't do anything on the page

    /// <summary>
    /// 获取是否未处于软忙碌状态。
    /// </summary>
    public bool IsNotSoftBusy => !IsSoftBusy;

    /// <summary>
    /// 获取是否未处于硬忙碌状态。
    /// </summary>
    public bool IsNotHardBusy => !IsHardBusy;

    /// <summary>
    /// 获取是否处于任意忙碌状态。
    /// </summary>
    public bool IsWorking => IsSoftBusy || IsHardBusy;

    /// <summary>
    /// 在软忙碌状态发生变化时触发。
    /// </summary>
    public event EventHandler? SoftBusyChanged;

    /// <summary>
    /// 在硬忙碌状态发生变化时触发。
    /// </summary>
    public event EventHandler? HardBusyChanged;


    // 使用并发字典按命令 ID 计数，多个命令可同时处于忙碌状态
    private readonly ConcurrentDictionary<Guid, byte> _trackedSoftCommands = [];
    private readonly ConcurrentDictionary<Guid, byte> _trackedHardCommands = [];

    private void Refresh()
    {
        var oldSoftBusy = IsSoftBusy;
        var oldHardBusy = IsHardBusy;

        IsSoftBusy = !_trackedSoftCommands.IsEmpty;
        IsHardBusy = !_trackedHardCommands.IsEmpty;
        _viewModel.IsHardBusy = IsHardBusy;
        _viewModel.IsSoftBusy = IsSoftBusy;

        if (oldSoftBusy != IsSoftBusy)
            SoftBusyChanged?.Invoke(this, EventArgs.Empty);

        if (oldHardBusy != IsHardBusy)
            HardBusyChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 开始一个软忙碌操作，返回的跟踪器释放时自动结束忙碌状态。
    /// </summary>
    /// <returns>用于结束该忙碌状态的跟踪器。</returns>
    public CommandTracker StartSoftBusy()
    {
        var tracker = new CommandTracker(this, false);
        _trackedSoftCommands.TryAdd(tracker.CommandId, 0);
        Refresh();
        return tracker;
    }

    /// <summary>
    /// 开始一个硬忙碌操作，返回的跟踪器释放时自动结束忙碌状态。
    /// </summary>
    /// <returns>用于结束该忙碌状态的跟踪器。</returns>
    public CommandTracker StartHardBusy()
    {
        var tracker = new CommandTracker(this, true);
        _trackedHardCommands.TryAdd(tracker.CommandId, 0);
        Refresh();
        return tracker;
    }


    /// <summary>
    /// 单个忙碌操作的跟踪器，通过 <see cref="Dispose"/> 或 <see cref="Finish"/> 结束忙碌状态。
    /// </summary>
    /// <param name="busySetter">所属的忙碌状态协调器。</param>
    /// <param name="isHardBusy">指示该操作属于硬忙碌还是软忙碌。</param>
    public readonly struct CommandTracker(BusySetter busySetter, bool isHardBusy) : IDisposable
    {
        /// <summary>
        /// 获取该跟踪器的唯一标识。
        /// </summary>
        public Guid CommandId { get; } = Guid.NewGuid();

        /// <summary>
        /// 结束忙碌状态。
        /// </summary>
        public void Dispose() => Finish();

        /// <summary>
        /// 从对应的跟踪集合中移除本命令并刷新忙碌状态。
        /// </summary>
        public void Finish()
        {
            if (isHardBusy)
                busySetter._trackedHardCommands.TryRemove(CommandId, out _);
            else
                busySetter._trackedSoftCommands.TryRemove(CommandId, out _);

            busySetter.Refresh();
        }
    }
}