using GIMI_ModManager.WinUI.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace GIMI_ModManager.WinUI.Views;

/// <summary>
/// 预设详情页面，展示并编辑单个预设所包含的模组。
/// </summary>
public sealed partial class PresetDetailsPage : Page
{
    /// <summary>
    /// 由依赖注入容器提供的预设详情视图模型。
    /// </summary>
    [Inject]
    public partial PresetDetailsViewModel ViewModel { get; }

    /// <summary>
    /// 初始化页面组件。
    /// </summary>
    public PresetDetailsPage()
    {
        InitializeComponent();
    }

    /// <summary>
    /// 搜索框文本变化时同步更新视图模型中的搜索条件。
    /// </summary>
    private void SearchBox_OnTextChanged(object sender, TextChangedEventArgs e)
    {
        ViewModel.SearchText = SearchBox.Text;
        ViewModel.OnTextChanged(SearchBox.Text);
    }
}