using CommunityToolkit.WinUI.UI.Controls;
using JASM.ModManager.Core.Helpers;
using JASM.ModManager.WinUI.Services.ModHandling;
using JASM.ModManager.WinUI.Services.Notifications;
using JASM.ModManager.WinUI.ViewModels.CharacterDetailsViewModels.SubViewModels;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using ModRowVM = JASM.ModManager.WinUI.ViewModels.CharacterDetailsViewModels.SubViewModels.ModRowVM;

// 要详细了解 WinUI、WinUI 项目结构以及我们的项目模板，
// 请参见：http://aka.ms/winui-project-info.

namespace JASM.ModManager.WinUI.Views.CharacterDetailsPages;

/// <summary>
/// 模组列表网格控件，以表格形式展示角色模组并支持排序、选择与内联编辑。
/// </summary>
public sealed partial class ModGrid : UserControl
{
    /// <summary>
    /// 内部的 DataGrid 实例，供外部访问表格状态。
    /// </summary>
    public DataGrid DataGrid { get; }

    /// <summary>
    /// 初始化控件组件，并在卸载时解除事件订阅。
    /// </summary>
    public ModGrid()
    {
        InitializeComponent();
        Unloaded += OnUnloaded;
        DataGrid = ModListGrid;
    }


    /// <summary>
    /// 标识 <see cref="ViewModel"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel), typeof(ModGridVM), typeof(ModGrid), new PropertyMetadata(default(ModGridVM)));

    /// <summary>
    /// 网格绑定的视图模型。
    /// </summary>
    public ModGridVM ViewModel
    {
        get { return (ModGridVM)GetValue(ViewModelProperty); }
        set
        {
            SetValue(ViewModelProperty, value);
            OnViewModelSetHandler(ViewModel);
        }
    }

