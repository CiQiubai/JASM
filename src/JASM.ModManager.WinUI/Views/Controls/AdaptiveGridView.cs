using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Windows.Input;
using Windows.Foundation.Collections;

namespace JASM.ModManager.WinUI.Views.Controls;

/// <summary>
/// 在可用宽度内尽可能多地排列固定宽度列的网格视图。
/// 用于替代没有 8.x 版本的 CommunityToolkit <c>AdaptiveGridView</c>。
/// </summary>
public sealed class AdaptiveGridView : GridView
{
    /// <summary>
    /// 标识 <see cref="DesiredWidth"/> 依赖属性，默认 200。
    /// </summary>
    public static readonly DependencyProperty DesiredWidthProperty = DependencyProperty.Register(
        nameof(DesiredWidth), typeof(double), typeof(AdaptiveGridView),
        new PropertyMetadata(200d, OnLayoutPropertyChanged));

    /// <summary>
    /// 标识 <see cref="ItemHeight"/> 依赖属性，默认 <see cref="double.NaN"/>（由项目自行决定高度）。
    /// </summary>
    public static readonly DependencyProperty ItemHeightProperty = DependencyProperty.Register(
        nameof(ItemHeight), typeof(double), typeof(AdaptiveGridView),
        new PropertyMetadata(double.NaN, OnLayoutPropertyChanged));

    /// <summary>
    /// 标识 <see cref="StretchContentForSingleRow"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty StretchContentForSingleRowProperty = DependencyProperty.Register(
        nameof(StretchContentForSingleRow), typeof(bool), typeof(AdaptiveGridView),
        new PropertyMetadata(true, OnLayoutPropertyChanged));

    /// <summary>
    /// 标识 <see cref="ItemClickCommand"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty ItemClickCommandProperty = DependencyProperty.Register(
        nameof(ItemClickCommand), typeof(ICommand), typeof(AdaptiveGridView), new PropertyMetadata(null));

    /// <summary>
    /// 初始化网格视图，并在加载、尺寸变化或集合变化时重新计算项目尺寸。
    /// </summary>
    public AdaptiveGridView()
    {
        Loaded += (_, _) => UpdateItemSize();
        SizeChanged += (_, _) => UpdateItemSize();
        ItemClick += OnItemClick;

        if (Items is IObservableVector<object> observableItems)
            observableItems.VectorChanged += (_, _) => UpdateItemSize();
    }

    /// <summary>
    /// 单个项目期望的宽度，列数由该值推算得出。
    /// </summary>
    public double DesiredWidth
    {
        get => (double)GetValue(DesiredWidthProperty);
        set => SetValue(DesiredWidthProperty, value);
    }

    /// <summary>
    /// 每个项目的高度；<see cref="double.NaN"/> 表示由项目自行决定高度。
    /// </summary>
    public double ItemHeight
    {
        get => (double)GetValue(ItemHeightProperty);
        set => SetValue(ItemHeightProperty, value);
    }

    /// <summary>
    /// 当单行未被填满时，是否让项目拉伸铺满整个宽度。
    /// </summary>
    public bool StretchContentForSingleRow
    {
        get => (bool)GetValue(StretchContentForSingleRowProperty);
        set => SetValue(StretchContentForSingleRowProperty, value);
    }

    /// <summary>
    /// 启用 <see cref="ListViewBase.IsItemClickEnabled"/> 时，以被点击的项目作为参数执行该命令。
    /// </summary>
    public ICommand? ItemClickCommand
    {
        get => (ICommand?)GetValue(ItemClickCommandProperty);
        set => SetValue(ItemClickCommandProperty, value);
    }

    /// <summary>
    /// 项目被点击时，若命令可执行则执行 <see cref="ItemClickCommand"/>。
    /// </summary>
    private void OnItemClick(object sender, ItemClickEventArgs e)
    {
        var command = ItemClickCommand;
        if (command is null)
            return;

        if (command.CanExecute(e.ClickedItem))
            command.Execute(e.ClickedItem);
    }

    /// <summary>
    /// 布局相关依赖属性变化时触发尺寸重算。
    /// </summary>
    private static void OnLayoutPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((AdaptiveGridView)d).UpdateItemSize();

    /// <summary>
    /// 根据当前可用宽度与期望宽度计算列数，并设置面板的项目宽高。
    /// </summary>
    private void UpdateItemSize()
    {
        // 仅在项目面板为 ItemsWrapGrid 时才能调整其项目尺寸
        if (ItemsPanelRoot is not ItemsWrapGrid panel)
            return;

        var desiredWidth = DesiredWidth;
        if (double.IsNaN(desiredWidth) || desiredWidth <= 0)
            return;

        // 扣除左右内边距得到实际可用于排列的宽度
        var availableWidth = ActualWidth - Padding.Left - Padding.Right;
        if (availableWidth <= 0)
            return;

        var columns = Math.Max(1, (int)Math.Floor(availableWidth / desiredWidth));
        var itemCount = Items.Count;

        // 项目数不足一行时，根据设置选择拉伸铺满或保持期望宽度
        panel.ItemWidth = itemCount > 0 && itemCount < columns
            ? StretchContentForSingleRow ? availableWidth / itemCount : desiredWidth
            : availableWidth / columns;
        panel.ItemHeight = ItemHeight;
    }
}