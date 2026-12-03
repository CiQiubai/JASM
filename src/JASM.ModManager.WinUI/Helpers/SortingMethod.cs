namespace JASM.ModManager.WinUI.Helpers;

/// <summary>
/// 排序方式封装。在 <see cref="Sorter{T}"/> 的排序结果基础上，支持把指定元素固定到首位或末位。
/// </summary>
/// <typeparam name="T">要排序的元素类型。</typeparam>
public abstract class SortingMethod<T> where T : class
{
    /// <summary>
    /// 排序方式的可读名称。
    /// </summary>
    public string SortingMethodType => _sorter.SortingMethodType;

    private readonly Sorter<T> _sorter;

    private readonly T[] _lastItems;
    private readonly T? _firstItem;

    /// <summary>
    /// 创建排序方式。
    /// </summary>
    /// <param name="sortingMethodType">底层排序器。</param>
    /// <param name="firstItem">可选的置顶元素。</param>
    /// <param name="lastItems">可选的置底元素集合。</param>
    public SortingMethod(Sorter<T> sortingMethodType, T? firstItem = null,
        IEnumerable<T>? lastItems = null)
    {
        _sorter = sortingMethodType;
        _lastItems = lastItems?.ToArray() ?? [];
        _firstItem = firstItem;
    }

    /// <summary>
    /// 需要固定在结果首位的元素。
    /// </summary>
    public T? FirstItem => _firstItem;

    /// <summary>
    /// 需要固定在结果末位的元素集合。
    /// </summary>
    public IEnumerable<T> LastItems => _lastItems;

    /// <summary>
    /// 对元素执行排序，并按需把指定元素移动到首位或末位。
    /// </summary>
    /// <param name="items">待排序的元素序列。</param>
    /// <param name="isDescending">是否按降序排序。</param>
    /// <returns>排序后的元素序列。</returns>
    public IEnumerable<T> Sort(IEnumerable<T> items, bool isDescending)
    {
        var sortedItems = _sorter.Sort(items, isDescending);


        // 没有需要固定位置的元素时直接返回排序结果。
        if (_firstItem is null && _lastItems.Length == 0)
            return sortedItems;

        var sortedList = sortedItems.ToList();

        var modifiableItems = new List<T>(sortedList);


        // 逐个取出置底元素，先移除再追加到末尾，从而保持它们在末尾的相对顺序。
        foreach (var characterGridItemModel in modifiableItems.Intersect(_lastItems))
        {
            sortedList.Remove(characterGridItemModel);
            sortedList.Add(characterGridItemModel);
        }

        if (_firstItem is not null)
        {
            sortedList.Remove(_firstItem);
            sortedList.Insert(0, _firstItem);
        }

        PostSortAction(sortedList);


        return sortedList;
    }

    /// <summary>
    /// 排序完成后的扩展点，派生类可在此对最终列表做额外处理。
    /// </summary>
    /// <param name="sortedList">已完成排序的列表。</param>
    protected virtual void PostSortAction(List<T> sortedList)
    {
    }

    public override string ToString()
    {
        return SortingMethodType;
    }
}