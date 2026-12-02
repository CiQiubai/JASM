using System.Collections.Concurrent;

namespace GIMI_ModManager.Core.Services.GameBanana;

/// <summary>
/// GameBanana API 响应的内存缓存，按类型与键区分条目，并支持过期淘汰。
/// </summary>
internal sealed class ApiGameBananaCache
{
    private readonly ConcurrentDictionary<string, CacheEntry<object>> _cache = new();

    private readonly TimeSpan _cacheDuration = TimeSpan.FromMinutes(5);
    private readonly TimeProvider _timeProvider = TimeProvider.System;

    internal ApiGameBananaCache()
    {
    }

    internal ApiGameBananaCache(TimeSpan cacheDuration)
    {
        _cacheDuration = cacheDuration;
    }

    internal ApiGameBananaCache(TimeSpan cacheDuration, TimeProvider timeProvider)
    {
        _cacheDuration = cacheDuration;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// 获取指定键的缓存值；不存在或已过期时返回 <c>null</c>。
    /// </summary>
    public T? Get<T>(string key) where T : class
    {
        ClearExpiredEntries();

        key = CreateKey(key, typeof(T));

        if (_cache.TryGetValue(key, out var entry))
        {
            if (!entry.IsExpired)
            {
                return (T)entry.Value;
            }

            _cache.TryRemove(key, out _);
        }

        return null;
    }

    /// <summary>
    /// 获取指定类型的所有未过期缓存值。
    /// </summary>
    public T[] GetAll<T>() where T : class
    {
        ClearExpiredEntries();

        // 键前缀为类型名，据此筛选出该类型的全部条目。
        return _cache
            .Where(x => x.Key.StartsWith($"{typeof(T).Name}_"))
            .Select(x => (T)x.Value.Value)
            .ToArray();
    }


    /// <summary>
    /// 写入缓存；未指定时长时使用默认缓存时长。
    /// </summary>
    public void Set<T>(string key, T value, TimeSpan? cacheDuration = null) where T : class
    {
        ClearExpiredEntries();
        key = CreateKey(key, typeof(T));

        _cache[key] = new CacheEntry<object>(value, cacheDuration ?? _cacheDuration, _timeProvider);
    }


    /// <summary>
    /// 移除所有已过期的缓存条目。
    /// </summary>
    public void ClearExpiredEntries()
    {
        foreach (var (key, entry) in _cache.ToArray())
        {
            if (entry.IsExpired)
            {
                _cache.TryRemove(key, out _);
            }
        }
    }

    /// <summary>
    /// 清空全部缓存条目。
    /// </summary>
    public void ClearAllEntries()
    {
        _cache.Clear();
    }

    // 在键前加上类型名作为前缀，避免不同类型使用相同键时相互冲突。
    private static string CreateKey(string key, Type type) => $"{type.Name}_{key}";
}

/// <summary>
/// 单个缓存条目，记录值、创建时间、有效期与过期判断。
/// </summary>
internal sealed class CacheEntry<T>
{
    /// <summary>缓存的值。</summary>
    public T Value { get; }

    /// <summary>条目创建时间。</summary>
    public DateTimeOffset Creation { get; }

    /// <summary>条目过期时间（创建时间 + 缓存时长）。</summary>
    public DateTimeOffset Expiration => Creation.Add(CacheDuration);

    /// <summary>条目是否已过期。</summary>
    public bool IsExpired => _timeProvider.GetUtcNow() > Expiration;

    /// <summary>缓存时长。</summary>
    public TimeSpan CacheDuration { get; }

    private readonly TimeProvider _timeProvider;

    public CacheEntry(T value, TimeSpan cacheDuration, TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
        Value = value;
        Creation = _timeProvider.GetUtcNow();
        CacheDuration = cacheDuration;
    }
}