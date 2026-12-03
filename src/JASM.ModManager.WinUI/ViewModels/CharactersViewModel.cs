using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI;
using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.Entities.Mods.Contract;
using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.GamesService.Models;
using JASM.ModManager.Core.Helpers;
using JASM.ModManager.Core.Services;
using JASM.ModManager.Core.Services.GameBanana;
using JASM.ModManager.WinUI.Contracts.Services;
using JASM.ModManager.WinUI.Contracts.ViewModels;
using JASM.ModManager.WinUI.Helpers;
using JASM.ModManager.WinUI.Models;
using JASM.ModManager.WinUI.Models.Settings;
using JASM.ModManager.WinUI.Models.ViewModels;
using JASM.ModManager.WinUI.Services;
using JASM.ModManager.WinUI.Services.ModHandling;
using JASM.ModManager.WinUI.Services.Notifications;
using JASM.ModManager.WinUI.ViewModels.CharacterDetailsViewModels;
using JASM.ModManager.WinUI.ViewModels.SubVms;
using JASM.ModManager.WinUI.Views.CharacterDetailsPages;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using Windows.Storage;
using Windows.System;

namespace JASM.ModManager.WinUI.ViewModels;

/// <summary>
/// 角色/物品总览页面的视图模型。负责加载可 Mod 的对象，并提供搜索、筛选、排序、置顶、拖放安装、应用预设以及刷新通知等功能。
/// </summary>
public partial class CharactersViewModel : ObservableRecipient, INavigationAware
{
    // 批量读取各角色 Mod 设置时的并发上限，避免同时打开过多文件句柄
    private const int MaxModSettingsReadConcurrency = 8;

    /// <summary>注入的游戏服务，用于查询可 Mod 对象、分类与游戏元数据。</summary>
    [Inject]
    public partial IGameService GameService { get; set; }
    /// <summary>注入的日志记录器。</summary>
    [Inject]
    public partial ILogger<CharactersViewModel> Logger { get; set; }
    /// <summary>注入的页面导航服务。</summary>
    [Inject]
    public partial INavigationService NavigationService { get; set; }
    /// <summary>注入的 Mod 列表管理服务，用于获取各角色的 Mod 列表。</summary>
    [Inject]
    public partial ISkinManagerService SkinManagerService { get; set; }
    /// <summary>注入的本地设置服务，用于读写页面的筛选/排序偏好。</summary>
    [Inject]
    public partial ILocalSettingsService LocalSettingsService { get; set; }
    /// <summary>注入的本地化器，用于获取界面文本。</summary>
    [Inject]
    public partial ILanguageLocalizer Localizer { get; set; }
    /// <summary>注入的拖放服务，用于处理拖入的角色 Mod 文件夹或链接。</summary>
    [Inject]
    public partial ModDragAndDropService ModDragAndDropService { get; set; }
    /// <summary>注入的 Mod 通知管理器，用于读取与清除 Mod 提示。</summary>
    [Inject]
    public partial ModNotificationManager ModNotificationManager { get; set; }
    /// <summary>注入的 Mod 爬虫服务，用于探测 Mod 目录中的子皮肤信息。</summary>
    [Inject]
    public partial ModCrawlerService ModCrawlerService { get; set; }
    /// <summary>注入的 Mod 设置服务，用于读取单个 Mod 的设置。</summary>
    [Inject]
    public partial ModSettingsService ModSettingsService { get; set; }
    /// <summary>注入的更新检查器，用于触发并监听 Mod 更新检查。</summary>
    [Inject]
    public partial ModUpdateAvailableChecker ModUpdateAvailableChecker { get; set; }
    /// <summary>注入的预设处理服务，用于获取并应用 Mod 预设。</summary>
    [Inject]
    public partial ModPresetHandlerService ModPresetHandlerService { get; set; }
    /// <summary>注入的忙碌状态服务，用于在长耗时操作期间锁定页面。</summary>
    [Inject]
    public partial BusyService BusyService { get; set; }
    /// <summary>注入的随机化服务，用于打开 Mod 随机化对话框。</summary>
    [Inject]
    public partial ModRandomizationService ModRandomizationService { get; set; }

    /// <summary>注入的游戏进程管理器，用于启动游戏。</summary>
    [Inject]
    public partial GenshinProcessManager GenshinProcessManager { get; set; }
    /// <summary>注入的 3DMigoto 进程管理器，用于启动模型导入器。</summary>
    [Inject]
    public partial ThreeDMigtoProcessManager ThreeDMigtoProcessManager { get; set; }

    /// <summary>启动游戏按钮使用的图标。</summary>
    public string StartGameIcon { get; private set; } = string.Empty;
    /// <summary>启动游戏按钮显示的文本。</summary>
    public string ShortGameName { get; private set; } = string.Empty;
    /// <summary>注入的通用通知管理器。</summary>
    [Inject]
    public partial NotificationManager NotificationManager { get; set; }
    /// <summary>注入的 Elevator（3DMigoto 注入器）服务。</summary>
    [Inject]
    public partial ElevatorService ElevatorService { get; set; }
    /// <summary>注入的 UI 线程调度接缝。</summary>
    [Inject]
    public partial IUiDispatcher UiDispatcher { get; set; }

    /// <summary>页面顶部的停靠面板视图模型（元素筛选等）。</summary>
    public OverviewDockPanelVM DockPanelVM { get; private set; } = null!;

    /// <summary>选择要启动的进程时使用的对话框视图模型。</summary>
    public SimpleSelectProcessDialogVM SimpleSelectProcessDialogVM { get; } = new();


    // 当前分类下全部可 Mod 对象（尚未经过置顶/隐藏重排的原始列表）
    private IReadOnlyList<IModdableObject> _characters = new List<IModdableObject>();

    // 页面数据源：已完成置顶/隐藏处理的网格项，重置内容时以此计算最终显示结果
    private IReadOnlyList<CharacterGridItemModel> _backendCharacters = new List<CharacterGridItemModel>();
    /// <summary>搜索框的下拉建议列表。</summary>
    public ObservableCollection<CharacterGridItemModel> SuggestionsBox { get; } = new();
    /// <summary>页面可应用的 Mod 预设列表。</summary>
    public ObservableCollection<CharactersViewModels.ModPresetEntryVm> ModPresets { get; } = new();
    /// <summary>当前显示在网格中的角色/物品项。</summary>
    public ObservableCollection<CharacterGridItemModel> Characters { get; } = new();

    /// <summary>搜索框文本，变化时刷新建议列表与筛选结果。</summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    // 已启用的筛选条件，多个条件之间取交集
    private readonly Dictionary<FilterType, GridFilter> _filters = new();


    /// <summary>可供选择的排序方式列表。</summary>
    public ObservableCollection<GridItemSortingMethod> SortingMethods { get; } = new();

