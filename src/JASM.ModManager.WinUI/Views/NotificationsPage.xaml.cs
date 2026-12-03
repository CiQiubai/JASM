using JASM.ModManager.WinUI.ViewModels;
using Microsoft.UI.Xaml.Controls;


namespace JASM.ModManager.WinUI.Views;

/// <summary>
/// 通知页面，展示应用运行期间产生的通知列表。
/// </summary>
public sealed partial class NotificationsPage : Page
{
    /// <summary>
    /// 由依赖注入容器提供的通知页面视图模型。
    /// </summary>
    [Inject]
    public partial NotificationsViewModel ViewModel { get; }

    /// <summary>
    /// 初始化页面组件。
    /// </summary>
    public NotificationsPage()
    {
        InitializeComponent();
    }
}