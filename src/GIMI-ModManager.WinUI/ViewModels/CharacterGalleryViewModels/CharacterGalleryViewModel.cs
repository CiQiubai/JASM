using CommunityToolkit.Mvvm.ComponentModel;
using GIMI_ModManager.Core.Contracts.Entities;
using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.Entities;
using GIMI_ModManager.Core.GamesService;
using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.Core.GamesService.Models;
using GIMI_ModManager.Core.Helpers;
using GIMI_ModManager.WinUI.Contracts.Services;
using GIMI_ModManager.WinUI.Contracts.ViewModels;
using GIMI_ModManager.WinUI.Models;
using GIMI_ModManager.WinUI.Models.CustomControlTemplates;
using GIMI_ModManager.WinUI.Models.Settings;
using GIMI_ModManager.WinUI.Services;
using GIMI_ModManager.WinUI.Services.AppManagement;
using GIMI_ModManager.WinUI.Services.ModHandling;
using GIMI_ModManager.WinUI.Services.Notifications;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace GIMI_ModManager.WinUI.ViewModels.CharacterGalleryViewModels;

/// <summary>
/// 角色图库页的视图模型，以网格形式展示某个角色/对象的模组，并支持搜索、排序、切换与导航。
/// 该类通过 partial 文件拆分为命令定义等部分。
/// </summary>
public partial class CharacterGalleryViewModel : ObservableRecipient, INavigationAware
{
    [Inject]
    public partial ISkinManagerService SkinManagerService { get; set; }
    [Inject]
    public partial ILocalSettingsService LocalSettingsService { get; set; }
    [Inject]
    public partial CharacterSkinService CharacterSkinService { get; set; }
    [Inject]
    public partial ElevatorService ElevatorService { get; set; }
    [Inject]
    public partial INavigationService NavigationService { get; set; }
    [Inject]
    public partial IGameService GameService { get; set; }
    [Inject]
    public partial ILogger<CharacterGalleryViewModel> Logger { get; set; }
    [Inject]
    public partial IWindowManagerService WindowManagerService { get; set; }
    [Inject]
    public partial NotificationManager NotificationManager { get; set; }
    [Inject]
    public partial IUiDispatcher UiDispatcher { get; set; }

    private ICategory? _category;
    private IModdableObject? _moddableObject;
    private ICharacterModList? _modList;
    private ICharacterSkin? _selectedSkin;

    /// <summary>
    /// 在图库初始化完成后触发。
    /// </summary>
    public event EventHandler? Initialized;

    private readonly List<ModGridItemVm> _backendMods = new();

    /// <summary>
    /// 获取当前显示在图库网格中的模组集合。
    /// </summary>
    public ObservableCollection<ModGridItemVm> Mods { get; } = new();

    /// <summary>
    /// 获取当前角色的可选皮肤集合。
    /// </summary>
    public ObservableCollection<SelectCharacterTemplate> CharacterSkins { get; } = new();

    /// <summary>
    /// 获取侧边导航中的可改装对象列表。
    /// </summary>
    public ObservableCollection<SelectableModdableObjectVm> ModdableObjectVms { get; } = new();

    /// <summary>
    /// 获取或设置当前排序方式标识。
    /// </summary>
    [ObservableProperty]
    public partial string SelectedSortingMethod { get; set; }

    /// <summary>
    /// 获取或设置是否降序排序。
    /// </summary>
    [ObservableProperty]
    public partial bool SortByDescending { get; set; }

    /// <summary>
    /// 获取当前角色是否拥有多个皮肤。
    /// </summary>
    public bool MultipleCharacterSkins => CharacterSkins.Count > 1;

    /// <summary>
    /// 获取标题中显示的对象名称：非默认皮肤时显示皮肤名，否则显示对象名。
    /// </summary>
    public string ModdableObjectName
    {
        get
        {
            // 默认皮肤没有独立名称，此时回退到角色/对象名称
            if (_selectedSkin is not null &&
                !_selectedSkin.InternalName.Id.Contains("default", StringComparison.OrdinalIgnoreCase))
                return _selectedSkin.DisplayName;

            return _moddableObject?.DisplayName ?? "Loading...";
        }
    }

    /// <summary>
    /// 获取标题区域显示的图片地址，未加载时使用占位图。
    /// </summary>
    public Uri ModdableObjectImagePath =>
        _selectedSkin?.ImageUri ?? _moddableObject?.ImageUri ?? ModModel.PlaceholderImagePath;