    /// <summary>当前选中的排序方式。</summary>
    [ObservableProperty]
    public partial GridItemSortingMethod SelectedSortingMethod { get; set; }
    /// <summary>是否按降序排序。</summary>
    [ObservableProperty]
    public partial bool SortByDescending { get; set; }

    /// <summary>是否允许触发 Mod 更新检查（取决于更新检查器是否就绪）。</summary>
    [ObservableProperty]
    public partial bool CanCheckForUpdates { get; set; } = false;

    /// <summary>当前游戏对应的 GameBanana 链接。</summary>
    [ObservableProperty]
    public partial Uri? GameBananaLink { get; set; }

    /// <summary>页面标题，例如 “角色 Overview”。</summary>
    [ObservableProperty]
    public partial string CategoryPageTitle { get; set; } = string.Empty;
    /// <summary>“仅显示含有 Mod 的…”筛选按钮文本。</summary>
    [ObservableProperty]
    public partial string ModToggleText { get; set; } = string.Empty;
    /// <summary>“仅显示启用了 Mod 的…”筛选按钮文本。</summary>
    [ObservableProperty]
    public partial string ModEnabledToggleText { get; set; } = string.Empty;
    /// <summary>“仅显示有 Mod 通知的…”筛选按钮文本。</summary>
    [ObservableProperty]
    public partial string ModNotificationsToggleText { get; set; } = string.Empty;
    /// <summary>搜索框的占位提示文本。</summary>
    [ObservableProperty]
    public partial string SearchBoxPlaceHolder { get; set; } = string.Empty;

    /// <summary>页面是否处于忙碌状态；忙碌时禁用应用预设等操作。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    [NotifyCanExecuteChangedFor(nameof(ApplyPresetCommand))]
    public partial bool IsBusy { get; set; }

    /// <summary>页面是否空闲（<see cref="IsBusy"/> 的反向值）。</summary>
    public bool IsNotBusy => !IsBusy;

    // 导航初始化期间为 true，用于阻止提前刷新内容
    private bool _isNavigating = true;

    /// <summary>依赖注入完成后的初始化：订阅服务事件并设置页面初始状态。</summary>
    partial void OnInjected()
    {
        // 收到新 Mod 通知时，回到 UI 线程刷新通知角标
        ModNotificationManager.OnModNotification += (_, _) =>
            UiDispatcher.EnqueueAsync(RefreshNotificationsAsync);

        DockPanelVM = new OverviewDockPanelVM();
        StartGameIcon = GameService.GameIcon;
        ShortGameName = "Start " + GameService.GameShortName;
        GameBananaLink = GameService.GameBananaUrl;

        CanCheckForUpdates = ModUpdateAvailableChecker.IsReady;
        ModUpdateAvailableChecker.OnUpdateCheckerEvent += (_, _) =>
        {
            UiDispatcher.EnqueueAsync(() =>
            {
                CanCheckForUpdates = ModUpdateAvailableChecker.IsReady;
                return Task.CompletedTask;
            });
        };

        IsBusy = BusyService.IsPageBusy(this);
    }

    /// <summary>请求页面滚动到指定角色时触发（例如从角色详情页返回时）。</summary>
    public event EventHandler<ScrollToCharacterArgs>? OnScrollToCharacter;

    /// <summary>停靠面板的元素筛选发生变化时回调，仅对角色分类生效。</summary>
    private void FilterElementSelected(object? sender, FilterElementSelectedArgs e)
    {
        // 仅角色分类具有元素属性，其他分类直接忽略
        if (_category.ModCategory != ModCategory.Character)
            return;

        if (e.InternalElementNames.Length == 0)
        {
            _filters.Remove(FilterType.Element);
            ResetContent();
            return;
        }

        _filters[FilterType.Element] = new GridFilter(character =>
            e.InternalElementNames.Contains(((ICharacter)character.Character).Element.InternalName));
        ResetContent();
    }

    // 搜索无结果时展示的占位项
    private CharacterGridItemModel NoCharacterFound =>
        new(new Character("None", $"No {_category.DisplayNamePlural} Found..."));

    /// <summary>搜索框文本变化时更新下拉建议，并按匹配结果过滤网格。</summary>
    public void AutoSuggestBox_TextChanged(string text)
    {
        SearchText = text;
        SuggestionsBox.Clear();

        if (string.IsNullOrWhiteSpace(SearchText))
        {
            SuggestionsBox.Clear();
            _filters.Remove(FilterType.Search);
            ResetContent();
            return;
        }

        // 以 120 作为最低匹配分数，避免过多低相关结果；最多展示 5 条建议
        var suitableItems = GameService.QueryModdableObjects(text, category: _category, minScore: 120)
            .OrderByDescending(kv => kv.Value)
            .Take(5)
            .Select(x => new CharacterGridItemModel(x.Key))
            .ToList();


        if (!suitableItems.Any())
        {
            SuggestionsBox.Add(NoCharacterFound);
            _filters.Remove(FilterType.Search);
            ResetContent();
            return;
        }

        suitableItems.ForEach(suggestion => SuggestionsBox.Add(suggestion));

        // 搜索结果作为独立筛选条件参与与其他筛选条件的交集运算
        _filters[FilterType.Search] = new GridFilter(character => SuggestionsBox.Contains(character));
        ResetContent();
    }


    /// <summary>用户从建议列表中选择某项后，跳转到对应角色的详情页。</summary>
    public async Task SuggestionBox_Chosen(CharacterGridItemModel? character)
    {
        if (character == NoCharacterFound || character is null)
            return;


        await CharacterClicked(character);
    }

    /// <summary>
    /// 根据当前筛选条件与排序方式重算 <see cref="Characters"/> 集合。
    /// 采用增量方式（插入/移动/删除）更新集合，以保留 UI 的动画与滚动位置。
    /// </summary>
    private void ResetContent()
    {
        if (_isNavigating)
            return;

        var filteredCharacters = FilterCharacters(_backendCharacters);
        var sortedCharacters = SelectedSortingMethod.Sort(filteredCharacters, SortByDescending).ToList();

        var charactersToRemove = Characters.Except(sortedCharacters).ToArray();

        if (Characters.Count == 0)
        {
            foreach (var characterGridItemModel in sortedCharacters)
            {
                Characters.Add(characterGridItemModel);
            }

            return;
        }

        var missingCharacters = sortedCharacters.Except(Characters);

        foreach (var characterGridItemModel in missingCharacters)
        {
            Characters.Add(characterGridItemModel);
        }

        foreach (var characterGridItemModel in sortedCharacters)
        {
            var newIndex = sortedCharacters.IndexOf(characterGridItemModel);
            var oldIndex = Characters.IndexOf(characterGridItemModel);
            //检查角色是否已经位于正确的索引位置

            if (newIndex == Characters.IndexOf(characterGridItemModel))
                continue;

            if (oldIndex < 0 || oldIndex >= Characters.Count || newIndex < 0 || newIndex >= Characters.Count)
                throw new ArgumentOutOfRangeException();

            Characters.RemoveAt(oldIndex);
            Characters.Insert(newIndex, characterGridItemModel);
        }


        foreach (var characterGridItemModel in charactersToRemove)
        {
            Characters.Remove(characterGridItemModel);
        }


        Debug.Assert(Characters.Distinct().Count() == Characters.Count,
            $"Characters.Distinct().Count(): {Characters.Distinct().Count()} != Characters.Count: {Characters.Count}\n\t" +
            $"Duplicate characters found in character overview");
    }

