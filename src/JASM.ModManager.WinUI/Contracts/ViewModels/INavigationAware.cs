namespace JASM.ModManager.WinUI.Contracts.ViewModels;

/// <summary>
/// 由 ViewModel 实现，用于感知页面导航进入与离开事件。
/// </summary>
public interface INavigationAware
{
    /// <summary>
    /// 页面导航到该 ViewModel 时调用。
    /// 返回 <see cref="Task"/> 而非 <c>async void</c>，让导航服务能观察并记录异常。
    /// </summary>
    /// <param name="parameter">导航参数。</param>
    Task OnNavigatedToAsync(object parameter);

    /// <summary>页面从该 ViewModel 导航离开时调用。</summary>
    void OnNavigatedFrom();
}