    /// <summary>
    /// 获取或设置网格项的宽度。
    /// </summary>
    [ObservableProperty]
    public partial int GridItemWidth { get; set; }

    /// <summary>
    /// 获取或设置网格项的高度。
    /// </summary>
    [ObservableProperty]
    public partial int GridItemHeight { get; set; }

    /// <summary>
    /// 获取或设置是否使用单选模式。
    /// </summary>
    [ObservableProperty]
    public partial bool IsSingleSelection { get; set; }

    /// <summary>
    /// 获取或设置图库是否正在加载；忙碌时禁用大部分命令。
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ToggleViewCommand), nameof(ToggleModCommand),
        nameof(ToggleSingleSelectionCommand), nameof(SetHeightWidthCommand), nameof(OpenModFolderCommand),
        nameof(OpenModUrlCommand), nameof(NavigateToModObjectCommand), nameof(ToggleNavPaneCommand),
        nameof(DeleteModCommand))]
    public partial bool IsBusy { get; set; }

    private bool _isNavigating;
    [ObservableProperty]
    public partial string IsInitializingMods { get; set; } = "true";


    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;


    [MemberNotNullWhen(false, nameof(_category), nameof(_moddableObject), nameof(_modList))]
    public bool IsNavigating
    {
        get => _isNavigating || _category is null || _moddableObject is null || _modList is null;
        set
        {
            if (value == _isNavigating)
                return;
            _isNavigating = value;
            OnPropertyChanged(string.Empty);
        }
    }

    private Task<CharacterGallerySettings> ReadCharacterGallerySettings() =>
        LocalSettingsService.ReadOrCreateSettingAsync<CharacterGallerySettings>(CharacterGallerySettings.Key);

    private Task SaveCharacterGallerySettings(CharacterGallerySettings settings) =>
        LocalSettingsService.SaveSettingAsync(CharacterGallerySettings.Key, settings);

    partial void OnInjected()
    {
        // 依赖注入完成后恢复上次保存的图库设置
        var settings = LocalSettingsService.ReadSetting<CharacterGallerySettings>(CharacterGallerySettings.Key) ??
                       new CharacterGallerySettings();
        GridItemHeight = settings.ItemHeight;
        GridItemWidth = settings.ItemDesiredWidth;
        IsSingleSelection = settings.IsSingleSelection;
        SelectedSortingMethod = settings.SortingMethod ?? "Name";
        SortByDescending = settings.SortByDescending;
        IsNavPaneVisible = settings.IsNavPaneOpen;
    }

    /// <summary>
    /// 页面导航到此视图时解析目标对象、加载皮肤与模组并初始化侧边导航。
    /// </summary>
    /// <param name="parameter">导航参数，用于确定要展示的角色/对象。</param>
    public async void OnNavigatedTo(object parameter)
    {
        var internalName = new InternalName("_");


        if (parameter is CharacterGridItemModel characterGridItemModel)
        {
            internalName = characterGridItemModel.Character.InternalName;
        }
        else if (parameter is INameable iInternalName)
        {
            internalName = iInternalName.InternalName;
        }
        else if (parameter is string internalNameString)
        {
            internalName = new InternalName(internalNameString);
        }
        else if (parameter is InternalName internalName1)
        {
            internalName = internalName1;
        }


        var moddableObject = GameService.GetModdableObjectByIdentifier(internalName);

        if (moddableObject is null)
        {
            ErrorNavigateBack();
            return;
        }

        _category = moddableObject.ModCategory;
        _moddableObject = moddableObject;
        if (_moddableObject is ICharacter character)
        {
            // 默认选中第一个皮肤，并为其建立可切换的皮肤列表
            _selectedSkin = character.Skins.First();
            foreach (var characterSkin in character.Skins)
            {
                CharacterSkins.Add(new SelectCharacterTemplate(characterSkin));
            }

            CharacterSkins.First().IsSelected = true;
        }

        OnPropertyChanged(nameof(ModdableObjectName));
        OnPropertyChanged(nameof(ModdableObjectImagePath));
        OnPropertyChanged(nameof(MultipleCharacterSkins));


        List<SelectableModdableObjectVm> moddableObjectVms = [];
        await Task.Run(() =>
        {
            var moddableObjects = GameService.GetModdableObjects(_category).AsEnumerable();

            // Check for date support
            if (typeof(IDateSupport).IsAssignableFrom(_category.ModdableObjectType))
            {
                moddableObjects = moddableObjects.OrderByDescending(m => ((IDateSupport)m).ReleaseDate);
            }

            foreach (var modObject in moddableObjects)
            {
                var vm = new SelectableModdableObjectVm(modObject, NavigateToModObjectCommand);

                if (modObject.InternalNameEquals(_moddableObject))
                    vm.IsSelected = true;

                var modList = SkinManagerService.GetCharacterModList(modObject);
                if (!vm.IsSelected && modList.Mods.Count == 0)
                    continue;

                moddableObjectVms.Add(vm);
            }

            _modList = SkinManagerService.GetCharacterModList(_moddableObject);
        });

        moddableObjectVms.ForEach(ModdableObjectVms.Add);


        await ReloadModsAsync();

        IsNavigating = false;
        IsInitializingMods = "false";
        UiDispatcher.TryEnqueue(() => Initialized?.Invoke(this, EventArgs.Empty));
    }

    private async Task ReloadModsAsync(CancellationToken cancellationToken = default)
    {
        if (_modList is null || _moddableObject is null)
            return;

        var mods = new List<CharacterSkinEntry>();
        await Task.Run(async () =>
        {
            if (_moddableObject is ICharacter { Skins.Count: > 1 } character)
            {
                var selectedSkin = _selectedSkin!;

                var skinEntries = CharacterSkinService.GetCharacterSkinEntriesForSkinAsync(selectedSkin);

                await foreach (var skinEntry in skinEntries.ConfigureAwait(false))
                {
                    mods.Add(skinEntry);
                }
            }
            else
            {
                mods.AddRange(_modList.Mods);
            }

            _backendMods.Clear();

            foreach (var skinEntry in mods)
            {
                var modVm = await MapSkinEntryToModGridItemVm(skinEntry, cancellationToken);

                _backendMods.Add(modVm);
            }
        }, cancellationToken);


        ResetContent();
    }

    public async void OnSortComboBoxSelectionChanged(string sortingMethod)
    {
        SelectedSortingMethod = sortingMethod;
        ResetContent();

        var settings = await ReadCharacterGallerySettings();
        settings.SortingMethod = sortingMethod;
        await SaveCharacterGallerySettings(settings).ConfigureAwait(false);
    }

    /// <summary>
    /// 处理排序方向切换按钮的变化，刷新内容并持久化设置。
    /// </summary>
    /// <param name="sortByDescending">是否降序。</param>
    public async void OnSortToggleButtonChanged(bool sortByDescending)
    {
        SortByDescending = sortByDescending;
        ResetContent();

        var settings = await ReadCharacterGallerySettings();
        settings.SortByDescending = sortByDescending;
        await SaveCharacterGallerySettings(settings).ConfigureAwait(false);
    }

    /// <summary>
    /// 处理搜索框文本变化并刷新网格内容。
    /// </summary>
    /// <param name="searchText">搜索文本。</param>
    public void OnSearchBoxTextChanged(string? searchText)
    {
        SearchText = searchText.IsNullOrEmpty() ? string.Empty : searchText;
        ResetContent();
    }

    private void ResetContent()
    {
        if (_modList is null || _moddableObject is null)
            return;

        var gridItemVms = SearchText.IsNullOrEmpty()
            ? _backendMods.ToList()
            : _backendMods.Where(m
                => m.FolderName.Contains(SearchText, StringComparison.OrdinalIgnoreCase) ||
                   m.Name.Contains(SearchText, StringComparison.OrdinalIgnoreCase) ||
                   m.Author.Contains(SearchText, StringComparison.OrdinalIgnoreCase)).ToList();


        switch (SelectedSortingMethod)
        {
            case "Name":
                if (SortByDescending)
                    gridItemVms.Sort((a, b) => string.Compare(b.Name, a.Name, StringComparison.Ordinal));
                else
                    gridItemVms.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.Ordinal));
                break;
            case "DateAdded":
                if (SortByDescending)
                    gridItemVms.Sort((a, b) =>
                    {
                        var dateComparison = b.DateAdded.CompareTo(a.DateAdded);
                        return dateComparison != 0 ? dateComparison : string.Compare(b.Name, a.Name, StringComparison.Ordinal);
                    });
                else
                    gridItemVms.Sort((a, b) =>
                    {
                        var dateComparison = a.DateAdded.CompareTo(b.DateAdded);
                        return dateComparison != 0 ? dateComparison : string.Compare(a.Name, b.Name, StringComparison.Ordinal);
                    });
                break;
            case "FolderName":
                if (SortByDescending)
                    gridItemVms.Sort((a, b) => string.Compare(b.FolderName, a.FolderName, StringComparison.Ordinal));
                else
                    gridItemVms.Sort((a, b) => string.Compare(a.FolderName, b.FolderName, StringComparison.Ordinal));
                break;
            default:
                gridItemVms.Sort((a, b) =>
                {
                    var dateComparison = b.DateAdded.CompareTo(a.DateAdded);
                    return dateComparison != 0 ? dateComparison : string.Compare(a.Name, b.Name, StringComparison.Ordinal);
                });
                break;
        }

        // 已启用的模组统一置顶，保持其原有相对顺序
        var enabledMods = gridItemVms.Where(m => m.IsEnabled);

        foreach (var mod in enabledMods.Reverse())
        {
            gridItemVms.Remove(mod);
            gridItemVms.Insert(0, mod);
        }

        var currentMods = Mods.ToArray();

        foreach (var mod in currentMods)
        {
            if (gridItemVms.Contains(mod))
                continue;

            Mods.Remove(mod);
        }

        foreach (var mod in gridItemVms)
        {
            if (currentMods.Contains(mod))
                continue;

            Mods.Add(mod);
        }

        Debug.Assert(Mods.Count == gridItemVms.Count);

        foreach (var mod in gridItemVms)
        {
            var newIndex = gridItemVms.IndexOf(mod);
            var oldIndex = Mods.IndexOf(mod);


            if (newIndex == Mods.IndexOf(mod))
                continue;
            if (oldIndex < 0 || oldIndex >= Mods.Count || newIndex < 0 || newIndex >= Mods.Count)
                throw new ArgumentOutOfRangeException();

            Mods.RemoveAt(oldIndex);
            Mods.Insert(newIndex, mod);
        }
    }

    private async Task UpdateGridItemAsync(CharacterSkinEntry skinEntry)
    {
        var modVm = await MapSkinEntryToModGridItemVm(skinEntry);

        var existingModVm = _backendMods.FirstOrDefault(m => m.Id == modVm.Id);

        if (existingModVm is not null)
            Update(existingModVm, modVm);
    }

    // 仅更新可能变化的字段，避免整体替换导致界面重建
    private static void Update(ModGridItemVm oldItem, ModGridItemVm newItem)
    {
        oldItem.FolderPath = newItem.FolderPath;
        oldItem.FolderName = newItem.FolderName;
        oldItem.IsEnabled = newItem.IsEnabled;
    }


    private async Task<ModGridItemVm> MapSkinEntryToModGridItemVm(CharacterSkinEntry skinEntry,
        CancellationToken cancellationToken = default)
    {
        var modModel = ModModel.FromMod(skinEntry);

        var modSettings = await skinEntry.Mod.Settings.TryReadSettingsAsync(false, cancellationToken)
            .ConfigureAwait(false);

        if (modSettings is not null)
            modModel.WithModSettings(modSettings);

        if (skinEntry.Mod.KeySwaps is not null)
        {
            var keySwaps = await skinEntry.Mod.KeySwaps.ReadKeySwapConfiguration(cancellationToken)
                .ConfigureAwait(false);

            modModel.SetKeySwaps(keySwaps);
        }

        return new ModGridItemVm(modModel, ToggleModCommand, OpenModFolderCommand, OpenModUrlCommand, DeleteModCommand);
    }


    /// <summary>
    /// 页面离开时调用，此处无需清理资源。
    /// </summary>
    public void OnNavigatedFrom()
    {
    }


    // 出错时稍作延迟再返回上一页，避免与导航动画冲突
    private void ErrorNavigateBack()
    {
        Task.Run(async () =>
        {
            await Task.Delay(500);
            UiDispatcher.TryEnqueue(() =>
            {
                if (NavigationService.CanGoBack)
                    NavigationService.GoBack();
                else
                    NavigationService.NavigateTo(typeof(CharactersViewModel).FullName!);
            });
        });
    }
}