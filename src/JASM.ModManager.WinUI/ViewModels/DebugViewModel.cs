using CommunityToolkit.Mvvm.ComponentModel;
using JASM.ModManager.WinUI.Contracts.ViewModels;

namespace JASM.ModManager.WinUI.ViewModels;

/// <summary>
/// 调试页面使用的视图模型。除一个可切换的调试开关外不包含业务逻辑。
/// </summary>
public partial class DebugViewModel() : ObservableRecipient, INavigationAware
{
    /// <summary>
    /// 获取或设置是否使用新的模型实现。默认启用。
    /// </summary>
    public static bool UseNewModel { get; set; } = true;

    /// <summary>
    /// 导航到本页面时调用。当前无额外处理。
    /// </summary>
    /// <param name="parameter">导航参数。</param>
    public Task OnNavigatedToAsync(object parameter)
    {
        return Task.CompletedTask;
    }

    /// <summary>
    /// 离开本页面时调用。当前无额外处理。
    /// </summary>
    public void OnNavigatedFrom()
    {
    }
}