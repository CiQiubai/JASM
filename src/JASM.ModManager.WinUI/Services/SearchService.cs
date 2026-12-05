using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.ObjectModel;

namespace JASM.ModManager.WinUI.Services;

/// <summary>
/// 通用搜索服务：对一组条目应用多个查询函数（需全部命中），并将结果发布到 <see cref="SearchResults"/>。
/// </summary>
/// <typeparam name="T">被搜索的条目类型。</typeparam>
public partial class SearchService<T> : ObservableObject
{
    private List<T> _items;

    /// <summary>当前的搜索结果集合，供界面绑定。</summary>
    [ObservableProperty]
    public partial ObservableCollection<T> SearchResults { get; set; } = new();

    private List<Func<T, string, bool>> _queryFuncs = new();

    private T? _noResultItem = default;

    /// <summary>创建搜索服务。</summary>
    /// <param name="items">初始条目集合，可为空。</param>
    public SearchService(List<T>? items = null)
    {
        _items = items ?? new List<T>();
    }

    /// <summary>替换待搜索的条目集合。</summary>
    /// <param name="items">新的条目集合。</param>
    public void SetItems(IEnumerable<T> items)
    {
        _items.Clear();
        _items.AddRange(items);
    }

    private void ResetSuggestions()
    {
        SearchResults.Clear();
    }

    /// <summary>清空搜索结果与已注册的查询函数。</summary>
    public void Reset()
    {
        ResetSuggestions();
        _queryFuncs.Clear();
    }

    /// <summary>设置无匹配结果时展示的占位条目。</summary>
    public void AddNoResultItem(T item)
    {
        _noResultItem = item;
    }


    /// <summary>注册一个查询函数；搜索时所有查询函数都需返回 <see langword="true"/> 才算匹配。</summary>
    public void AddQueryFunc(Func<T, string, bool> func)
    {
        _queryFuncs.Add(func);
    }


    /// <summary>执行搜索，将匹配结果写入 <see cref="SearchResults"/> 并返回。</summary>
    /// <param name="query">查询文本；为空时返回空结果。</param>
    /// <returns>匹配的条目集合；无匹配且设置了占位条目时，返回包含占位条目的集合。</returns>
    public ICollection<T> Search(string query)
    {
        if (_queryFuncs.Count == 0)
            throw new InvalidOperationException("No query functions were added.");
        ResetSuggestions();

        if (string.IsNullOrWhiteSpace(query))
        {
            ResetSuggestions();
            return Array.Empty<T>();
        }

        var results = _items.Where(item => _queryFuncs.All(func => func(item, query))).ToArray();

        // 无匹配时展示预置的“无结果”占位条目
        if (results.Length == 0 && _noResultItem is not null)
        {
            SearchResults.Add(_noResultItem);
            return SearchResults;
        }

        foreach (var result in results)
            SearchResults.Add(result);

        return results;
    }
}