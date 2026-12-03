using JASM.ModManager.WinUI.ViewModels.CharacterDetailsViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

// 要详细了解 WinUI、WinUI 项目结构以及我们的项目模板，
// 请参见：http://aka.ms/winui-project-info.

namespace JASM.ModManager.WinUI.Views.CharacterDetailsPages;

/// <summary>
/// 角色卡片控件，在角色详情页中以卡片形式展示单个角色及其皮肤选择区域。
/// </summary>
public sealed partial class CharacterCard : UserControl
{
    /// <summary>
    /// 卡片顶部的角色主视觉容器。
    /// </summary>
    public Grid ItemHero { get; }

    /// <summary>
    /// 用于选择角色皮肤的容器。
    /// </summary>
    public StackPanel SelectSkinBox { get; }

    /// <summary>
    /// 初始化控件组件并暴露 XAML 中定义的元素。
    /// </summary>
    public CharacterCard()
    {
        InitializeComponent();
        ItemHero = itemHero;
        SelectSkinBox = selectSkinBox;
    }


    /// <summary>
    /// 标识 <see cref="ViewModel"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel), typeof(CharacterDetailsViewModel), typeof(CharacterCard),
        new PropertyMetadata(default(CharacterDetailsViewModel)));

    /// <summary>
    /// 卡片绑定的角色详情视图模型。
    /// </summary>
    public CharacterDetailsViewModel ViewModel
    {
        get { return (CharacterDetailsViewModel)GetValue(ViewModelProperty); }
        set { SetValue(ViewModelProperty, value); }
    }
}