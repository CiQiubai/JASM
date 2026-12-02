namespace GIMI_ModManager.Core.Helpers;

/// <summary>
/// 将同步委托包装为可在 <c>using</c> 作用域结束时执行的一次性动作。
/// </summary>
public readonly struct DisposableAction : IDisposable
{
    private readonly Action _action;

    /// <summary>
    /// 使用指定动作创建实例。
    /// </summary>
    public DisposableAction(Action action) => _action = action;

    /// <summary>
    /// 执行包装的动作。
    /// </summary>
    public void Dispose() => _action();
}

/// <summary>
/// 将异步委托包装为可在 <c>await using</c> 作用域结束时执行的一次性动作。
/// </summary>
public readonly struct DisposableActionAsync : IAsyncDisposable
{
    private readonly Func<Task> _asyncAction;

    /// <summary>
    /// 使用指定异步动作创建实例。
    /// </summary>
    public DisposableActionAsync(Func<Task> asyncAction) => _asyncAction = asyncAction;

    /// <summary>
    /// 异步执行包装的动作。
    /// </summary>
    public async ValueTask DisposeAsync() => await _asyncAction().ConfigureAwait(false);
}