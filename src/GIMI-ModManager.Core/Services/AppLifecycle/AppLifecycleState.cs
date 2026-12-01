namespace GIMI_ModManager.Core.Services.AppLifecycle;

public enum LifecyclePhase
{
    Running = 0,
    ShuttingDown = 1,
    Completed = 2
}

/// <summary>
/// 进程级关闭状态，取代原先散落在 <c>App</c> 上的三个静态 bool。
/// 状态单向推进：Running → ShuttingDown → Completed，因为清理（停后台任务、删临时目录、
/// 关子窗口）一旦开始就不可逆，不允许回退到"看起来还在运行"的状态。
/// </summary>
public sealed class AppLifecycleState
{
    private readonly TimeProvider _timeProvider;

    private int _phase = (int)LifecyclePhase.Running;
    private int _criticalSections;
    private TaskCompletionSource _idle = CompletedSource();

    public AppLifecycleState(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    public LifecyclePhase Phase => (LifecyclePhase)Volatile.Read(ref _phase);

    public bool IsShuttingDown => Phase >= LifecyclePhase.ShuttingDown;

    public bool IsShutdownComplete => Phase == LifecyclePhase.Completed;

    /// <summary>当前正在进行的、关闭必须等待的操作数量。</summary>
    public int CriticalSectionCount => Volatile.Read(ref _criticalSections);

    /// <summary>第一个调用者获得关闭权，其余调用返回 <c>false</c>。</summary>
    public bool TryEnterShutdown() =>
        Interlocked.CompareExchange(ref _phase,
            (int)LifecyclePhase.ShuttingDown, (int)LifecyclePhase.Running) == (int)LifecyclePhase.Running;

    public void MarkCompleted() => Volatile.Write(ref _phase, (int)LifecyclePhase.Completed);

    /// <summary>
    /// 标记一段不能被关闭打断的操作（例如替换自动更新器文件）。关闭流程会等待所有
    /// 关键区退出后再继续，取代原先"睡 500ms 再关"的轮询。
    /// </summary>
    public IDisposable EnterCriticalSection()
    {
        if (Interlocked.Increment(ref _criticalSections) == 1)
            Volatile.Write(ref _idle, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));

        return new Releaser(this);
    }

    /// <summary>等待所有关键区退出。超时或取消时返回 <c>false</c>，调用方决定是否继续关闭。</summary>
    public async Task<bool> WaitForCriticalSectionsAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        var deadline = _timeProvider.GetUtcNow() + timeout;

        while (Volatile.Read(ref _criticalSections) > 0)
        {
            var remaining = deadline - _timeProvider.GetUtcNow();
            if (remaining <= TimeSpan.Zero)
                return false;

            try
            {
                await Volatile.Read(ref _idle).Task
                    .WaitAsync(remaining, _timeProvider, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                // 计时器与关键区退出可能同时发生，以计数为准再判断一次。
                return Volatile.Read(ref _criticalSections) == 0;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }

        return true;
    }

    private static TaskCompletionSource CompletedSource()
    {
        var source = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        source.SetResult();
        return source;
    }

    private sealed class Releaser(AppLifecycleState owner) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 1)
                return;

            if (Interlocked.Decrement(ref owner._criticalSections) == 0)
                Volatile.Read(ref owner._idle).TrySetResult();
        }
    }
}
