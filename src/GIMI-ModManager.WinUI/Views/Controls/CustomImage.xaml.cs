using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Windows.Input;

// 要详细了解 WinUI、WinUI 项目结构以及我们的项目模板，
// 请参见：http://aka.ms/winui-project-info.

namespace GIMI_ModManager.WinUI.Views.Controls;

/// <summary>
/// 带编辑、复制、粘贴等操作按钮和右键菜单的图片控件。
/// </summary>
public sealed partial class CustomImage : UserControl
{
    /// <summary>
    /// 初始化控件组件。
    /// </summary>
    public CustomImage()
    {
        InitializeComponent();
    }


    /// <summary>
    /// 标识 <see cref="ImageUri"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty ImageUriProperty = DependencyProperty.Register(
        nameof(ImageUri), typeof(Uri), typeof(CustomImage), new PropertyMetadata(default(Uri)));

    /// <summary>
    /// 要显示的图片地址。
    /// </summary>
    public Uri ImageUri
    {
        get => (Uri)GetValue(ImageUriProperty);
        set => SetValue(ImageUriProperty, value);
    }


    /// <summary>
    /// 标识 <see cref="IsContextMenuEnabled"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty IsContextMenuEnabledProperty = DependencyProperty.Register(
        nameof(IsContextMenuEnabled), typeof(bool), typeof(CustomImage), new PropertyMetadata(default(bool)));

    /// <summary>
    /// 是否启用右键菜单；设置时同时绑定或解绑控件的上下文弹出菜单。
    /// </summary>
    public bool IsContextMenuEnabled
    {
        get => (bool)GetValue(IsContextMenuEnabledProperty);
        set
        {
            SetValue(IsContextMenuEnabledProperty, value);
            CustomImageControl.ContextFlyout = value ? CustomImageFlyout : null;
        }
    }

    /// <summary>
    /// 标识 <see cref="EditButtonCommand"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty EditButtonCommandProperty = DependencyProperty.Register(
        nameof(EditButtonCommand), typeof(ICommand), typeof(CustomImage), new PropertyMetadata(default(ICommand)));

    /// <summary>
    /// 点击编辑按钮时执行的命令。
    /// </summary>
    public ICommand EditButtonCommand
    {
        get { return (ICommand)GetValue(EditButtonCommandProperty); }
        set { SetValue(EditButtonCommandProperty, value); }
    }

    /// <summary>
    /// 标识 <see cref="ButtonHorizontalAlignment"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty ButtonHorizontalAlignmentProperty = DependencyProperty.Register(
        nameof(ButtonHorizontalAlignment), typeof(HorizontalAlignment), typeof(CustomImage),
        new PropertyMetadata(HorizontalAlignment.Right));

    /// <summary>
    /// 操作按钮的水平对齐方式；左侧时使用返回图标，右侧时使用编辑图标。
    /// </summary>
    public HorizontalAlignment ButtonHorizontalAlignment
    {
        get => (HorizontalAlignment)GetValue(ButtonHorizontalAlignmentProperty);
        set
        {
            SetValue(ButtonHorizontalAlignmentProperty, value);

            switch (value)
            {
                case HorizontalAlignment.Left:
                    EditButtonFontIcon.Glyph = "\uEB7E";
                    break;
                case HorizontalAlignment.Right:
                    EditButtonFontIcon.Glyph = "\uE70F";
                    break;
            }
        }
    }

    /// <summary>
    /// 标识 <see cref="ButtonVerticalAlignment"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty ButtonVerticalAlignmentProperty = DependencyProperty.Register(
        nameof(ButtonVerticalAlignment), typeof(VerticalAlignment), typeof(CustomImage),
        new PropertyMetadata(VerticalAlignment.Top));

    /// <summary>
    /// 操作按钮的垂直对齐方式。
    /// </summary>
    public VerticalAlignment ButtonVerticalAlignment
    {
        get => (VerticalAlignment)GetValue(ButtonVerticalAlignmentProperty);
        set => SetValue(ButtonVerticalAlignmentProperty, value);
    }


    // 右键菜单中的粘贴按钮

    /// <summary>
    /// 标识 <see cref="PasteButtonCommand"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty PasteButtonCommandProperty = DependencyProperty.Register(
        nameof(PasteButtonCommand), typeof(ICommand), typeof(CustomImage), new PropertyMetadata(default(ICommand)));

    /// <summary>
    /// 右键菜单中粘贴按钮的命令。
    /// </summary>
    public ICommand PasteButtonCommand
    {
        get { return (ICommand)GetValue(PasteButtonCommandProperty); }
        set { SetValue(PasteButtonCommandProperty, value); }
    }

    // 右键菜单中的复制按钮

    /// <summary>
    /// 标识 <see cref="CopyButtonCommand"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty CopyButtonCommandProperty = DependencyProperty.Register(
        nameof(CopyButtonCommand), typeof(ICommand), typeof(CustomImage), new PropertyMetadata(default(ICommand)));

    /// <summary>
    /// 右键菜单中复制按钮的命令。
    /// </summary>
    public ICommand CopyButtonCommand
    {
        get { return (ICommand)GetValue(CopyButtonCommandProperty); }
        set { SetValue(CopyButtonCommandProperty, value); }
    }
    // 右键菜单中的清除按钮

    /// <summary>
    /// 标识 <see cref="ClearButtonCommand"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty ClearButtonCommandProperty = DependencyProperty.Register(
        nameof(ClearButtonCommand), typeof(ICommand), typeof(CustomImage), new PropertyMetadata(default(ICommand)));

    /// <summary>
    /// 右键菜单中清除按钮的命令。
    /// </summary>
    public ICommand ClearButtonCommand
    {
        get { return (ICommand)GetValue(ClearButtonCommandProperty); }
        set { SetValue(ClearButtonCommandProperty, value); }
    }


    /// <summary>
    /// 标识 <see cref="EditButtonVisibility"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty EditButtonVisibilityProperty = DependencyProperty.Register(
        nameof(EditButtonVisibility), typeof(Visibility), typeof(CustomImage),
        new PropertyMetadata(default(Visibility)));

    /// <summary>
    /// 编辑按钮的可见性。
    /// </summary>
    public Visibility EditButtonVisibility
    {
        get { return (Visibility)GetValue(EditButtonVisibilityProperty); }
        set { SetValue(EditButtonVisibilityProperty, value); }
    }

    /// <summary>
    /// 标识 <see cref="CopyButtonVisibility"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty CopyButtonVisibilityProperty = DependencyProperty.Register(nameof(CopyButtonVisibility), typeof(Visibility),
        typeof(CustomImage), new PropertyMetadata(default(Visibility)));

    /// <summary>
    /// 复制按钮的可见性。
    /// </summary>
    public Visibility CopyButtonVisibility
    {
        get => (Visibility)GetValue(CopyButtonVisibilityProperty);
        set => SetValue(CopyButtonVisibilityProperty, value);
    }
}