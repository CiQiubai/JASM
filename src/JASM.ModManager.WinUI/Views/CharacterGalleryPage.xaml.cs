using CommunityToolkit.WinUI;
using CommunityToolkit.WinUI.Animations;
using JASM.ModManager.WinUI.ViewModels.CharacterGalleryViewModels;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;

// 要详细了解 WinUI、WinUI 项目结构以及我们的项目模板，
// 请参见：http://aka.ms/winui-project-info.

namespace JASM.ModManager.WinUI.Views;

/// <summary>
/// 角色图库页面，既可独立使用，也可作为导航目标承载于 <see cref="Frame"/> 内。
/// 以网格形式展示全部角色，并支持排序、搜索和视图布局切换。
/// </summary>
public sealed partial class CharacterGalleryPage : Page
{
    /// <summary>
    /// 由依赖注入容器提供的角色图库视图模型。
    /// </summary>
    [Inject]
    public partial CharacterGalleryViewModel ViewModel { get; }

    /// <summary>
    /// 初始化页面组件，并根据视图模型中的排序方式同步排序下拉框的选中项。
    /// </summary>
    public CharacterGalleryPage()
    {
        InitializeComponent();
        Loaded += CharacterGalleryPage_Loaded;
        ViewModel.Initialized += ViewModel_Initialized;

        // 用 Tag 与当前排序方式匹配，还原下拉框的初始选中状态
        var comboBoxItems = SortingComboBox.Items.OfType<ComboBoxItem>();
        foreach (var item in comboBoxItems)
        {
            var itemTag = item.Tag.ToString();
            if (itemTag == ViewModel.SelectedSortingMethod)
            {
                SortingComboBox.SelectedItem = item;
                break;
            }
        }
    }


    // 用于等待页面完成加载的信号；初始化完成后释放并置空
    private ManualResetEventSlim? _manualResetEventSlim = new(false);

    /// <summary>
    /// 视图模型初始化完成后执行网格列定义、选中项滚动定位并注册后续事件处理器。
    /// </summary>
    private async void ViewModel_Initialized(object? sender, EventArgs e)
    {
        // 页面尚未加载时最多等待 1 秒，避免在 XAML 元素未就绪时操作控件
        if (!IsLoaded)
            await Task.Run(() => _manualResetEventSlim?.WaitHandle.WaitOne(TimeSpan.FromSeconds(1), false));


        SetColDefinitions();
        var selectedCharacter = ViewModel.ModdableObjectVms.FirstOrDefault(m => m.IsSelected);
        if (selectedCharacter is not null)
            await ModdableObjectsGridView.SmoothScrollIntoViewWithItemAsync(selectedCharacter,
                ScrollItemPlacement.Center);

        RegisterPostInitEventHandlers();
        _manualResetEventSlim?.Dispose();
        _manualResetEventSlim = null;
    }

    /// <summary>
    /// 页面加载完成后释放等待信号。
    /// </summary>
    private void CharacterGalleryPage_Loaded(object sender, RoutedEventArgs e)
    {
        _manualResetEventSlim?.Set();
    }

    /// <summary>
    /// 在初始化完成后注册滑块与导航栏切换事件，避免初始化期间触发额外回调。
    /// </summary>
    private void RegisterPostInitEventHandlers()
    {
        GridItemHeightSlider.ValueChanged += GridItemHeightSlider_OnValueChanged;
        GridItemWithSlider.ValueChanged += GridItemWithSlider_OnValueChanged;
        NavPaneToggleSwitch.Toggled += NavPaneToggleSwitch_OnToggled;
    }

