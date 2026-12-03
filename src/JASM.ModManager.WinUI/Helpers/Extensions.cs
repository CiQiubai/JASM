using System.Collections.ObjectModel;

namespace JASM.ModManager.WinUI.Helpers;

/// <summary>
/// 通用集合扩展方法。
/// </summary>
public static class Extensions
{
    /// <summary>
    /// 将多个元素逐个添加到 <see cref="ObservableCollection{T}"/> 中。
    /// 使用逐项添加是为了让集合变更通知按元素逐个触发。
    /// </summary>
    /// <param name="collection">目标集合。</param>
    /// <param name="items">要添加的元素序列。</param>
    public static void AddRange<T>(this ObservableCollection<T> collection, IEnumerable<T> items)
    {
        foreach (var item in items)
        {
            collection.Add(item);
        }
    }
}