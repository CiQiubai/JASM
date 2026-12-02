namespace GIMI_ModManager.Core.Helpers;

/// <summary>
/// 基于 <see cref="SemaphoreSlim"/> 的异步互斥锁。
/// 通过 <c>using</c> 配合 <see cref="LockAsync"/> 返回的 <see cref="LockReleaser"/> 释放锁。
/// </summary>
public sealed class AsyncLock : IDisposable
{
    private readonly SemaphoreSlim _semaphore = new(1, 1);

    /// <summary>
    /// 异步获取锁；返回的句柄释放时会释放锁。
    /// </summary>
    /// <param name="timeout">等待超时时间；为 <c>null</c> 时无限等待。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task<LockReleaser> LockAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        // SemaphoreSlim 以毫秒为超时单位，-1 表示无限等待。
        var timeoutValue = timeout.HasValue ? (int)Math.Round(timeout.Value.TotalMilliseconds) : -1;

        await _semaphore.WaitAsync(timeoutValue, cancellationToken).ConfigureAwait(false);
        return new LockReleaser(Release);
    }

    private void Release() => _semaphore.Release();

    /// <summary>
    /// 释放底层信号量。
    /// </summary>
    public void Dispose() => _semaphore.Dispose();
}

/// <summary>
/// 异步锁的释放句柄，释放时执行一次解锁。
/// </summary>
public readonly struct LockReleaser : IDisposable
{
    private readonly Action _release;

    /// <summary>
    /// 创建释放句柄。
    /// </summary>
    /// <param name="release">释放时执行的解锁回调。</param>
    internal LockReleaser(Action release)
    {
        _release = release;
    }

    /// <summary>
    /// 释放锁。
    /// </summary>
    public void Dispose() => _release();
}