using GIMI_ModManager.WinUI.Models.CustomControlTemplates;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Collections.ObjectModel;
using System.Windows.Input;

// 要详细了解 WinUI、WinUI 项目结构以及我们的项目模板，
// 请参见：http://aka.ms/winui-project-info.

namespace GIMI_ModManager.WinUI.Views.Controls;

/// <summary>
/// 以网格形式展示角色选项，供用户选择角色。
/// </summary>
public sealed partial class SelectCharacterFromGrid : UserControl
{
    /// <summary>
    /// 初始化控件组件。
    /// </summary>
    public SelectCharacterFromGrid()
    {
        InitializeComponent();
    }


    /// <summary>
    /// 标识 <see cref="GridSource"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty GridSourceProperty = DependencyProperty.Register(
        nameof(GridSource), typeof(ObservableCollection<SelectCharacterTemplate>), typeof(SelectCharacterFromGrid),
        new PropertyMetadata(default(ObservableCollection<SelectCharacterTemplate>)));

    /// <summary>
    /// 网格的数据源，即可供选择的角色模板集合。
    /// </summary>
    public ObservableCollection<SelectCharacterTemplate> GridSource
    {
        get => (ObservableCollection<SelectCharacterTemplate>)GetValue(GridSourceProperty);
        set => SetValue(GridSourceProperty, value);
    }

    /// <summary>
    /// 标识 <see cref="ItemClickedCommand"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty ItemClickedCommandProperty = DependencyProperty.Register(
        nameof(ItemClickedCommand), typeof(ICommand),
        typeof(SelectCharacterFromGrid), new PropertyMetadata(default(ICommand)));

    /// <summary>
    /// 点击某个角色项时执行的命令，参数为该角色模板。
    /// </summary>
    public ICommand ItemClickedCommand
    {
        get => (ICommand)GetValue(ItemClickedCommandProperty);
        set => SetValue(ItemClickedCommandProperty, value);
    }

    /// <summary>
    /// 项目被触发（点击/回车）时执行 <see cref="ItemClickedCommand"/>。
    /// </summary>
    private void ItemsView_OnItemInvoked(ItemsView sender, ItemsViewItemInvokedEventArgs args)
    {
        ItemClickedCommand?.Execute(args.InvokedItem);
    }
}