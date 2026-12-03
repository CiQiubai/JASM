using System.Diagnostics.CodeAnalysis;

namespace JASM.ModManager.Core.Helpers;

/// <summary>
/// 通用扩展方法集合。
/// </summary>
public static class Extensions
{
    /// <summary>
    /// 比较两个绝对路径，忽略大小写与末尾的目录分隔符。
    /// </summary>
    /// <param name="absPath">第一个绝对路径。</param>
    /// <param name="absOtherPath">第二个绝对路径。</param>
    /// <returns>规范化后相同时返回 <c>true</c>。</returns>
    public static bool AbsPathCompare(this string absPath, string absOtherPath)
    {
        return Path.GetFullPath(absPath)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Equals(
                Path.GetFullPath(absOtherPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                StringComparison.CurrentCultureIgnoreCase);
    }

    /// <summary>
    /// 对序列中的每个元素执行动作；底层为 <see cref="List{T}"/> 时直接使用其 <c>ForEach</c>。
    /// </summary>
    /// <inheritdoc cref="List{T}.ForEach"/>
    public static void ForEach<T>(this IEnumerable<T> enumerable, Action<T> action)
    {
        ArgumentNullException.ThrowIfNull(enumerable);
        ArgumentNullException.ThrowIfNull(action);

        if (enumerable is List<T> list)
            list.ForEach(action);
        else
            foreach (var item in enumerable)
                action(item);
    }

    /// <summary>
    /// 判断字符串是否为 <c>null</c>、空或仅包含空白字符。
    /// </summary>
    public static bool IsNullOrEmpty([NotNullWhen(false)] this string? value)
    {
        return string.IsNullOrWhiteSpace(value);
    }


    /// <summary>
    /// 将异步序列收集为列表。
    /// </summary>
    public static async Task<List<T>> ToListAsync<T>(this IAsyncEnumerable<T> asyncEnumerable)
    {
        var list = new List<T>();

        await foreach (var item in asyncEnumerable.ConfigureAwait(false))
        {
            list.Add(item);
        }

        return list;
    }

    /// <summary>
    /// 获取字典中指定键的值；不存在时使用工厂方法创建并加入字典。
    /// </summary>
    public static T GetOrAdd<T>(this Dictionary<string, T> dictionary, string key, Func<T> createFunc)
    {
        if (dictionary.TryGetValue(key, out var value))
            return value;
        value = createFunc();
        dictionary.Add(key, value);
        return value;
    }

    /// <summary>
    /// 获取字典中指定键的值；不存在时创建 <typeparamref name="T"/> 的新实例并加入字典。
    /// </summary>
    public static T GetOrAdd<T>(this Dictionary<string, T> dictionary, string key) where T : new()
    {
        if (dictionary.TryGetValue(key, out var value))
            return value;
        value = new T();
        dictionary.Add(key, value);
        return value;
    }
}