    /// <summary>
    /// 选中项变化时，将新增与移除的模组行同步给视图模型。
    /// </summary>
    private void ModListGrid_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ViewModel.SelectionChanged_EventHandler(
            e.AddedItems.OfType<ModRowVM>().ToArray(),
            e.RemovedItems.OfType<ModRowVM>().ToArray());
    }


    /// <summary>
    /// 视图模型设置后订阅其选择、排序与初始化事件。
    /// </summary>
    private void OnViewModelSetHandler(ModGridVM viewModel)
    {
        viewModel.SelectModEvent += ViewModelOnSelectModEvent;
        viewModel.SortEvent += SetSortUiEventHandler;
        viewModel.OnInitialized += ViewModel_OnInitialized;
    }

    /// <summary>
    /// 视图模型初始化完成后，若所有模组都没有描述，则收窄备注列宽度。
    /// </summary>
    private void ViewModel_OnInitialized(object? sender, EventArgs e)
    {
        var mods = new List<ModRowVM>(ViewModel.GridMods);
        if (mods.All(m => m.Description.IsNullOrEmpty()))
            NotesColumn.Width = DataGridLength.SizeToHeader;
    }

    /// <summary>
    /// 响应视图模型的选择请求，选中对应索引的模组行。
    /// </summary>
    private void ViewModelOnSelectModEvent(object? sender, ModGridVM.SelectModRowEventArgs e)
    {
        DataGrid.SelectedIndex = e.Index;
    }

    /// <summary>
    /// 控件卸载时解除事件订阅，避免视图模型持有已释放控件的引用。
    /// </summary>
    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        try
        {
            ViewModel.SelectModEvent -= ViewModelOnSelectModEvent;
            ViewModel.SortEvent -= SetSortUiEventHandler;
            ViewModel.OnInitialized -= ViewModel_OnInitialized;
        }
        catch (Exception)
        {
            // 视图模型可能已被释放，此时忽略取消失败
            // 已忽略
        }
    }

    /// <summary>
    /// 根据视图模型的排序事件更新列头排序指示，并清除其他列的指示。
    /// </summary>
    private void SetSortUiEventHandler(object? sender, SortEvent sortEvent)
    {
        var column = DataGrid.Columns.FirstOrDefault(c => c.Tag.ToString() == sortEvent.SortColumn);
        if (column is null)
        {
            return;
        }

        column.SortDirection =
            sortEvent.IsDescending ? DataGridSortDirection.Descending : DataGridSortDirection.Ascending;

        // 清除其他列的排序指示图标
        foreach (var dgColumn in ModListGrid.Columns)
            if (dgColumn.Tag.ToString() != sortEvent.SortColumn)
                dgColumn.SortDirection = null;
    }

    /// <summary>
    /// 点击列头时切换该列的排序方向并通知视图模型。
    /// </summary>
    private void OnColumnSort(object? sender, DataGridColumnEventArgs e)
    {
        var sortColumn = e.Column.Tag.ToString() ?? "";
        // 首次点击或当前为升序时改为降序，否则改为升序
        var isDescending = e.Column.SortDirection == null || e.Column.SortDirection == DataGridSortDirection.Ascending;
        e.Column.SortDirection = isDescending ? DataGridSortDirection.Descending : DataGridSortDirection.Ascending;


        ViewModel.SetModSorting(sortColumn, isDescending, true);


        // 清除其他列的排序指示图标
        foreach (var dgColumn in ModListGrid.Columns)
            if (dgColumn.Tag.ToString() != sortColumn)
                dgColumn.SortDirection = null;
    }

    /// <summary>
    /// 将按键交给视图模型处理。
    /// </summary>
    private async void ModListGrid_OnKeyDown(object sender, KeyRoutedEventArgs e) => await ViewModel.OnKeyDown_EventHandlerAsync(e.Key).ConfigureAwait(false);

    /// <summary>
    /// 指针进入“有更新”通知按钮时显示手形光标。
    /// </summary>
    private void NotificationButton_OnPointerEntered(object sender, PointerRoutedEventArgs e)
    {
        if (sender is not Button button)
            return;
        if (button.DataContext is not ModRowVM_ModNotificationVM modNotification)
            return;
        if (modNotification.AttentionType != AttentionType.UpdateAvailable)
            return;


        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.Hand);
    }

    /// <summary>
    /// 指针离开通知按钮时恢复箭头光标。
    /// </summary>
    private void NotificationButton_OnPointerExited(object sender, PointerRoutedEventArgs e)
    {
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.Arrow);
    }

    /// <summary>
    /// 单元格编辑结束时，根据被编辑的列（作者/自定义名称/描述）提交模组设置更新。
    /// </summary>
    private void ModListGrid_OnCellEditEnding(object? sender, DataGridCellEditEndingEventArgs e)
    {
        if (e.EditAction == DataGridEditAction.Cancel)
            return;

        var mod = (ModRowVM)e.Row.DataContext;


        if (e.Column.Tag.ToString() == nameof(ModRowVM.Author))
        {
            if (!IsValueUpdated(mod.Author, out var newValue))
                return;

            var updateRequest = new UpdateSettingsRequest()
            {
                SetAuthor = newValue
            };

            _ = UpdateModSettingsAsync(updateRequest);
        }
        else if (e.Column.Tag.ToString() == nameof(ModRowVM.DisplayName))
        {
            if (!IsValueUpdated(mod.DisplayName, out var newValue))
                return;

            var updateRequest = new UpdateSettingsRequest()
            {
                SetCustomName = newValue
            };

            _ = UpdateModSettingsAsync(updateRequest);
        }
        else if (e.Column.Tag.ToString() == nameof(ModRowVM.Description))
        {
            if (!IsValueUpdated(mod.Description, out var newValue))
                return;

            var updateRequest = new UpdateSettingsRequest()
            {
                SetDescription = newValue
            };

            _ = UpdateModSettingsAsync(updateRequest);
        }
        else
        {
            // 不支持编辑的列
            //Debugger.Break();
        }

        return;

        // 判断编辑后的值（去除首尾空白）是否与原值不同
        bool IsValueUpdated(string oldValue, out string newValue)
        {
            var textBox = (TextBox)e.EditingElement;
            newValue = textBox.Text.Trim();

            return newValue != oldValue;
        }

        async Task UpdateModSettingsAsync(UpdateSettingsRequest updateRequest)
        {
            var arg = new ModGridVM.UpdateModSettingsArgument(mod, updateRequest);

            if (mod.UpdateModSettingsCommand.CanExecute(arg) == false)
                return;

            await mod.UpdateModSettingsCommand.ExecuteAsync(arg).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 单元格编辑完成后触发整行属性变更通知，刷新表格显示。
    /// </summary>
    private void ModListGrid_OnCellEditEnded(object? sender, DataGridCellEditEndedEventArgs e)
    {
        if (e.EditAction == DataGridEditAction.Cancel)
            return;

        if (e.Row.DataContext is not ModRowVM mod)
            return;

        mod.TriggerPropertyChanged(string.Empty);
    }

    /// <summary>
    /// 点击通知按钮时，若为“有更新”通知则打开更新窗口。
    /// </summary>
    private void Notification_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button)
            return;
        if (button.DataContext is not ModRowVM_ModNotificationVM modNotification)
            return;
        if (modNotification.AttentionType != AttentionType.UpdateAvailable)
            return;

        if (ViewModel.OpenNewModsWindowCommand.CanExecute(modNotification))
            ViewModel.OpenNewModsWindowCommand.ExecuteAsync(modNotification);
    }
}