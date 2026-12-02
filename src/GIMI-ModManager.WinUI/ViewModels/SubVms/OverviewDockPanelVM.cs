using CommunityToolkit.Mvvm.ComponentModel;
using GIMI_ModManager.Core.GamesService;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.Diagnostics;

namespace GIMI_ModManager.WinUI.ViewModels.SubVms;

/// <summary>
/// 总览页停靠面板的视图模型，提供按元素筛选的图标列表与选中状态。
/// </summary>
public partial class OverviewDockPanelVM : ObservableRecipient
{
    /// <summary>
    /// 获取或设置日志记录器（依赖注入）。
    /// </summary>
    [Inject]
    public partial ILogger<OverviewDockPanelVM> Logger { get; set; }

    /// <summary>
    /// 获取或设置游戏服务（依赖注入）。
    /// </summary>
    [Inject]
    public partial IGameService GameService { get; set; }

    /// <summary>
    /// 当元素筛选条件发生变化时触发。
    /// </summary>
    public event EventHandler<FilterElementSelectedArgs>? FilterElementSelected;

    /// <summary>
    /// 获取或设置全部可选元素图标。
    /// </summary>
    public ObservableCollection<ElementIcon> Elements { get; set; } = new();

    /// <summary>
    /// 获取或设置当前选中的元素图标。
    /// </summary>
    public ObservableCollection<ElementIcon> SelectedElements { get; set; } = new();

    /// <summary>
    /// 获取或设置面板是否已完成初始化。
    /// </summary>
    [ObservableProperty]
    public partial bool IsInitialized { get; set; }

    /// <summary>
    /// 从游戏服务加载元素列表（排除 "None" 并反转顺序）以填充图标集合。
    /// </summary>
    public void Initialize()
    {
        var elements = GameService.GetElements().Where(e => !e.InternalNameEquals("None")).Reverse();

        foreach (var element in elements)
        {
            Elements.Add(new ElementIcon(element.DisplayName, element.ImageUri!.ToString(), element.InternalName));
        }

        IsInitialized = true;
    }

    /// <summary>
    /// 处理元素选中项变化，更新选中集合并触发筛选事件。
    /// </summary>
    /// <param name="newItems">新增选中的元素。</param>
    /// <param name="removedItems">被取消选中的元素。</param>
    public void ElementSelectionChanged(IEnumerable<ElementIcon> newItems, IEnumerable<ElementIcon> removedItems)
    {
        foreach (var elementIcon in newItems)
        {
            SelectedElements.Add(elementIcon);
        }

        foreach (var elementIcon in removedItems)
        {
            SelectedElements.Remove(elementIcon);
        }

        FilterElementSelected?.Invoke(this,
            new FilterElementSelectedArgs(SelectedElements.Select(e => e.InternalElementName)));
    }
}

/// <summary>
/// 元素筛选选中事件的数据参数。
/// </summary>
public sealed class FilterElementSelectedArgs : EventArgs
{
    /// <summary>
    /// 获取当前选中元素的内部名称数组。
    /// </summary>
    public string[] InternalElementNames { get; }

    /// <summary>
    /// 初始化筛选事件参数。
    /// </summary>
    /// <param name="internalElementName">选中元素的内部名称集合。</param>
    public FilterElementSelectedArgs(IEnumerable<string> internalElementName)
    {
        InternalElementNames = internalElementName.ToArray();
    }
}

/// <summary>
/// 表示元素筛选面板中的单个元素图标条目。
/// </summary>
[DebuggerDisplay("{Element}|{ImageUri}")]
public partial class ElementIcon : ObservableObject
{
    /// <summary>
    /// 获取或设置元素显示名称。
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// 获取或设置元素图标地址。
    /// </summary>
    public string ImageUri { get; set; }

    /// <summary>
    /// 获取或设置元素内部名称。
    /// </summary>
    public string InternalElementName { get; set; }

    /// <summary>
    /// 获取或设置该元素是否被选中。
    /// </summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>
    /// 初始化元素图标条目。
    /// </summary>
    /// <param name="name">元素显示名称。</param>
    /// <param name="imageUri">元素图标地址。</param>
    /// <param name="internalElementName">元素内部名称。</param>
    public ElementIcon(string name, string imageUri, string internalElementName)
    {
        Name = name;
        ImageUri = imageUri;
        InternalElementName = internalElementName;
    }
}