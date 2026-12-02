using CommunityToolkit.WinUI;
using GIMI_ModManager.WinUI.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace GIMI_ModManager.WinUI.Views;

/// <summary>
/// 模组总览页面，以树形结构展示角色、分类与模组，并支持搜索与状态恢复。
/// </summary>
public sealed partial class ModsOverviewPage : Page
{
    /// <summary>
    /// 由依赖注入容器提供的模组总览视图模型。
    /// </summary>
    [Inject]
    public partial ModsOverviewVM ViewModel { get; }

    // 页面加载完成信号
    private readonly TaskCompletionSource _pageLoadingTask = new();

    /// <summary>
    /// 初始化页面组件，在加载后聚焦搜索框并注册树控件加载回调。
    /// </summary>
    public ModsOverviewPage()
    {
        InitializeComponent();
        Loaded += (sender, args) => { SearchBox.Focus(FocusState.Programmatic); };

        OverviewTreeView.Loaded += OnOverviewTreeLoadedHandler;
    }

    /// <summary>
    /// 树控件加载完成后记录滚动位置，并根据情况恢复状态或滚动到指定节点。
    /// </summary>
    private async void OnOverviewTreeLoadedHandler(object sender, RoutedEventArgs routedEventArgs)
    {
        var treeViewScrollViewer = OverviewTreeView.FindDescendant<ScrollViewer>();

        // 监听滚动事件以便在页面状态中保存当前位置
        if (treeViewScrollViewer is not null)
        {
            treeViewScrollViewer.ViewChanged += (o, eventArgs) =>
            {
                ModsOverviewVM.PageState.ScrollPosition = treeViewScrollViewer.VerticalOffset;
            };
        }

        var shouldRestoreState = await ViewModel.ViewModelLoading.Task;
        if (!shouldRestoreState && ViewModel.GoToNode is not null)
        {
            // 等待树节点完成布局后再定位
            await Task.Delay(500);
            var goToNode = ViewModel.GoToNode;

            var moddableObjectNode = OverviewTreeView.RootNodes
                .SelectMany(n => n.Children)
                .FirstOrDefault(n => n.Content is ModdableObjectNode modNode && modNode.Id == goToNode.Id);

            if (OverviewTreeView.ContainerFromNode(moddableObjectNode) is TreeViewItem goToItem)
            {
                // 计算目标节点相对于树控件的位置
                var transform = goToItem.TransformToVisual(OverviewTreeView);
                var position = transform.TransformPoint(new Point(0, 0));

                // 计算将节点置于视图中央所需的偏移量
                var treeViewHeight = OverviewTreeView.ActualHeight;
                var itemHeight = OverviewTreeView.ActualHeight;
                var offset = position.Y + (itemHeight / 2) - (treeViewHeight / 2);

                // 滚动到计算出的偏移位置
                treeViewScrollViewer?.ChangeView(null, offset, null);
            }

            return;
        }

        SearchBox.Text = ModsOverviewVM.PageState.SearchText;
        await ViewModel.RestoreState(treeViewScrollViewer).ConfigureAwait(false);
        ViewModel.ViewModelLoading.Task.Dispose();
    }

    /// <summary>
    /// 命令菜单弹出前，根据被右键的节点类型确定目标路径并同步到命令定义。
    /// </summary>
    private void CommandMenuFlyout_OnOpening(object? sender, object e)
    {
        var flyout = sender as Flyout;
        if (flyout is null)
        {
            return;
        }

        var dataContext = ((sender as Flyout)?.Content as Grid)?.DataContext;

        if (dataContext is ModModelNode mod)
        {
            ViewModel.TargetPath = mod.Mod.FolderPath;
        }
        else if (dataContext is ModdableObjectNode node)
        {
            ViewModel.TargetPath = node.FolderPath;
        }
        else if (dataContext is CategoryNode category)
        {
            ViewModel.TargetPath = category.FolderPath;
        }
        else
            flyout.Hide();

        // 用于在弹出菜单中展示目标路径
        foreach (var viewModelCommandDefinition in ViewModel.CommandDefinitions)
        {
            viewModelCommandDefinition.TargetPath = ViewModel.TargetPath;
        }
    }


    /// <summary>
    /// 提交搜索时通知视图模型按查询文本过滤。
    /// </summary>
    private void SearchBox_OnQuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        ViewModel.SearchTextChangedHandler(args.QueryText);
    }

    /// <summary>
    /// 点击“转到角色”按钮时执行对应命令。
    /// </summary>
    private void GoToCharacterButton_OnClick(object sender, RoutedEventArgs e)
    {
        var character = ((sender as Button)?.DataContext as ModdableObjectNode)?.ModdableObject;
        if (character is not null && ViewModel.GoToCharacterCommand.CanExecute(character))
        {
            ViewModel.GoToCharacterCommand.Execute(character);
        }
    }
}

/// <summary>
/// 为总览树选择数据模板：根据节点类型返回模组、角色或分类模板。
/// </summary>
public class ItemTemplateSelector : DataTemplateSelector
{
    /// <summary>
    /// 模组节点模板。
    /// </summary>
    public DataTemplate ModTemplate { get; set; } = null!;

    /// <summary>
    /// 角色节点模板。
    /// </summary>
    public DataTemplate CharacterTemplate { get; set; } = null!;

    /// <summary>
    /// 分类节点模板。
    /// </summary>
    public DataTemplate CategoryTemplate { get; set; } = null!;

    /// <summary>
    /// 根据数据项类型选择对应模板，未知类型交由基类处理。
    /// </summary>
    protected override DataTemplate SelectTemplateCore(object item)
    {
        return item switch
        {
            ModModelNode => ModTemplate,
            ModdableObjectNode => CharacterTemplate,
            CategoryNode => CategoryTemplate,
            _ => base.SelectTemplateCore(item)
        };
    }
}