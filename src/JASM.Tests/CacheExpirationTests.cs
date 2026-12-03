using JASM.ModManager.Core.Services.GameBanana;

namespace JASM.Tests;

/// <summary>
/// 验证 <see cref="TimeProvider"/> 接缝：缓存是否过期由注入的时钟决定，而非系统墙钟，
/// 因此无需真正等待即可测试。
/// </summary>
public class CacheExpirationTests
{
    [Fact]
    public void Get_ReturnsValue_WhileEntryIsNotExpired()
    {
        var clock = new ManualTimeProvider();
        var cache = new ApiGameBananaCache(TimeSpan.FromMinutes(5), clock);
        cache.Set("key", "value");

        clock.Advance(TimeSpan.FromMinutes(4));

        Assert.Equal("value", cache.Get<string>("key"));
    }

    [Fact]
    public void Get_ReturnsNull_OnceEntryIsExpired()
    {
        var clock = new ManualTimeProvider();
        var cache = new ApiGameBananaCache(TimeSpan.FromMinutes(5), clock);
        cache.Set("key", "value");

        clock.Advance(TimeSpan.FromMinutes(6));

        Assert.Null(cache.Get<string>("key"));
    }

    [Fact]
    public void ClearExpiredEntries_KeepsEntriesThatAreStillFresh()
    {
        var clock = new ManualTimeProvider();
        var cache = new ApiGameBananaCache(TimeSpan.FromMinutes(5), clock);
        cache.Set("stale", "a");

        clock.Advance(TimeSpan.FromMinutes(6));
        cache.Set("fresh", "b");

        cache.ClearExpiredEntries();

        Assert.Null(cache.Get<string>("stale"));
        Assert.Equal("b", cache.Get<string>("fresh"));
    }

    [Fact]
    public void GetAll_ReturnsOnlyValuesOfTheRequestedType()
    {
        var clock = new ManualTimeProvider();
        var cache = new ApiGameBananaCache(TimeSpan.FromMinutes(5), clock);
        var uri = new Uri("https://example.com/a");
        cache.Set("a", "text");
        cache.Set("b", uri);

        Assert.Equal(["text"], cache.GetAll<string>());
        Assert.Equal([uri], cache.GetAll<Uri>());
    }

    [Fact]
    public void ClearAllEntries_EmptiesTheCache()
    {
        var clock = new ManualTimeProvider();
        var cache = new ApiGameBananaCache(TimeSpan.FromMinutes(5), clock);
        cache.Set("a", "text");

        cache.ClearAllEntries();

        Assert.Null(cache.Get<string>("a"));
    }

    /// <summary>
    /// 可手动推进时间的时钟，避免测试依赖真实时间流逝。
    /// </summary>
    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan delta) => _utcNow += delta;
    }
}
