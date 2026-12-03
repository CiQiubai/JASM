using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;

// 要详细了解 WinUI、WinUI 项目结构以及我们的项目模板，
// 请参见：http://aka.ms/winui-project-info.

namespace JASM.ModManager.WinUI.Views.Controls;

/// <summary>
/// 可通过布尔值开关边框的容器控件。使用 <c>BorderColor</c> 与 <c>BorderSize</c> 自定义边框。
/// </summary>
[ContentProperty(Name = nameof(Children))]
public sealed partial class BoolBorder : UserControl
{
    /// <summary>
    /// 初始化控件，并将子元素集合指向内部边框的子元素。
    /// </summary>
    public BoolBorder()
    {
        InitializeComponent();
        Children = RootBorder.Children;
    }


    /// <summary>
    /// 标识 <see cref="ShowBorder"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty ShowBorderProperty = DependencyProperty.Register(
        nameof(ShowBorder), typeof(bool), typeof(BoolBorder), new PropertyMetadata(default(bool)));

    /// <summary>
    /// 是否显示边框。
    /// </summary>
    public bool ShowBorder
    {
        get { return (bool)GetValue(ShowBorderProperty); }
        set
        {
            SetValue(ShowBorderProperty, value);
            SetBorderSize(BorderSize);
        }
    }


    /// <summary>
    /// 标识 <see cref="BorderSize"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty BorderSizeProperty = DependencyProperty.Register(
        nameof(BorderSize), typeof(Thickness), typeof(BoolBorder), new PropertyMetadata(default(Thickness)));

    /// <summary>
    /// 边框粗细；隐藏边框时该值转为内边距，以保持布局尺寸不变。
    /// </summary>
    public Thickness BorderSize
    {
        get { return (Thickness)GetValue(BorderSizeProperty); }
        set
        {
            SetValue(BorderSizeProperty, value);
            SetBorderSize(value);
        }
    }


    /// <summary>
    /// 标识 <see cref="BorderColor"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty BorderColorProperty = DependencyProperty.Register(
        nameof(BorderColor), typeof(Brush), typeof(BoolBorder), new PropertyMetadata(default(Brush)));

    /// <summary>
    /// 边框颜色。
    /// </summary>
    public Brush BorderColor
    {
        get { return (Brush)GetValue(BorderColorProperty); }
        set { SetValue(BorderColorProperty, value); }
    }


    /// <summary>
    /// 标识 <see cref="Children"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty ChildrenProperty = DependencyProperty.Register(
        nameof(Children), typeof(UIElementCollection), typeof(BoolBorder),
        new PropertyMetadata(default(UIElementCollection)));

    /// <summary>
    /// 内部边框的子元素集合。
    /// </summary>
    public UIElementCollection Children
    {
        get { return (UIElementCollection)GetValue(ChildrenProperty); }
        set { SetValue(ChildrenProperty, value); }
    }


    /// <summary>
    /// 根据是否显示边框，在“边框粗细”与“等量内边距”之间切换，避免内容位置跳动。
    /// </summary>
    public void SetBorderSize(Thickness thickness)
    {
        if (ShowBorder)
        {
            RootBorder.BorderThickness = thickness;
            RootBorder.Padding = new Thickness(0);
        }
        else
        {
            RootBorder.Padding = thickness;
            RootBorder.BorderThickness = new Thickness(0);
        }
    }
}