using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.Entities;
using GIMI_ModManager.Core.Helpers;
using GIMI_ModManager.WinUI.Models;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;
using System.Collections.ObjectModel;

namespace GIMI_ModManager.WinUI.ViewModels;

/// <summary>
/// 模组选择器视图模型，加载可选模组、支持搜索与多选，并通过任务完成源返回选择结果。
/// </summary>
public sealed partial class ModSelectorViewModel : ObservableRecipient
{
    /// <summary>
    /// 获取或设置皮肤管理服务（依赖注入）。
    /// </summary>
    [Inject]
    public partial ISkinManagerService SkinManagerService { get; set; }

    private DispatcherQueue _dispatcherQueue = null!;
    private TaskCompletionSource<SelectionResult?> _taskCompletionSource = null!;

    private List<CharacterSkinEntry> SelectableMods { get; } = new();
    private List<ModModel> _backendModModels = new();

    /// <summary>
    /// 获取或设置列表选择模式（单选/多选等）。
    /// </summary>
    [ObservableProperty]
    public partial ListViewSelectionMode SelectionMode { get; set; }

    /// <summary>
    /// 获取用户当前选中的模组集合。
    /// </summary>
    public ObservableCollection<ModModel> SelectedMods { get; } = new();

    /// <summary>
    /// 获取或设置搜索文本。
    /// </summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary>
    /// 获取当前显示的模组集合（已应用搜索过滤）。
    /// </summary>
    public ObservableCollection<ModModel> Mods { get; } = new();

    /// <summary>
    /// 请求关闭选择器窗口时触发。
    /// </summary>
    public event EventHandler? CloseRequested;

    private CancellationToken _cancellationToken;

    /// <summary>
    /// 异步加载可选模组列表并初始化选择器。
    /// </summary>
    /// <param name="options">初始化选项，包括可选模组 ID 集合与选择模式。</param>
    /// <param name="queue">UI 线程调度队列。</param>
    /// <param name="taskCompletionSource">用于回传选择结果的任务完成源。</param>
    /// <param name="cancellationToken">取消标记。</param>
    public async Task InitializeAsync(InitOptions options, DispatcherQueue queue,
        TaskCompletionSource<SelectionResult?> taskCompletionSource,
        CancellationToken cancellationToken = default)
    {
        _cancellationToken = cancellationToken;
        _dispatcherQueue = queue;
        _taskCompletionSource = taskCompletionSource;
        SelectionMode = options.SelectionMode;

        var modModels = new List<ModModel>();
        // 读取模组与设置属于 I/O 操作，放到后台线程执行
        await Task.Run(async () =>
        {
            var mods = SkinManagerService.GetAllMods(GetOptions.All);

            foreach (var mod in mods)
            {
                // 未指定可选集合时默认所有模组都可选
                if (options.SelectableMods?.Contains(mod.Id) ?? true)
                {
                    SelectableMods.Add(mod);
                }
            }

            foreach (var characterSkinEntry in SelectableMods)
            {
                var modModel = ModModel.FromMod(characterSkinEntry);

                var modSettings =
                    await characterSkinEntry.Mod.Settings.TryReadSettingsAsync(cancellationToken: cancellationToken);

                if (modSettings is not null)
                    modModel.WithModSettings(modSettings);

                modModels.Add(modModel);
            }
        }, cancellationToken);

        modModels.OrderByDescending(m => m.DateAdded).ForEach(Mods.Add);
        _backendModModels = [.. modModels];

        SelectedMods.CollectionChanged += (sender, args) => SelectModsCommand.NotifyCanExecuteChanged();
    }

    private bool CanSelectMods() => SelectedMods.Count > 0;

    /// <summary>
    /// 确认选择：将选中模组 ID 写入结果并请求关闭窗口。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSelectMods))]
    private Task SelectMods()
    {
        var selectedMods = SelectedMods.Select(m => m.Id).ToList();
        _taskCompletionSource.SetResult(new SelectionResult(selectedMods));
        CloseRequested?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    /// <summary>
    /// 按名称、作者、角色皮肤覆盖、文件夹名或角色显示名过滤模组列表。
    /// </summary>
    /// <param name="searchText">搜索文本。</param>
    public void SearchTextChanged(string searchText)
    {
        SearchText = searchText.Trim();
        if (string.IsNullOrWhiteSpace(searchText))
        {
            Mods.Clear();
            _backendModModels.ForEach(m => Mods.Add(m));
            return;
        }

        Mods.Clear();

        foreach (var mod in _backendModModels)
        {
            if (mod.Name.Contains(searchText, StringComparison.OrdinalIgnoreCase))
            {
                Mods.Add(mod);
                continue;
            }

            if (mod.Author.Contains(searchText, StringComparison.OrdinalIgnoreCase))
            {
                Mods.Add(mod);
                continue;
            }

            if (mod.CharacterSkinOverride.Contains(searchText, StringComparison.OrdinalIgnoreCase))
            {
                Mods.Add(mod);
                continue;
            }

            if (mod.FolderName.Contains(searchText, StringComparison.OrdinalIgnoreCase))
            {
                Mods.Add(mod);
                continue;
            }

            if (mod.Character.DisplayName.Contains(searchText, StringComparison.OrdinalIgnoreCase))
            {
                Mods.Add(mod);
                continue;
            }
        }
    }
}

/// <summary>
/// 模组选择器的初始化选项。
/// </summary>
public class InitOptions
{
    /// <summary>
    /// 获取或设置允许选择的模组 ID 集合；为空表示全部可选。
    /// </summary>
    public ICollection<Guid>? SelectableMods { get; set; }

    /// <summary>
    /// 获取或设置列表选择模式，默认为单选。
    /// </summary>
    public ListViewSelectionMode SelectionMode { get; set; } = ListViewSelectionMode.Single;
}

/// <summary>
/// 模组选择结果，包含用户选中的模组 ID 集合。
/// </summary>
/// <param name="ModIds">选中的模组 ID 集合。</param>
public record SelectionResult(ICollection<Guid> ModIds);