    /// <summary>依次应用所有已启用筛选条件，返回它们的交集结果。</summary>
    private IEnumerable<CharacterGridItemModel> FilterCharacters(
        IReadOnlyList<CharacterGridItemModel> characters)
    {
        if (!_filters.Any())
        {
            foreach (var characterGridItemModel in characters)
            {
                yield return characterGridItemModel;
            }
        }

        var modsFoundForFilter = new Dictionary<FilterType, IEnumerable<CharacterGridItemModel>>();


        foreach (var filter in _filters)
        {
            modsFoundForFilter.Add(filter.Key, filter.Value.Filter(characters));
        }


        IEnumerable<CharacterGridItemModel>? intersectedMods = null;

        foreach (var kvp in modsFoundForFilter)
        {
            intersectedMods = intersectedMods == null
                ? kvp.Value
                : intersectedMods.Intersect(kvp.Value);
        }


        foreach (var characterGridItemModel in intersectedMods ?? Array.Empty<CharacterGridItemModel>())
        {
            yield return characterGridItemModel;
        }
    }

    // 当前页面展示的分类（角色、武器、滑翔翼等）
    private ICategory _category = null!;

    /// <summary>导航到本页时调用：加载分类下全部可 Mod 对象、恢复筛选/排序设置并初始化各子模块。</summary>
    public async Task OnNavigatedToAsync(object parameter)
    {
        if (parameter is not ICategory category)
        {
            Logger.LogError("Invalid parameter type {ParameterType}", parameter?.GetType().FullName);
            category = GameService.GetCategories().First();
        }

        BusyService.BusyChanged += OnBusyChangedHandler;
        ElevatorService.PropertyChanged += ElevatorStatusChangedHandler;

        _category = category;
        CategoryPageTitle =
            $"{category.DisplayName} {Localizer.GetLocalizedStringOrDefault("Overview", useUidAsDefaultValue: true)}";
        ModToggleText = Localizer.GetFormattedStringOrDefault("/Dialogs/ShowOnlyWithMods",
            "Show only {0} with Mods", category.DisplayNamePlural);
        ModEnabledToggleText = Localizer.GetFormattedStringOrDefault("/Dialogs/ShowOnlyWithEnabledMods",
            "Show only {0} with Enabled Mods", category.DisplayNamePlural);
        ModNotificationsToggleText = Localizer.GetFormattedStringOrDefault("/Dialogs/ShowOnlyWithModNotifications",
            "Show only {0} with Mod Notifications", category.DisplayNamePlural);
        SearchBoxPlaceHolder = Localizer.GetFormattedStringOrDefault("/Dialogs/SearchPlaceholder",
            "Search {0}...", category.DisplayNamePlural);


        var characters = GameService.GetModdableObjects(_category);

        // 同一分类内的对象应属于同一类型（角色或武器等），否则视为数据异常
        var firstType = characters.FirstOrDefault()?.GetType();
        if (characters.Any(ch => ch.GetType() != firstType))
            throw new InvalidOperationException("Characters must be of the same type");

        // “Others” 分组固定排在最前面
        var others =
            characters.FirstOrDefault(ch =>
                ch.InternalName.Id.Contains("Others", StringComparison.OrdinalIgnoreCase));
        if (others is not null) // 添加到最前面
        {
            characters.Remove(others);
            characters.Insert(0, others);
        }

        // 滑翔翼分组固定在最后
        var gliders =
            characters.FirstOrDefault(ch => ch.InternalNameEquals(GameService.GlidersCharacterInternalName));
        if (gliders is not null) // 添加到末尾
        {
            characters.Remove(gliders);
            characters.Add(gliders);
        }

        // 武器分组固定在最后
        var weapons =
            characters.FirstOrDefault(ch => ch.InternalNameEquals(GameService.WeaponsCharacterInternalName));
        if (weapons is not null) // 添加到末尾
        {
            characters.Remove(weapons);
            characters.Add(weapons);
        }


        _characters = characters;

        characters = new List<IModdableObject>(_characters);

        var pinnedCharactersOptions = await ReadCharacterSettings();

        // 先添加已置顶的角色，再从待处理列表中移除，保证它们排在最前
        var backendCharacters = new List<CharacterGridItemModel>();
        foreach (var pinedCharacterId in pinnedCharactersOptions.PinedCharacters)
        {
            var character = characters.FirstOrDefault(x => x.InternalNameEquals(pinedCharacterId));
            if (character is not null)
            {
                backendCharacters.Add(new CharacterGridItemModel(character) { IsPinned = true });
                characters.Remove(character);
            }
        }

        // 隐藏的角色同样从待处理列表中移除，仅保留在数据源中
        foreach (var hiddenCharacterId in pinnedCharactersOptions.HiddenCharacters)
        {
            var character = characters.FirstOrDefault(x => x.InternalNameEquals(hiddenCharacterId));
            if (character is not null)
            {
                backendCharacters.Add(new CharacterGridItemModel(character) { IsHidden = true });
                characters.Remove(character);
            }
        }

        // 添加剩余的角色
        foreach (var character in characters)
        {
            backendCharacters.Add(new CharacterGridItemModel(character));
        }

        _backendCharacters = backendCharacters;

        // 为每个角色项加载其 Mod 列表（名称、启用状态、添加时间）。
        // 每个 Mod 都可能需要一次设置文件读取，串行执行会在首次进入页面时长时间占用 UI 线程，
        // 因此把整段读取放到后台线程并限制并发度，最后只把结果写回模型。
        var modLists = _backendCharacters
            .Select(characterGridItemModel => (Item: characterGridItemModel,
                ModList: SkinManagerService.GetCharacterModList(characterGridItemModel.Character)))
            .ToArray();

        var characterModItems = new List<CharacterModItem>[modLists.Length];

        await Task.Run(() => Parallel.ForEachAsync(
            Enumerable.Range(0, modLists.Length),
            new ParallelOptions { MaxDegreeOfParallelism = MaxModSettingsReadConcurrency },
            async (index, _) =>
            {
                var (_, modList) = modLists[index];
                var items = new List<CharacterModItem>();

                foreach (var skinModEntry in modList.Mods)
                {
                    var modSettings = await skinModEntry.Mod.Settings.TryReadSettingsAsync(true).ConfigureAwait(false);

                    items.Add(new CharacterModItem(skinModEntry.Mod.GetDisplayName(), skinModEntry.IsEnabled,
                        modSettings?.DateAdded ?? default));
                }

                characterModItems[index] = items;
            }));

        for (var index = 0; index < modLists.Length; index++)
        {
            modLists[index].Item.SetMods(characterModItems[index] ?? []);
        }


        InitializeSorters();

        if (typeof(ICharacter).IsAssignableFrom(firstType))
        {
            var backendCharactersList = _backendCharacters.Select(x => x.Character).Cast<ICharacter>().ToList();
            var distinctReleaseDates = backendCharactersList
                .Where(ch => ch.ReleaseDate != default)
                .DistinctBy(ch => ch.ReleaseDate)
                .Count();

            // 所有角色发布时间相同时，发布时间排序没有意义，移除该选项
            if (distinctReleaseDates == 1 &&
                SortingMethods.FirstOrDefault(x => x.SortingMethodType == GridItemSorter.ReleaseDateSortName) is
                { } releaseDateSortingMethod)
            {
                SortingMethods.Remove(releaseDateSortingMethod);
            }

            DockPanelVM.Initialize();
            DockPanelVM.FilterElementSelected += FilterElementSelected;
        }

        var modPresets = await ModPresetHandlerService.GetModPresetsAsync();
        modPresets.ForEach(preset =>
            ModPresets.Add(new CharactersViewModels.ModPresetEntryVm(preset.Name, ApplyPresetCommand)));

        // 添加通知
        await RefreshNotificationsAsync();

        // 启用了多个皮肤的角色 Id
        await RefreshMultipleModsWarningAsync();

        // ShowOnlyModsCharacters（仅显示有 Mod 的角色）
        // 恢复上次离开页面时的筛选条件与排序设置
        var settings =
            await LocalSettingsService
                .ReadOrCreateSettingAsync<CharacterOverviewSettings>(CharacterOverviewSettings.GetKey(_category));
        if (settings.ShowOnlyCharactersWithMods)
        {
            ShowOnlyCharactersWithMods = true;
            _filters[FilterType.HasMods] = new GridFilter(characterGridItem =>
                SkinManagerService.GetCharacterModList(characterGridItem.Character).Mods.Any());
        }

        if (settings.ShowOnlyModsWithNotifications)
        {
            ShowOnlyModsWithNotifications = true;
            _filters[FilterType.HasModNotifications] =
                new GridFilter(characterGridItemModel => characterGridItemModel.Notification);
        }

        if (settings.ShowOnlyCharactersWithEnabledMods)
        {
            ShowOnlyWithEnabledMods = true;
            _filters[FilterType.HasEnabledMods] = new GridFilter(characterGridItemModel => characterGridItemModel.Mods.Any(m => m.IsEnabled));
        }


        SortByDescending = settings.SortByDescending;

        var sorter = SortingMethods.FirstOrDefault(x => x.SortingMethodType == settings.SortingMethod);

        SelectedSortingMethod = sorter ?? SortingMethods.First();


        _isNavigating = false;
        ResetContent();

        // 如果上一页是角色详情页，则滚动到对应的角色项
        var lastPageType = NavigationService.GetNavigationHistory().SkipLast(1).LastOrDefault();
        if (lastPageType?.PageType == typeof(CharacterDetailsPage) ||
            lastPageType?.PageType == typeof(CharacterDetailsViewModel))
        {
            InternalName? internalName = null;

            if (lastPageType.Parameter is CharacterGridItemModel characterGridModel)
            {
                internalName = characterGridModel.Character.InternalName;
            }
            else if (lastPageType.Parameter is INameable modObject)
            {
                internalName = modObject.InternalName;
            }
            else if (lastPageType.Parameter is string modObjectString)

            {
                internalName = new InternalName(modObjectString);
            }

            if (internalName is null)
                return;

            var characterGridItemModel = FindCharacterByInternalName(internalName);
            if (characterGridItemModel is not null)
            {
                OnScrollToCharacter?.Invoke(this, new ScrollToCharacterArgs(characterGridItemModel));
            }
        }
    }

