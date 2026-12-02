using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.Core.Entities;
using GIMI_ModManager.Core.Entities.Mods.Contract;
using GIMI_ModManager.WinUI.Helpers;
using GIMI_ModManager.WinUI.Services.Notifications;
using System.Collections.ObjectModel;

namespace GIMI_ModManager.WinUI.ViewModels.CharacterDetailsViewModels.SubViewModels;

/// <summary>
/// 模组列表（表格/行）中的单行视图模型，汇总模组的显示信息、预设归属与通知。
/// </summary>
public partial class ModRowVM : ObservableObject
{
    /// <summary>
    /// 获取该行对应的模组 ID。
    /// </summary>
    public Guid Id { get; init; }

    /// <summary>
    /// 获取或设置该行是否被选中。
    /// </summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>
    /// 获取或设置模组是否已启用。
    /// </summary>
    [ObservableProperty]
    public partial bool IsEnabled { get; set; }

    /// <summary>
    /// 获取或设置模组显示名称。
    /// </summary>
    [ObservableProperty]
    public partial string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置模组文件夹名称。
    /// </summary>
    [ObservableProperty]
    public partial string FolderName { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置模组文件夹的绝对路径。
    /// </summary>
    [ObservableProperty]
    public partial string AbsFolderPath { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置模组添加时间。
    /// </summary>
    [ObservableProperty]
    public partial DateTime DateAdded { get; set; }

    /// <summary>
    /// 获取或设置格式化后的添加日期文本。
    /// </summary>
    [ObservableProperty]
    public partial string DateAddedFormated { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置模组作者。
    /// </summary>
    [ObservableProperty]
    public partial string Author { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置模组所属的预设名称集合。
    /// </summary>
    [ObservableProperty]
    public partial string[] Presets { get; set; } = [];

    /// <summary>
    /// 获取或设置预设名称拼接后的文本，用于显示。
    /// </summary>
    [ObservableProperty]
    public partial string InPresets { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置模组描述。
    /// </summary>
    [ObservableProperty]
    public partial string Description { get; set; } = string.Empty;

    /// <summary>
    /// 获取该模组相关的通知集合。
    /// </summary>
    public ObservableCollection<ModRowVM_ModNotificationVM> ModNotifications { get; } = new();

    /// <summary>
    /// 使用模组条目与设置初始化行视图模型。
    /// </summary>
    /// <param name="characterSkinEntry">模组条目。</param>
    /// <param name="modSettings">模组设置；可为空。</param>
    /// <param name="presetNames">模组所属的预设名称。</param>
    /// <param name="modNotifications">模组相关通知。</param>
    public ModRowVM(CharacterSkinEntry characterSkinEntry, ModSettings? modSettings, IEnumerable<string> presetNames,
        IEnumerable<ModNotification> modNotifications)
    {
        Id = characterSkinEntry.Mod.Id;
        UpdateModel(characterSkinEntry, modSettings, presetNames, modNotifications);
    }

    /// <summary>
    /// 使用最新的模组数据刷新行视图模型的所有属性。
    /// </summary>
    /// <param name="characterSkinEntry">模组条目。</param>
    /// <param name="modSettings">模组设置；可为空。</param>
    /// <param name="presetNames">模组所属的预设名称。</param>
    /// <param name="modNotifications">模组相关通知。</param>
    public void UpdateModel(CharacterSkinEntry characterSkinEntry, ModSettings? modSettings,
        IEnumerable<string> presetNames, IEnumerable<ModNotification> modNotifications)
    {
        IsEnabled = characterSkinEntry.IsEnabled;
        DisplayName = characterSkinEntry.Mod.GetDisplayName();
        FolderName = characterSkinEntry.Mod.Name;
        AbsFolderPath = characterSkinEntry.Mod.FullPath;
        DateAdded = modSettings?.DateAdded ?? DateTime.MinValue;
        DateAddedFormated = DateAdded.ToString("d");
        Author = modSettings?.Author ?? string.Empty;
        Description = modSettings?.Description ?? string.Empty;
        Presets = presetNames.ToArray();
        InPresets = string.Join(',', Presets);
        ModNotifications.Clear();
        ModNotifications.AddRange(modNotifications.Select(m => new ModRowVM_ModNotificationVM(m)));


        SearchableText = $"{DisplayName}{FolderName}{Author}{string.Join(null, Presets)}{DateAdded:d}{Description}";
    }

    /// <summary>
    /// 手动触发指定属性的变更通知。
    /// </summary>
    /// <param name="propertyName">属性名称；为空时表示所有属性。</param>
    public void TriggerPropertyChanged(string? propertyName) => OnPropertyChanged(propertyName ?? string.Empty);

    /// <summary>
    /// 获取用于搜索匹配的拼接文本（名称、文件夹、作者、预设、日期、描述）。
    /// </summary>
    public string SearchableText { get; private set; } = string.Empty;

    /// <summary>
    /// 获取切换启用状态的命令。
    /// </summary>
    public required IAsyncRelayCommand ToggleEnabledCommand { get; init; }

    /// <summary>
    /// 获取或设置更新模组设置的命令。
    /// </summary>
    public required IAsyncRelayCommand UpdateModSettingsCommand { get; set; }
}

/// <summary>
/// 模组通知的行视图模型。XAML 无法直接引用嵌套类型，因此独立定义。
/// </summary>
/// <param name="modNotification">源模组通知。</param>
public partial class ModRowVM_ModNotificationVM(ModNotification modNotification) : ObservableObject
{
    /// <summary>
    /// 获取通知时间。
    /// </summary>
    public DateTime Time { get; init; } = modNotification.Time;

    /// <summary>
    /// 获取通知 ID。
    /// </summary>
    public Guid Id { get; init; } = modNotification.Id;

    /// <summary>
    /// 获取通知所属的模组 ID。
    /// </summary>
    public Guid ModId { get; init; } = modNotification.ModId;

    /// <summary>
    /// 获取通知的关注类型。
    /// </summary>
    public AttentionType AttentionType { get; init; } = modNotification.AttentionType;
}

/// <summary>
/// 模组网格的排序方式集合，封装可用的排序器。
/// </summary>
public sealed class ModGridSortingMethod : SortingMethod<ModRowVM>
{
    /// <summary>
    /// 初始化排序方式。
    /// </summary>
    /// <param name="sortingMethodType">排序器名称。</param>
    /// <param name="firstItem">固定在首位的项。</param>
    /// <param name="lastItems">固定在末尾的项集合。</param>
    public ModGridSortingMethod(Sorter<ModRowVM> sortingMethodType, ModRowVM? firstItem = null,
        ICollection<ModRowVM>? lastItems = null) : base(sortingMethodType, firstItem, lastItems)
    {
    }

    /// <summary>
    /// 获取全部可用的排序器。
    /// </summary>
    public static ModRowSorter[] AllSorters { get; } =
    [
        ModRowSorter.IsEnabledSorter,
        ModRowSorter.DatedAddedSorter,
        ModRowSorter.DisplayNameSorter,
        ModRowSorter.ModFolderSorter,
        ModRowSorter.AuthSorter,
        ModRowSorter.PresetsSorter
    ];
}

/// <summary>
/// 模组行的排序器集合，定义按启用状态、添加日期、名称、文件夹、作者与预设数量排序。
/// </summary>
public sealed class ModRowSorter : Sorter<ModRowVM>
{
    private ModRowSorter(string sortingMethodType, SortFunc firstSortFunc, AdditionalSortFunc? secondSortFunc = null,
        AdditionalSortFunc? thirdSortFunc = null) : base(sortingMethodType, firstSortFunc, secondSortFunc,
        thirdSortFunc)
    {
    }

    /// <summary>
    /// 获取按启用状态排序的名称。
    /// </summary>
    public static string IsEnabledName { get; } = nameof(ModRowVM.IsEnabled);

    /// <summary>
    /// 获取按启用状态排序的排序器。
    /// </summary>
    public static ModRowSorter IsEnabledSorter { get; } = new(IsEnabledName,
        (mod, isDescending) =>
            isDescending
                ? mod.OrderByDescending(x => x.IsEnabled).ThenByDescending(x => x.DateAdded)
                    .ThenBy(x => x.DisplayName)
                : mod.OrderBy(x => x.IsEnabled).ThenByDescending(x => x.DateAdded)
                    .ThenBy(x => x.DisplayName)
    );


    public static string DateAddedName { get; } = nameof(ModRowVM.DateAdded);

    public static ModRowSorter DatedAddedSorter { get; } = new(DateAddedName,
        (mod, isDescending) =>
            isDescending
                ? mod.OrderByDescending(x => (x.DateAdded)).ThenBy(x => x.DisplayName)
                : mod.OrderBy(x => (x.DateAdded)).ThenBy(x => x.DisplayName));


    /// <summary>
    /// 获取按显示名称排序的名称。
    /// </summary>
    public static string DisplayName { get; } = nameof(ModRowVM.DisplayName);

    /// <summary>
    /// 获取按显示名称排序的排序器。
    /// </summary>
    public static ModRowSorter DisplayNameSorter { get; } = CreateStringSorter(DisplayName, vm => vm.DisplayName);

    /// <summary>
    /// 获取按模组文件夹名排序的名称。
    /// </summary>
    public static string ModFolderName { get; } = nameof(ModRowVM.FolderName);

    /// <summary>
    /// 获取按模组文件夹名排序的排序器。
    /// </summary>
    public static ModRowSorter ModFolderSorter { get; } = CreateStringSorter(ModFolderName, vm => vm.FolderName);

    /// <summary>
    /// 获取按作者排序的名称。
    /// </summary>
    public static string AuthorName { get; } = nameof(ModRowVM.Author);

    /// <summary>
    /// 获取按作者排序的排序器。
    /// </summary>
    public static ModRowSorter AuthSorter { get; } = CreateStringSorter(AuthorName, vm => vm.Author);

    /// <summary>
    /// 获取按预设数量排序的名称。
    /// </summary>
    public static string PresetsName { get; } = nameof(ModRowVM.Presets);

    /// <summary>
    /// 获取按预设数量排序的排序器。
    /// </summary>
    public static ModRowSorter PresetsSorter { get; } = new(PresetsName,
        (mod, isDescending) =>
            isDescending
                ? mod.OrderByDescending(x => (x.Presets.Length))
                    .ThenByDescending(x => x.DateAdded)
                    .ThenBy(x => x.DisplayName)
                : mod.OrderBy(x => (x.Presets.Length))
                    .ThenByDescending(x => x.DateAdded)
                    .ThenBy(x => x.DisplayName));


    private static ModRowSorter CreateStringSorter(string name, Func<ModRowVM, string> predicate) => new(name,
        (mod, isDescending) =>
            isDescending
                ? mod.OrderByDescending(predicate).ThenByDescending(x => x.DateAdded)
                : mod.OrderBy(predicate).ThenByDescending(x => x.DateAdded));
}