    /// <summary>
    /// 导航到本页时，将主视觉元素注册为共享元素动画的目标。
    /// </summary>
    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        // 元素可能尚未创建，判空以避免空引用异常
        if (itemHero != null)
            this.RegisterElementForConnectedAnimation("animationKeyContentGrid", itemHero);
    }

    /// <summary>
    /// 指针进入切换按钮时显示手形光标。
    /// </summary>
    private void ToggleModButton_OnPointerEntered(object sender, PointerRoutedEventArgs e) =>
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.Hand);

    /// <summary>
    /// 指针离开切换按钮时恢复箭头光标。
    /// </summary>
    private void ToggleModButton_OnPointerExited(object sender, PointerRoutedEventArgs e) =>
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.Arrow);

    /// <summary>
    /// 视图切换开关切换时执行视图切换命令。
    /// </summary>
    private void ViewToggleSwitch_OnToggled(object sender, RoutedEventArgs e)
    {
        if (ViewModel.ToggleViewCommand.CanExecute(null))
            ViewModel.ToggleViewCommand.Execute(null);
    }

    /// <summary>
    /// 高度滑块变化时，结合当前宽度滑块值更新网格项尺寸。
    /// </summary>
    private async void GridItemHeightSlider_OnValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        await CallSetWidthHeight(GridItemWithSlider?.Value, e?.NewValue);
    }

    /// <summary>
    /// 宽度滑块变化时，结合当前高度滑块值更新网格项尺寸。
    /// </summary>
    private async void GridItemWithSlider_OnValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        await CallSetWidthHeight(e?.NewValue, GridItemHeightSlider?.Value);
    }

    /// <summary>
    /// 将宽高取整后提交给视图模型的尺寸设置命令。
    /// </summary>
    /// <param name="width">网格项宽度。</param>
    /// <param name="height">网格项高度。</param>
    private async Task CallSetWidthHeight(double? width, double? height)
    {
        // 任一滑块尚未初始化时不执行更新
        if (width is null || height is null)
            return;

        var value = new SetHeightWidth((int)Math.Round(width.Value), (int)Math.Round(height.Value));
        if (ViewModel.SetHeightWidthCommand.CanExecute(value))
            await ViewModel.SetHeightWidthCommand.ExecuteAsync(value);
    }

    /// <summary>
    /// 搜索框文本变化时通知视图模型过滤角色。
    /// </summary>
    private void ModSearchBox_OnTextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is TextBox textBox)
            ViewModel.OnSearchBoxTextChanged(textBox.Text);
    }

    /// <summary>
    /// 导航栏开关切换时执行显隐命令，并重新计算网格列宽。
    /// </summary>
    private async void NavPaneToggleSwitch_OnToggled(object sender, RoutedEventArgs e)
    {
        if (ViewModel.ToggleNavPaneCommand.CanExecute(null))
        {
            await ViewModel.ToggleNavPaneCommand.ExecuteAsync(null);
            SetColDefinitions();
        }
    }

    /// <summary>
    /// 根据导航栏是否可见，在 1:10 与自动隐藏两种列布局之间切换。
    /// </summary>
    private void SetColDefinitions()
    {
        if (ViewModel.IsNavPaneVisible)
        {
            NavPaneColDef.Width = new GridLength(1, GridUnitType.Star);
            ModGridViewColDef.Width = new GridLength(10, GridUnitType.Star);
        }
        else
        {
            NavPaneColDef.Width = new GridLength(0, GridUnitType.Auto);
            ModGridViewColDef.Width = new GridLength(1, GridUnitType.Star);
        }
    }

    /// <summary>
    /// 排序下拉框选中项变化时，以选中项的 Tag 作为排序方式通知视图模型。
    /// </summary>
    private async void SortingComboBox_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SortingComboBox.SelectedItem is ComboBoxItem { Tag: string sortBy })
        {
            await ViewModel.OnSortComboBoxSelectionChangedAsync(sortBy);
        }
    }

    /// <summary>
    /// 启用降序排序。
    /// </summary>
    private async void SortByDescendingToggleButton_OnChecked(object sender, RoutedEventArgs e)
    {
        await ViewModel.OnSortToggleButtonChangedAsync(true);
    }

    /// <summary>
    /// 取消降序排序，恢复升序。
    /// </summary>
    private async void SortByDescendingToggleButton_OnUnchecked(object sender, RoutedEventArgs e)
    {
        await ViewModel.OnSortToggleButtonChangedAsync(false);
    }
}