    /// <summary>检测同一角色同时启用了多个皮肤 Mod 的情况，并在对应网格项上显示警告。</summary>
    private async Task RefreshMultipleModsWarningAsync()
    {
        var charactersWithMultipleMods = SkinManagerService.CharacterModLists
            .Where(x => x.Mods.Count(mod => mod.IsEnabled) > 1);

        var charactersWithMultipleActiveSkins = new HashSet<InternalName>();
        await Task.Run(async () =>
        {
            foreach (var modList in charactersWithMultipleMods)
            {
                // 支持多 Mod 的角色无需警告
                if (GameService.IsMultiMod(modList.Character))
                    continue;

                if (modList.Character is ICharacter { Skins.Count: > 1 } character)
                {
                    var addWarning = false;
                    var subSkinsFound = new List<ICharacterSkin>();
                    foreach (var characterSkinEntry in modList.Mods)
                    {
                        if (!characterSkinEntry.IsEnabled)
                            continue;

                        // 推断该 Mod 实际作用的子皮肤，优先使用 Mod 设置中的皮肤覆盖
                        var subSkin = ModCrawlerService.GetFirstSubSkinRecursive(characterSkinEntry.Mod.FullPath);
                        var modSettingsResult = await ModSettingsService.GetSettingsAsync(characterSkinEntry.Id);


                        var mod = ModModel.FromMod(characterSkinEntry);


                        if (modSettingsResult is ModSettings settings)
                            mod.WithModSettings(settings);

                        if (!mod.CharacterSkinOverride.IsNullOrEmpty())
                            subSkin = GameService.GetCharacterByIdentifier(character.InternalName)?.Skins
                                .FirstOrDefault(x => SkinVM.FromSkin(x).InternalNameEquals(mod.CharacterSkinOverride));

                        if (subSkin is null)
                            continue;


                        // 两个已启用的 Mod 指向同一子皮肤，说明存在冲突
                        if (subSkinsFound.All(foundSubSkin =>
                                !subSkin.InternalNameEquals(foundSubSkin)))
                        {
                            subSkinsFound.Add(subSkin);
                            continue;
                        }


                        addWarning = true;
                        break;
                    }

                    // 子皮肤冲突，或角色本身只有一个皮肤却启用了多个不同皮肤 Mod
                    if (addWarning || subSkinsFound.Count > 1 && character.Skins.Count == 1)
                        charactersWithMultipleActiveSkins.Add(modList.Character.InternalName);
                }
                else if (modList.Mods.Count(modEntry => modEntry.IsEnabled) >= 2)
                {
                    charactersWithMultipleActiveSkins.Add(modList.Character.InternalName);
                }
            }
        });


        foreach (var characterGridItemModel in _backendCharacters)
        {
            if (charactersWithMultipleActiveSkins.Contains(characterGridItemModel.Character.InternalName))
            {
                if (GameService.IsMultiMod(characterGridItemModel.Character))
                    continue;

                characterGridItemModel.Warning = true;
            }
            else
            {
                characterGridItemModel.Warning = false;
            }
        }
    }

