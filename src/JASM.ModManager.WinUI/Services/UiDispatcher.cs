using CommunityToolkit.WinUI;
using JASM.ModManager.WinUI.Contracts.Services;
using Microsoft.UI.Dispatching;

namespace JASM.ModManager.WinUI.Services;

/// <summary>
/// 基于主窗口 <see cref="DispatcherQueue"/> 的 UI 线程调度实现。
/// </summary>
/// <param name="mainWindow">应用主窗口，提供唯一的 UI 线程队列。</param>
public sealed class UiDispatcher(MainWindow mainWindow) : IUiDispatcher
{
    /// <inheritdoc />
    public DispatcherQueue Queue => mainWindow.DispatcherQueue;

    /// <inheritdoc />
    public bool TryEnqueue(Action callback) => Queue.TryEnqueue(() => callback());

    /// <inheritdoc />
    public bool TryEnqueue(DispatcherQueuePriority priority, Action callback) =>
        Queue.TryEnqueue(priority, () => callback());

    /// <inheritdoc />
    public Task EnqueueAsync(Action callback) => Queue.EnqueueAsync(callback);

    /// <inheritdoc />
    public Task EnqueueAsync(Func<Task> callback) => Queue.EnqueueAsync(callback);
}
