namespace GIMI_ModManager.WinUI.Helpers;

/// <summary>
/// 排序器基类。按顺序执行至多三级排序函数：第一级生成初始排序，第二、三级在已有排序结果上追加排序。
/// </summary>
/// <typeparam name="T">要排序的元素类型。</typeparam>
public abstract class Sorter<T>
{
    /// <summary>
    /// 排序方式的可读名称，用于在界面中展示或持久化。
    /// </summary>
    public string SortingMethodType { get; }
    private readonly SortFunc _firstSortFunc;

    private readonly AdditionalSortFunc? _secondSortFunc;

    private readonly AdditionalSortFunc? _thirdSortFunc;


    /// <summary>
    /// 主排序函数：对原始序列执行首次排序。
    /// </summary>
    protected delegate IOrderedEnumerable<T> SortFunc(IEnumerable<T> characters,
        bool isDescending);

    /// <summary>
    /// 附加排序函数：在已排序序列上继续排序，用于实现多级排序。
    /// </summary>
    protected delegate IOrderedEnumerable<T> AdditionalSortFunc(
        IOrderedEnumerable<T> characters, bool isDescending);

    /// <summary>
    /// 创建排序器。
    /// </summary>
    /// <param name="sortingMethodType">排序方式的可读名称。</param>
    /// <param name="firstSortFunc">主排序函数。</param>
    /// <param name="secondSortFunc">可选的第二级排序函数。</param>
    /// <param name="thirdSortFunc">可选的第三级排序函数。</param>
    protected Sorter(string sortingMethodType, SortFunc firstSortFunc, AdditionalSortFunc? secondSortFunc = null,
        AdditionalSortFunc? thirdSortFunc = null)
    {
        SortingMethodType = sortingMethodType;
        _firstSortFunc = firstSortFunc;
        _secondSortFunc = secondSortFunc;
        _thirdSortFunc = thirdSortFunc;
    }

    /// <summary>
    /// 依次执行各级排序函数并返回排序结果。
    /// </summary>
    /// <param name="characters">待排序的元素序列。</param>
    /// <param name="isDescending">是否按降序排序。</param>
    /// <returns>排序后的元素序列。</returns>
    public IEnumerable<T> Sort(IEnumerable<T> characters, bool isDescending)
    {
        var sorted = _firstSortFunc(characters, isDescending);

        // 只有在配置了对应级别的排序函数时才继续追加排序。
        if (_secondSortFunc is not null)
            sorted = _secondSortFunc(sorted, isDescending);

        if (_thirdSortFunc is not null)
            sorted = _thirdSortFunc(sorted, isDescending);

        return sorted;
    }
}