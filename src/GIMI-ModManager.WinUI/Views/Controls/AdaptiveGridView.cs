using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Windows.Input;
using Windows.Foundation.Collections;

namespace GIMI_ModManager.WinUI.Views.Controls;

/// <summary>
/// Lay out items in as many fixed width columns as fit the available width.
/// Replaces the CommunityToolkit <c>AdaptiveGridView</c>, which has no 8.x port.
/// </summary>
public sealed class AdaptiveGridView : GridView
{
    public static readonly DependencyProperty DesiredWidthProperty = DependencyProperty.Register(
        nameof(DesiredWidth), typeof(double), typeof(AdaptiveGridView),
        new PropertyMetadata(200d, OnLayoutPropertyChanged));

    public static readonly DependencyProperty ItemHeightProperty = DependencyProperty.Register(
        nameof(ItemHeight), typeof(double), typeof(AdaptiveGridView),
        new PropertyMetadata(double.NaN, OnLayoutPropertyChanged));

    public static readonly DependencyProperty StretchContentForSingleRowProperty = DependencyProperty.Register(
        nameof(StretchContentForSingleRow), typeof(bool), typeof(AdaptiveGridView),
        new PropertyMetadata(true, OnLayoutPropertyChanged));

    public static readonly DependencyProperty ItemClickCommandProperty = DependencyProperty.Register(
        nameof(ItemClickCommand), typeof(ICommand), typeof(AdaptiveGridView), new PropertyMetadata(null));

    public AdaptiveGridView()
    {
        Loaded += (_, _) => UpdateItemSize();
        SizeChanged += (_, _) => UpdateItemSize();
        ItemClick += OnItemClick;

        if (Items is IObservableVector<object> observableItems)
            observableItems.VectorChanged += (_, _) => UpdateItemSize();
    }

    /// <summary>Width a single item aims for; the column count is derived from it.</summary>
    public double DesiredWidth
    {
        get => (double)GetValue(DesiredWidthProperty);
        set => SetValue(DesiredWidthProperty, value);
    }

    /// <summary>Height of every item. <see cref="double.NaN"/> lets items size themselves.</summary>
    public double ItemHeight
    {
        get => (double)GetValue(ItemHeightProperty);
        set => SetValue(ItemHeightProperty, value);
    }

    /// <summary>When a single row is not filled, spread the items over the whole width.</summary>
    public bool StretchContentForSingleRow
    {
        get => (bool)GetValue(StretchContentForSingleRowProperty);
        set => SetValue(StretchContentForSingleRowProperty, value);
    }

    /// <summary>Invoked with the clicked item when <see cref="ListViewBase.IsItemClickEnabled"/> is set.</summary>
    public ICommand? ItemClickCommand
    {
        get => (ICommand?)GetValue(ItemClickCommandProperty);
        set => SetValue(ItemClickCommandProperty, value);
    }

    private void OnItemClick(object sender, ItemClickEventArgs e)
    {
        var command = ItemClickCommand;
        if (command is null)
            return;

        if (command.CanExecute(e.ClickedItem))
            command.Execute(e.ClickedItem);
    }

    private static void OnLayoutPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((AdaptiveGridView)d).UpdateItemSize();

    private void UpdateItemSize()
    {
        if (ItemsPanelRoot is not ItemsWrapGrid panel)
            return;

        var desiredWidth = DesiredWidth;
        if (double.IsNaN(desiredWidth) || desiredWidth <= 0)
            return;

        var availableWidth = ActualWidth - Padding.Left - Padding.Right;
        if (availableWidth <= 0)
            return;

        var columns = Math.Max(1, (int)Math.Floor(availableWidth / desiredWidth));
        var itemCount = Items.Count;

        panel.ItemWidth = itemCount > 0 && itemCount < columns
            ? StretchContentForSingleRow ? availableWidth / itemCount : desiredWidth
            : availableWidth / columns;
        panel.ItemHeight = ItemHeight;
    }
}