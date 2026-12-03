namespace JASM.ModManager.Core.Helpers;

/// <summary>
/// 基于 <see cref="SemaphoreSlim"/> 的异步互斥锁。
/// 通过 <c>using</c> 配合 <see cref="LockAsync"/> 返回的 <see cref="LockReleaser"/> 释放锁。
/// </summary>
public sealed class AsyncLock : IDisposable
{
    private readonly SemaphoreSlim _semaphore = new(1, 1);
    private volatile bool _disposed;

    /// <summary>
    /// 异步获取锁；返回的句柄释放时会释放锁。
    /// </summary>
    /// <param name="timeout">等待超时时间；为 <c>null</c> 时无限等待。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <exception cref="TimeoutException"><paramref name="timeout"/> 指定的时间内未能获取锁。</exception>
    public async Task<LockReleaser> LockAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        // SemaphoreSlim 以毫秒为超时单位，-1 表示无限等待。
        var timeoutValue = timeout.HasValue ? (int)Math.Round(timeout.Value.TotalMilliseconds) : Timeout.Infinite;

        // 超时后 WaitAsync 返回 false 且不持有信号量；此时必须放弃加锁，
        // 否则返回的句柄在 Dispose 时会对未获取的信号量 Release，
        // 既抛 SemaphoreFullException 又会把信号量计数抬到 2，永久破坏互斥。
        if (!await _semaphore.WaitAsync(timeoutValue, cancellationToken).ConfigureAwait(false))
            throw new TimeoutException($"Failed to acquire the async lock within {timeout!.Value}.");

        return new LockReleaser(Release);
    }

    private void Release()
    {
        // 锁可能先于持有者被 Dispose（例如页面在命令执行中离开）。
        // 此时释放已释放的信号量只会抛 ObjectDisposedException，直接忽略即可。
        if (_disposed)
            return;

        try
        {
            _semaphore.Release();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    /// <summary>
    /// 释放底层信号量。已获取的锁在释放时不会抛异常。
    /// </summary>
    public void Dispose()
    {
        _disposed = true;
        _semaphore.Dispose();
    }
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