    /// <summary>重新读取各角色 Mod 的通知，并更新网格项上的通知标记。</summary>
    private async Task RefreshNotificationsAsync()
    {
        foreach (var character in _characters)
        {
            var characterGridItemModel = FindCharacterByInternalName(character.InternalName);
            if (characterGridItemModel is null)
                continue;

            var characterMods = SkinManagerService.GetCharacterModList(character).Mods;

            var notifications = new List<ModNotification>();
            foreach (var characterSkinEntry in characterMods)
            {
                var modNotification = await ModNotificationManager.GetNotificationsForModAsync(characterSkinEntry.Id);
                notifications.AddRange(modNotification);
            }

            if (!notifications.Any())
            {
                characterGridItemModel.Notification = false;
                characterGridItemModel.NotificationType = AttentionType.None;
            }

            // “新增”与“有更新”优先展示，其他通知类型不覆盖
            foreach (var modNotification in notifications)
            {
                if (modNotification.AttentionType == AttentionType.Added ||
                    modNotification.AttentionType == AttentionType.UpdateAvailable)
                {
                    characterGridItemModel.Notification = true;
                    characterGridItemModel.NotificationType = modNotification.AttentionType;
                }
            }
        }
    }

    /// <summary>离开本页时取消对忙碌状态与 Elevator 状态事件的订阅。</summary>
    public void OnNavigatedFrom()
    {
        BusyService.BusyChanged -= OnBusyChangedHandler;
        ElevatorService.PropertyChanged -= ElevatorStatusChangedHandler;
    }

