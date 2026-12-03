using JASM.ModManager.WinUI.ViewModels.CharacterDetailsViewModels.SubViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

// 要详细了解 WinUI、WinUI 项目结构以及我们的项目模板，
// 请参见：http://aka.ms/winui-project-info.

namespace JASM.ModManager.WinUI.Views.CharacterDetailsPages;

/// <summary>
/// 模组详情面板控件，展示模组信息并支持拖放图片设置封面。
/// </summary>
public sealed partial class ModPane : UserControl
{
    /// <summary>
    /// 初始化控件组件。
    /// </summary>
    public ModPane()
    {
        InitializeComponent();
    }


    /// <summary>
    /// 标识 <see cref="ViewModel"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel), typeof(ModPaneVM), typeof(ModPane), new PropertyMetadata(default(ModPaneVM)));

    /// <summary>
    /// 面板绑定的视图模型。
    /// </summary>
    public ModPaneVM ViewModel
    {
        get { return (ModPaneVM)GetValue(ViewModelProperty); }
        set
        {
            SetValue(ViewModelProperty, value);
            OnViewModelSetHandler(ViewModel);
        }
    }


    /// <summary>
    /// 视图模型设置后的处理入口，目前无需额外处理。
    /// </summary>
    private void OnViewModelSetHandler(ModPaneVM viewModel)
    {
    }


    /// <summary>
    /// 拖入时校验拖放内容是否为可接受的图片链接或文件，并决定是否接受复制操作。
    /// </summary>
    private async void PaneImage_OnDragEnter(object sender, DragEventArgs e)
    {
        // 只读或正处于硬性忙碌状态时不接受拖放
        if (ViewModel.IsReadOnly || ViewModel.BusySetter.IsHardBusy)
            return;
        // 异步获取数据前必须先取得延迟完成对象，否则拖放事件会被提前结束
        var deferral = e.GetDeferral();

        if (e.DataView.Contains(StandardDataFormats.WebLink))
        {
            var url = await e.DataView.GetWebLinkAsync();
            var isValidHttpLink = ViewModel.CanSetImageFromDragDropWeb(url);
            if (isValidHttpLink)
                e.AcceptedOperation = DataPackageOperation.Copy;
        }
        else if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            var data = await e.DataView.GetStorageItemsAsync();
            if (ViewModel.CanSetImageFromDragDropStorageItem(data))
                e.AcceptedOperation = DataPackageOperation.Copy;
        }

        deferral.Complete();
    }

    /// <summary>
    /// 放下时根据内容类型从网页链接或本地文件设置模组图片。
    /// </summary>
    private async void PaneImage_OnDrop(object sender, DragEventArgs e)
    {
        if (ViewModel.IsReadOnly || ViewModel.BusySetter.IsHardBusy)
            return;

        // 异步获取数据前保持拖放操作未完成
        var deferral = e.GetDeferral();
        if (e.DataView.Contains(StandardDataFormats.Uri))
        {
            var uri = await e.DataView.GetUriAsync();
            await ViewModel.SetImageFromDragDropWeb(uri);
        }
        else if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            await ViewModel.SetImageFromDragDropFile(await e.DataView.GetStorageItemsAsync());
        }

        deferral.Complete();
    }
}