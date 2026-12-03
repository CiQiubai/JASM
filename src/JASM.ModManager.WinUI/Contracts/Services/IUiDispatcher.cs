using Microsoft.UI.Dispatching;

namespace JASM.ModManager.WinUI.Contracts.Services;

/// <summary>
/// UI 线程调度接缝：包装主窗口的 <see cref="DispatcherQueue"/>，
/// 使视图模型与服务无需直接依赖 <c>App.MainWindow</c>。
/// </summary>
public interface IUiDispatcher
{
    /// <summary>主窗口的调度队列；仅在确实需要原始队列时使用。</summary>
    DispatcherQueue Queue { get; }

    /// <summary>将回调排入 UI 线程队列。</summary>
    /// <param name="callback">要执行的回调。</param>
    /// <returns>成功排入队列时为 <see langword="true"/>。</returns>
    bool TryEnqueue(Action callback);

    /// <summary>以指定优先级将回调排入 UI 线程队列。</summary>
    /// <param name="priority">队列优先级。</param>
    /// <param name="callback">要执行的回调。</param>
    /// <returns>成功排入队列时为 <see langword="true"/>。</returns>
    bool TryEnqueue(DispatcherQueuePriority priority, Action callback);

    /// <summary>将同步回调排入 UI 线程队列，并在回调执行完成后结束返回的任务。</summary>
    /// <param name="callback">要执行的回调。</param>
    Task EnqueueAsync(Action callback);

    /// <summary>将异步回调排入 UI 线程队列，并返回其完成状态。</summary>
    /// <param name="callback">要执行的异步回调。</param>
    Task EnqueueAsync(Func<Task> callback);
}