    // Elevator 状态变化时刷新“在游戏中刷新 Mod”命令的可用性
    private void ElevatorStatusChangedHandler(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ElevatorService.ElevatorStatus))
            RefreshModsInGameCommand.NotifyCanExecuteChanged();
    }

    /// <summary>点击角色项时导航到角色详情页，并传递动画衔接所需的数据。</summary>
    [RelayCommand]
    private Task CharacterClicked(CharacterGridItemModel characterModel)
    {
        NavigationService.SetListDataItemForNextConnectedAnimation(characterModel);

        NavigationService.NavigateToCharacterDetails(characterModel.Character.InternalName);

        return Task.CompletedTask;
    }

    /// <summary>是否只显示含有 Mod 的角色/物品。</summary>
    [ObservableProperty]
    public partial bool ShowOnlyCharactersWithMods { get; set; } = false;

    /// <summary>切换“仅显示含有 Mod”筛选，并持久化该设置。</summary>
    [RelayCommand]
    private async Task ShowCharactersWithModsAsync()
    {
        if (ShowOnlyCharactersWithMods)
        {
            ShowOnlyCharactersWithMods = false;

            _filters.Remove(FilterType.HasMods);

            ResetContent();
            var settingss = await ReadCharacterSettings();


            settingss.ShowOnlyCharactersWithMods = ShowOnlyCharactersWithMods;

            await SaveCharacterSettings(settingss);

            return;
        }

        _filters[FilterType.HasMods] = new GridFilter(characterGridItem =>
            SkinManagerService.GetCharacterModList(characterGridItem.Character.InternalName).Mods.Any());

        ShowOnlyCharactersWithMods = true;

        ResetContent();

        var settings = await ReadCharacterSettings();

        settings.ShowOnlyCharactersWithMods = ShowOnlyCharactersWithMods;

        await SaveCharacterSettings(settings).ConfigureAwait(false);
    }

    /// <summary>是否只显示带有 Mod 通知的角色/物品。</summary>
    [ObservableProperty]
    public partial bool ShowOnlyModsWithNotifications { get; set; }

    /// <summary>切换“仅显示有通知”筛选，并持久化该设置。</summary>
    [RelayCommand]
    private async Task ShowOnlyCharactersWithModNotificationsAsync()
    {
        if (ShowOnlyModsWithNotifications)
        {
            ShowOnlyModsWithNotifications = false;

            _filters.Remove(FilterType.HasModNotifications);

            ResetContent();
            var settingss = await ReadCharacterSettings();


            settingss.ShowOnlyModsWithNotifications = ShowOnlyModsWithNotifications;

            await SaveCharacterSettings(settingss);

            return;
        }

        _filters[FilterType.HasModNotifications] = new GridFilter(characterGridItem =>
            characterGridItem.Notification);

        ShowOnlyModsWithNotifications = true;

        ResetContent();

        var settings = await ReadCharacterSettings();

        settings.ShowOnlyModsWithNotifications = ShowOnlyModsWithNotifications;

        await SaveCharacterSettings(settings).ConfigureAwait(false);
    }

    /// <summary>是否只显示启用了 Mod 的角色/物品。</summary>
    [ObservableProperty]
    public partial bool ShowOnlyWithEnabledMods { get; set; }

    /// <summary>切换“仅显示启用了 Mod”筛选，并持久化该设置。</summary>
    [RelayCommand]
    private async Task ShowOnlyCharactersWithEnabledMods()
    {
        if (ShowOnlyWithEnabledMods)
        {
            ShowOnlyWithEnabledMods = false;

            _filters.Remove(FilterType.HasEnabledMods);

            ResetContent();

            var settingss = await ReadCharacterSettings();

            settingss.ShowOnlyCharactersWithEnabledMods = ShowOnlyWithEnabledMods;

            await SaveCharacterSettings(settingss);

            return;
        }

        _filters[FilterType.HasEnabledMods] = new GridFilter(characterGridItem => characterGridItem.Mods.Any(m => m.IsEnabled));

        ShowOnlyWithEnabledMods = true;

        ResetContent();

        var settings = await ReadCharacterSettings();

        settings.ShowOnlyCharactersWithEnabledMods = ShowOnlyWithEnabledMods;

        await SaveCharacterSettings(settings).ConfigureAwait(false);
    }


    /// <summary>右键菜单中置顶/取消置顶按钮的文本。</summary>
    [ObservableProperty]
    public partial string PinText { get; set; } = DefaultPinText;

    /// <summary>右键菜单中置顶/取消置顶按钮的图标字符。</summary>
    [ObservableProperty]
    public partial string PinGlyph { get; set; } = DefaultPinGlyph;

    const string DefaultPinGlyph = "\uE718";
    const string DefaultPinText = "Pin To Top";
    const string DefaultUnpinGlyph = "\uE77A";
    const string DefaultUnpinText = "Unpin Character";

    /// <summary>右键点击角色项时调用，根据其置顶状态刷新菜单项文本与图标。</summary>
    public void OnRightClickContext(CharacterGridItemModel clickedCharacter)
    {
        ClearNotificationsCommand.NotifyCanExecuteChanged();
        DisableCharacterModsCommand.NotifyCanExecuteChanged();
        if (clickedCharacter.IsPinned)
        {
            PinText = DefaultUnpinText;
            PinGlyph = DefaultUnpinGlyph;
        }
        else
        {
            PinText = DefaultPinText;
            PinGlyph = DefaultPinGlyph;
        }
    }

    /// <summary>切换角色的置顶状态，并保存置顶列表。</summary>
    [RelayCommand]
    private async Task PinCharacterAsync(CharacterGridItemModel character)
    {
        if (character.IsPinned)
        {
            character.IsPinned = false;

            ResetContent();

            var settingss = await ReadCharacterSettings();

            var pinedCharacterss = _backendCharacters.Where(ch => ch.IsPinned)
                .Select(ch => ch.Character.InternalName.Id)
                .ToArray();
            settingss.PinedCharacters = pinedCharacterss;
            await SaveCharacterSettings(settingss);
            return;
        }


        character.IsPinned = true;

        ResetContent();

        var settings = await ReadCharacterSettings();

        var pinedCharacters = _backendCharacters
            .Where(ch => ch.IsPinned)
            .Select(ch => ch.Character.InternalName.Id)
            .ToArray();

        settings.PinedCharacters = pinedCharacters;

        await SaveCharacterSettings(settings).ConfigureAwait(false);
    }


    // 仅当角色存在通知时才允许清除
    private bool CanClearNotifications(CharacterGridItemModel? character)
    {
        return character?.Notification ?? false;
    }

    /// <summary>清除指定角色的全部 Mod 通知并刷新通知标记。</summary>
    [RelayCommand(CanExecute = nameof(CanClearNotifications))]
    private async Task ClearNotificationsAsync(CharacterGridItemModel character)
    {
        await ModNotificationManager.ClearModNotificationsAsync(character.Character.InternalName);
        await RefreshNotificationsAsync().ConfigureAwait(false);
    }

    // 仅当角色至少有一个已启用的 Mod 时才允许禁用
    private bool CanDisableCharacterMods(CharacterGridItemModel? character) =>
        character is not null && character.Mods.Any(m => m.IsEnabled);

    /// <summary>禁用指定角色下所有已启用的 Mod。</summary>
    [RelayCommand(CanExecute = nameof(CanDisableCharacterMods))]
    private async Task DisableCharacterMods(CharacterGridItemModel character)
    {
        var updatedMods = new List<CharacterModItem>();
        try
        {
            await Task.Run(async () =>
            {
                var modList = SkinManagerService.GetCharacterModList(character.Character);
                var mods = modList.Mods.ToArray();
                foreach (var modEntry in mods)
                {
                    if (modList.IsModEnabled(modEntry.Mod))
                    {
                        modList.DisableMod(modEntry.Id);
                    }

                    var modSettings = await modEntry.Mod.Settings.TryReadSettingsAsync(true).ConfigureAwait(false);

                    updatedMods.Add(new CharacterModItem(modEntry.Mod.GetDisplayName(), modEntry.IsEnabled, modSettings?.DateAdded ?? default));
                }
            });
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Error disabling mods for character {Character}", character.Character.InternalName);
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ErrorDisablingMods", "Error disabling mods"), e.Message, TimeSpan.FromSeconds(6));
            return;
        }

        character.SetMods(updatedMods);
        await RefreshMultipleModsWarningAsync();
        NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ModsDisabled", "Mods Disabled"), $"Alls mods for {character.Character.DisplayName} have been disabled", null);
    }

    /// <summary>在资源管理器中打开指定角色的 Mod 文件夹；若不存在则先创建。</summary>
    [RelayCommand]
    private async Task OpenCharacterFolderAsync(CharacterGridItemModel? character)
    {
        if (character is null)
            return;
        var modList = SkinManagerService.GetCharacterModList(character.Character);

        var directoryToOpen = new DirectoryInfo(modList.AbsModsFolderPath);
        if (!directoryToOpen.Exists)
        {
            modList.InstantiateCharacterFolder();
            directoryToOpen.Refresh();

            if (!directoryToOpen.Exists)
            {
                var parentDir = directoryToOpen.Parent;

                if (parentDir is null)
                {
                    Logger.LogError("Could not find parent directory of {Directory}", directoryToOpen.FullName);
                    return;
                }

                // 角色文件夹无法创建时，退而打开其父目录
                directoryToOpen = parentDir;
            }
        }

        await Launcher.LaunchFolderAsync(
            await StorageFolder.GetFolderFromPathAsync(directoryToOpen.FullName));
    }

    // 读取当前分类的页面设置（筛选、排序、置顶等）
    private Task<CharacterOverviewSettings> ReadCharacterSettings() =>
        LocalSettingsService
            .ReadOrCreateSettingAsync<CharacterOverviewSettings>(CharacterOverviewSettings.GetKey(_category));

    // 保存当前分类的页面设置
    private Task SaveCharacterSettings(CharacterOverviewSettings settings) =>
        LocalSettingsService.SaveSettingAsync(CharacterOverviewSettings.GetKey(_category), settings);


    /// <summary>启动 3DMigoto 模型导入器，并弹出进程选择对话框。</summary>
    [RelayCommand]
    private async Task Start3DmigotoAsync() =>
        await SimpleSelectProcessDialogVM.InternalStart(ThreeDMigtoProcessManager,
            SimpleSelectProcessDialogVM.StartType.ModelImporter);


    /// <summary>启动游戏，并弹出进程选择对话框。</summary>
    [RelayCommand]
    private async Task StartGenshinAsync() =>
        await SimpleSelectProcessDialogVM.InternalStart(GenshinProcessManager,
            SimpleSelectProcessDialogVM.StartType.Game);

    // 仅当 Elevator 正在运行时才能刷新游戏内 Mod
    private bool CanRefreshModsInGame()
    {
        return ElevatorService.ElevatorStatus == ElevatorStatus.Running;
    }

    /// <summary>通知 Elevator 刷新游戏内已加载的 Mod。</summary>
    [RelayCommand(CanExecute = nameof(CanRefreshModsInGame))]
    private async Task RefreshModsInGameAsync()
    {
        Logger.LogDebug("Refreshing Mods In Game");
        await ElevatorService.RefreshGenshinMods();
    }

    /// <summary>是否正在处理拖放添加 Mod 的操作，用于避免重复处理。</summary>
    [ObservableProperty]
    public partial bool IsAddingMod { get; set; } = false;

    /// <summary>将拖放到角色项上的文件/文件夹作为 Mod 安装到该角色。</summary>
    public async Task ModDroppedOnCharacterAsync(CharacterGridItemModel characterGridItemModel,
        IReadOnlyList<IStorageItem> storageItems)
    {
        if (IsAddingMod)
        {
            Logger.LogWarning("Already adding mod");
            return;
        }

        var modList =
            SkinManagerService.CharacterModLists.FirstOrDefault(x =>
                x.Character.InternalNameEquals(characterGridItemModel.Character));
        if (modList is null)
        {
            Logger.LogWarning("No mod list found for character {Character}",
                characterGridItemModel.Character.InternalName);
            return;
        }

        try
        {
            IsAddingMod = true;
            await ModDragAndDropService.AddStorageItemFoldersAsync(modList, storageItems);
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Error adding mod");
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ErrorAddingMod", "Error adding mod"), e.Message, TimeSpan.FromSeconds(10));
        }
        finally
        {
            IsAddingMod = false;
        }
    }

    /// <summary>将拖放到角色项上的 GameBanana 链接交给拖放服务处理，以打开 Mod 页面窗口。</summary>
    public async Task ModUrlDroppedOnCharacterAsync(CharacterGridItemModel characterGridItemModel, Uri uri)
    {
        if (IsAddingMod)
        {
            Logger.LogWarning("Already adding mod");
            return;
        }

        var modList = SkinManagerService.CharacterModLists.FirstOrDefault(x => x.Character.InternalNameEquals(characterGridItemModel.Character));
        if (modList is null)
        {
            Logger.LogWarning("No mod list found for character {Character}",
                characterGridItemModel.Character.InternalName);
            return;
        }

        // 仅接受 GameBanana 的 Mod 页面链接
        if (!GameBananaUrlHelper.TryGetModIdFromUrl(uri, out _))
        {
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/InvalidGameBananaModPageLink", "Invalid GameBanana mod page link"), "", null);
            return;
        }

        try
        {
            IsAddingMod = true;
            await ModDragAndDropService.AddModFromUrlAsync(modList, uri);
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Error opening mod page window");
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ErrorOpeningModPageWindow", "Error opening mod page window"), e.Message, TimeSpan.FromSeconds(10));
        }
        finally
        {
            IsAddingMod = false;
        }
    }


    // 在页面数据源中按内部名称查找角色项
    private CharacterGridItemModel? FindCharacterByInternalName(string internalName)
    {
        return _backendCharacters.FirstOrDefault(x =>
            x.Character.InternalNameEquals(internalName));
    }


    /// <summary>切换到指定排序方式并保存到页面设置。</summary>
    [RelayCommand]
    private async Task SortBy(IEnumerable<GridItemSortingMethod> methodTypes)
    {
        if (_isNavigating)
            return;
        var sortingMethodType = methodTypes.First();

        ResetContent();

        var settings = await ReadCharacterSettings();
        settings.SortingMethod = sortingMethodType.SortingMethodType;
        await SaveCharacterSettings(settings).ConfigureAwait(false);
    }


    /// <summary>反转当前排序方向并保存到页面设置。</summary>
    [RelayCommand]
    private async Task InvertSorting()
    {
        ResetContent();

        var settings = await ReadCharacterSettings();
        settings.SortByDescending = SortByDescending;
        await SaveCharacterSettings(settings).ConfigureAwait(false);
    }

    /// <summary>立即检查指定角色下所有 Mod 是否有更新（忽略上次检查时间）。</summary>
    [RelayCommand]
    private void CheckForUpdatesForCharacter(object? characterGridItemModel)
    {
        if (characterGridItemModel is not CharacterGridItemModel character)
            return;

        var modList = SkinManagerService.GetCharacterModList(character.Character);
        if (modList is null)
        {
            Logger.LogWarning("No mod list found for character {Character}", character.Character.InternalName);
            return;
        }

        var check = ModCheckRequest.ForCharacter(character.Character);

        ModUpdateAvailableChecker.CheckNow(check.WithIgnoreLastChecked());
    }


    /// <summary>根据当前分类构建可用的排序方式列表，并指定固定的首尾项。</summary>
    private void InitializeSorters()
    {
        var lastCharacters = new List<CharacterGridItemModel>
        {
            FindCharacterByInternalName(GameService.GlidersCharacterInternalName)!,
            FindCharacterByInternalName(GameService.WeaponsCharacterInternalName)!
        };

        var othersCharacter = _backendCharacters.FirstOrDefault(ch =>
            ch.Character.InternalName.Id.Contains("Others", StringComparison.OrdinalIgnoreCase));

        var alphabetical = new GridItemSortingMethod(GridItemSorter.Alphabetical, othersCharacter, lastCharacters);
        SortingMethods.Add(alphabetical);

        var byModCount = new GridItemSortingMethod(GridItemSorter.ModCount, othersCharacter, lastCharacters);
        SortingMethods.Add(byModCount);


        var byModRecentlyAdded = new GridItemSortingMethod(GridItemSorter.ModRecentlyAdded, othersCharacter, lastCharacters);
        SortingMethods.Add(byModRecentlyAdded);

        if (_category.ModCategory == ModCategory.Character)
        {
            SortingMethods.Add(new GridItemSortingMethod(GridItemSorter.ReleaseDate, othersCharacter, lastCharacters));
            SortingMethods.Add(new GridItemSortingMethod(GridItemSorter.Rarity, othersCharacter, lastCharacters));
        }

        if (_category.ModCategory == ModCategory.Weapons)
        {
            SortingMethods.Add(new GridItemSortingMethod(GridItemSorter.Rarity, othersCharacter, lastCharacters));
        }
    }


    /// <summary>应用选中的 Mod 预设，并在完成后刷新警告与网格内容。</summary>
    [RelayCommand(CanExecute = nameof(IsNotBusy))]
    private async Task ApplyPreset(object? modPresetObject)
    {
        if (modPresetObject is not CharactersViewModels.ModPresetEntryVm modPresetEntryVm)
            return;

        var presetName = modPresetEntryVm.Name;

        // 应用预设期间将页面标记为忙碌，阻止重复操作
        using var _ = BusyService.SetPageBusy(this);

        var result = await Task.Run(() => ModPresetHandlerService.ApplyModPresetAsync(presetName));
        await RefreshMultipleModsWarningAsync();
        ResetContent();

        if (result.Notification is not null)
            NotificationManager.ShowNotification(result.Notification);
    }


    // 响应忙碌状态变化，并切回 UI 线程更新绑定属性
    private void OnBusyChangedHandler(object? sender, BusyChangedEventArgs args)
    {
        UiDispatcher.TryEnqueue(() =>
        {
            if (args.IsKey(this))
                IsBusy = args.IsBusy;
        });
    }

    /// <summary>
    /// 角色网格的排序方式。在基类排序结果的基础上，将已置顶的角色额外移动到列表前部。
    /// </summary>
    public sealed class GridItemSortingMethod(
        Sorter<CharacterGridItemModel> sortingMethodType,
        CharacterGridItemModel? firstItem = null,
        ICollection<CharacterGridItemModel>? lastItems = null)
        : SortingMethod<CharacterGridItemModel>(sortingMethodType, firstItem, lastItems)
    {
        // 排序完成后，将置顶角色依次插到列表前部（若存在固定首项则从索引 1 开始）
        protected override void PostSortAction(List<CharacterGridItemModel> sortedList)
        {
            var pinnedCharacters = sortedList.Where(x => x.IsPinned).ToArray();
            if (pinnedCharacters.Length == 0)
                return;
            var pinnedStartIndex = FirstItem is not null ? 1 : 0;
            foreach (var pinnedCharacter in pinnedCharacters)
            {
                if (pinnedCharacter == FirstItem)
                    continue;
                sortedList.Remove(pinnedCharacter);
                sortedList.Insert(pinnedStartIndex, pinnedCharacter);
                pinnedStartIndex++;
            }
        }
    }

    /// <summary>角色网格支持的排序器集合，每项提供排序名称与比较函数。</summary>
    public sealed class GridItemSorter : Sorter<CharacterGridItemModel>
    {
        private GridItemSorter(string sortingMethodType, SortFunc firstSortFunc, AdditionalSortFunc? secondSortFunc = null,
            AdditionalSortFunc? thirdSortFunc = null) : base(sortingMethodType, firstSortFunc, secondSortFunc, thirdSortFunc)
        {
        }

        /// <summary>字母顺序排序的显示名称。</summary>
        public const string AlphabeticalSortName = "Alphabetical";

        /// <summary>按显示名称字母顺序排序。</summary>
        public static GridItemSorter Alphabetical { get; } =
            new(
                AlphabeticalSortName,
                (characters, isDescending) =>
                    isDescending
                        ? characters.OrderByDescending(x => x.Character.DisplayName)
                        : characters.OrderBy(x => x.Character.DisplayName
                        ));


        /// <summary>发布时间排序的显示名称。</summary>
        public const string ReleaseDateSortName = "Release Date";

        /// <summary>按角色发布时间排序，同一时间再按名称排序。</summary>
        public static GridItemSorter ReleaseDate { get; } =
            new(
                ReleaseDateSortName,
                (characters, isDescending) =>
                    !isDescending
                        ? characters.OrderByDescending(x => ((ICharacter)x.Character).ReleaseDate)
                        : characters.OrderBy(x => ((ICharacter)x.Character).ReleaseDate),
                (characters, _) =>
                    characters.ThenBy(x => x.Character.DisplayName
                    ));


        /// <summary>稀有度排序的显示名称。</summary>
        public const string RaritySortName = "Rarity";

        /// <summary>按稀有度排序，同一稀有度再按名称排序。</summary>
        public static GridItemSorter Rarity { get; } =
            new(
                RaritySortName,
                (characters, isDescending) =>
                    !isDescending
                        ? characters.OrderByDescending(x => ((IRarity)x.Character).Rarity)
                        : characters.OrderBy(x => ((IRarity)x.Character).Rarity),
                (characters, _) =>
                    characters.ThenBy(x => x.Character.DisplayName
                    ));


        /// <summary>Mod 数量排序的显示名称。</summary>
        public const string ModCountSortName = "Mod Count";

        /// <summary>按 Mod 数量排序，数量相同时再按名称排序。</summary>
        public static GridItemSorter ModCount { get; } =
            new(
                ModCountSortName,
                (characters, isDescending) =>
                    !isDescending
                        ? characters.OrderByDescending(x => x.ModCount)
                        : characters.OrderBy(x => x.ModCount),
                (characters, _) =>
                    characters.ThenBy(x => x.Character.DisplayName
                    ));


        /// <summary>“最近添加的 Mod”排序的显示名称。</summary>
        public const string ModRecentlyAddedName = "Recently Added Mods";

        /// <summary>按最近添加的 Mod 时间排序；无有效时间时升序使用最大值、降序使用最小值，使其排在末尾。</summary>
        public static GridItemSorter ModRecentlyAdded { get; } =
            new(
                ModRecentlyAddedName,
                (characters, isDescending) =>
                    !isDescending
                        ? characters.OrderByDescending(x =>
                        {
                            var validDates = x.Mods.Where(mod => mod.DateAdded != default).Select(mod => mod.DateAdded)
                                .ToArray();
                            if (validDates.Any())
                                return validDates.Max();
                            else
                                return DateTime.MinValue;
                        })
                        : characters.OrderBy(x =>
                        {
                            var validDates = x.Mods.Where(mod => mod.DateAdded != default).Select(mod => mod.DateAdded)
                                .ToArray();
                            if (validDates.Any())
                                return validDates.Min();
                            else
                                return DateTime.MaxValue;
                        }),
                (characters, _) =>
                    characters.ThenBy(x => x.Character.DisplayName
                    ));
    }

    /// <summary>打开 Mod 随机化对话框。</summary>
    [RelayCommand]
    private Task RandomizeMods() => ModRandomizationService.ShowRandomizeModsDialog();
}

