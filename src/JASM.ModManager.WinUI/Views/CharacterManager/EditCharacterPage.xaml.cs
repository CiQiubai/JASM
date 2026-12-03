using JASM.ModManager.WinUI.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using System.ComponentModel;

namespace JASM.ModManager.WinUI.Views.CharacterManager;

/// <summary>
/// 编辑角色页面，用于修改已有角色的信息，并根据角色启用状态改变背景。
/// </summary>
public sealed partial class EditCharacterPage : Page
{
    /// <summary>
    /// 由依赖注入容器提供的编辑角色视图模型。
    /// </summary>
    [Inject]
    public partial EditCharacterViewModel ViewModel { get; }

    /// <summary>
    /// 初始化页面组件，监听角色状态变化并设置初始背景。
    /// </summary>
    public EditCharacterPage()
    {
        InitializeComponent();

        ViewModel.CharacterStatus.PropertyChanged += CharacterStatus_PropertyChanged;
        SetBackground();
    }

    /// <summary>
    /// 角色启用/禁用状态变化时刷新页面背景。
    /// </summary>
    private void CharacterStatus_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ViewModel.CharacterStatus.IsEnabled)
            or nameof(ViewModel.CharacterStatus.IsDisabled))
            SetBackground();
    }

    /// <summary>
    /// 根据角色是否被禁用，选择默认卡片背景或置灰背景。
    /// </summary>
    private void SetBackground()
    {
        var background = Application.Current.Resources["CardBackgroundFillColorDefaultBrush"] as SolidColorBrush;
        if (ViewModel.CharacterStatus.IsDisabled)
            background = Application.Current.Resources["SmokeFillColorDefaultBrush"] as SolidColorBrush;

        EditCharacterPageGrid.Background = background;
    }

    /// <summary>
    /// 导航到本页时把导航参数交给视图模型处理。
    /// </summary>
    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _ = ViewModel.OnNavigatedToAsync(e.Parameter);
    }
}