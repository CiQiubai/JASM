using GIMI_ModManager.WinUI.Models;
using GIMI_ModManager.WinUI.ViewModels;
using Microsoft.UI.Xaml.Controls;

// 要详细了解 WinUI、WinUI 项目结构以及我们的项目模板，
// 请参见：http://aka.ms/winui-project-info.

namespace GIMI_ModManager.WinUI.Views;

/// <summary>
/// 模组选择页面，供用户在弹窗中以异步方式选择模组。
/// </summary>
public sealed partial class ModSelector : Page, IDisposable
{
    /// <summary>
    /// 请求关闭选择器时触发。
    /// </summary>
    public event EventHandler? CloseRequested;

    /// <summary>
    /// 由依赖注入容器提供的模组选择视图模型。
    /// </summary>
    [Inject]
    public partial ModSelectorViewModel ViewModel { get; }

    private CancellationTokenSource _cancellationTokenSource = new();

    // 用于把用户的选择结果以 Task 形式返回给调用方
    private readonly TaskCompletionSource<SelectionResult?> _taskCompletionSource = new();

    /// <summary>
    /// 初始化页面并在加载阶段开始异步初始化视图模型。
    /// </summary>
    /// <param name="options">选择器的初始化选项。</param>
    private ModSelector(InitOptions options)
    {
        InitializeComponent();

        Loading += (_, _) =>
        {
            _ = ViewModel.InitializeAsync(options, DispatcherQueue, _taskCompletionSource,
                cancellationToken: _cancellationTokenSource.Token);
        };
        ViewModel.CloseRequested += (_, _) => { CloseRequested?.Invoke(this, EventArgs.Empty); };
    }


    /// <summary>
    /// 创建模组选择器页面，并返回其选择结果的任务。
    /// </summary>
    /// <param name="options">选择器的初始化选项。</param>
    /// <returns>选择器页面及在用户完成选择后完成的任务。</returns>
    public static (ModSelector, Task<SelectionResult?>) Create(InitOptions options)
    {
        var modSelector = new ModSelector(options);
        return (modSelector, modSelector._taskCompletionSource.Task);
    }

    /// <summary>
    /// 取消未完成的操作，并在未选择时以 null 结束结果任务，避免调用方永久等待。
    /// </summary>
    public void Dispose()
    {
        // 先取出并置空字段，保证重复调用 Dispose 时不会重复取消
        CancellationTokenSource? cts = _cancellationTokenSource;
        _cancellationTokenSource = null!;
        if (cts is null)
            return;
        cts.Cancel();
        cts.Dispose();
        if (!_taskCompletionSource.Task.IsCompleted)
            _taskCompletionSource.SetResult(null);
    }

    /// <summary>
    /// 网格选中项变化时，同步视图模型中的已选模组集合。
    /// </summary>
    private void GridView_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        foreach (var modModel in e.AddedItems.OfType<ModModel>())
        {
            ViewModel.SelectedMods.Add(modModel);
        }

        foreach (var modModel in e.RemovedItems.OfType<ModModel>())
        {
            ViewModel.SelectedMods.Remove(modModel);
        }
    }

    /// <summary>
    /// 搜索框文本变化时通知视图模型过滤模组。
    /// </summary>
    private void TextBox_OnTextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is not TextBox textBox)
            return;

        ViewModel.SearchTextChanged(textBox.Text);
    }
}