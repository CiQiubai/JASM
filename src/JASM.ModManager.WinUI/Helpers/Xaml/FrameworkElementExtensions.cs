using CommunityToolkit.WinUI.UI.Controls;
using Microsoft.UI.Xaml;
using System.Diagnostics;

namespace JASM.ModManager.WinUI.Helpers.Xaml;

/// <summary>
/// 与界面元素加载状态相关的扩展方法。
/// </summary>
public static class FrameworkElementExtensions
{
    /// <summary>
    /// 等待界面元素完成加载；若在超时时间内仍未加载完成，则解除事件订阅并触发调试器中断。
    /// </summary>
    /// <param name="element">要等待的界面元素。</param>
    /// <param name="timeout">最长等待时间。</param>
    /// <returns>表示等待过程的任务。</returns>
    public static async Task AwaitUiElementLoaded(this FrameworkElement element, TimeSpan timeout)
    {
        // 已经加载完成则无需等待。
        if (element.IsLoaded)
            return;

        var tcs = new TaskCompletionSource<bool>();


        element.Loaded += OnLoaded;

        // 竞速等待加载事件与超时任务，谁先完成就以谁为准。
        var delayTask = Task.Delay(timeout);
        var resultTask = await Task.WhenAny(tcs.Task, delayTask);

        if (resultTask == delayTask)
        {
            // 超时后尝试解除订阅，避免元素后续加载时再次触发回调。
            try
            {
                element.Loaded -= OnLoaded;
            }
            catch (Exception)
            {
                // ignored
            }

            // 超时通常意味着调用时序有问题，在此中断以便调试。
            Debugger.Break();
        }

        return;

        void OnLoaded(object? sender, RoutedEventArgs e)
        {
            element.Loaded -= OnLoaded;
            tcs.TrySetResult(true);
        }
    }

    // 轮询检查 ItemsSource 是否就绪的间隔（毫秒）。
    private const int PollingTime = 100;

    /// <summary>
    /// 轮询等待 <see cref="DataGrid"/> 的 <c>ItemsSource</c> 被赋值。
    /// </summary>
    /// <param name="dataGrid">目标数据表格。</param>
    /// <param name="cancellationToken">用于取消等待的令牌。</param>
    /// <returns>表示等待过程的任务。</returns>
    public static async Task AwaitItemsSourceLoaded(this DataGrid dataGrid, CancellationToken cancellationToken)
    {
        if (dataGrid.ItemsSource is not null)
            return;

        do
        {
            await Task.Delay(PollingTime, cancellationToken);
        } while (dataGrid.ItemsSource is null);
    }
}