/// <summary>针对单个角色网格项的筛选条件封装。</summary>
public sealed class GridFilter
{
    private readonly Func<CharacterGridItemModel, bool> _filter;

    /// <summary>使用指定的判定函数创建筛选条件。</summary>
    public GridFilter(Func<CharacterGridItemModel, bool> filter)
    {
        _filter = filter;
    }

    /// <summary>判断单个网格项是否满足筛选条件。</summary>
    public bool Filter(CharacterGridItemModel character)
    {
        return _filter(character);
    }

    /// <summary>返回集合中满足筛选条件的项。</summary>
    public IEnumerable<CharacterGridItemModel> Filter(IEnumerable<CharacterGridItemModel> characters)
    {
        return characters.Where(Filter);
    }
}

/// <summary>页面使用的筛选条件类型。</summary>
public enum FilterType
{
    /// <summary>按元素（火、水等）筛选。</summary>
    Element,
    /// <summary>按搜索关键字筛选。</summary>
    Search,
    /// <summary>仅含有 Mod 的项。</summary>
    HasMods,
    /// <summary>仅含有 Mod 通知的项。</summary>
    HasModNotifications,
    /// <summary>仅启用了 Mod 的项。</summary>
    HasEnabledMods
}

/// <summary>请求滚动到指定角色的事件参数。</summary>
public class ScrollToCharacterArgs : EventArgs
{
    /// <summary>要滚动到的角色网格项。</summary>
    public CharacterGridItemModel Character { get; }

    /// <summary>创建滚动事件参数。</summary>
    public ScrollToCharacterArgs(CharacterGridItemModel character)
    {
        Character = character;
    }
}