

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace JASM.ModManager.WinUI.Views.Controls;

/// <summary>
/// 可在文本展示与文本编辑两种状态之间切换的控件。
/// </summary>
public sealed partial class EditableTextBlock : UserControl
{
    /// <summary>
    /// 初始化控件组件。
    /// </summary>
    public EditableTextBlock()
    {
        this.InitializeComponent();
    }

    /// <summary>
    /// 以编程方式将焦点移到内部输入框。
    /// </summary>
    public void SetFocus()
    {
        TextBox.Focus(FocusState.Programmatic);
    }

    /// <summary>
    /// 标识 <see cref="Text"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(EditableTextBlock), new PropertyMetadata(default(string)));

    /// <summary>
    /// 展示或编辑的文本内容。
    /// </summary>
    public string Text
    {
        get { return (string)GetValue(TextProperty); }
        set { SetValue(TextProperty, value); }
    }

    /// <summary>
    /// 标识 <see cref="IsEditMode"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty IsEditModeProperty = DependencyProperty.Register(
        nameof(IsEditMode), typeof(bool), typeof(EditableTextBlock), new PropertyMetadata(default(bool)));

    /// <summary>
    /// 是否处于编辑状态；为 <see langword="true"/> 时显示输入框，否则显示文本块。
    /// </summary>
    public bool IsEditMode
    {
        get { return (bool)GetValue(IsEditModeProperty); }
        set
        {
            SetValue(IsEditModeProperty, value);
            UpdateVisibility();
        }
    }


    /// <summary>
    /// 根据编辑状态切换文本块与输入框的可见性。
    /// </summary>
    private void UpdateVisibility()
    {
        if (IsEditMode)
        {
            TextBlock.Visibility = Visibility.Collapsed;
            TextBox.Visibility = Visibility.Visible;
        }
        else
        {
            TextBlock.Visibility = Visibility.Visible;
            TextBox.Visibility = Visibility.Collapsed;
        }
    }


    /// <summary>
    /// 标识 <see cref="TextAlignment"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty TextAlignmentProperty = DependencyProperty.Register(
        nameof(TextAlignment), typeof(TextAlignment), typeof(EditableTextBlock), new PropertyMetadata(TextAlignment.Left));

    /// <summary>
    /// 文本的对齐方式。
    /// </summary>
    public TextAlignment TextAlignment
    {
        get { return (TextAlignment)GetValue(TextAlignmentProperty); }
        set { SetValue(TextAlignmentProperty, value); }
    }


    /// <summary>
    /// 标识 <see cref="Style"/> 依赖属性。
    /// </summary>
    public static new readonly DependencyProperty StyleProperty = DependencyProperty.Register(
        nameof(Style), typeof(Style), typeof(EditableTextBlock), new PropertyMetadata(default(Style)));

    /// <summary>
    /// 应用于控件的样式（遮蔽基类的同名属性，以便参与依赖属性系统）。
    /// </summary>
    public new Style Style
    {
        get { return (Style)GetValue(StyleProperty); }
        set { SetValue(StyleProperty, value); }
    }


    /// <summary>
    /// 在输入框中按回车时退出编辑模式。
    /// </summary>
    private void TextBox_OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            IsEditMode = false;
        }
    }

    /// <summary>
    /// 标识 <see cref="TextSelectionStart"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty TextSelectionStartProperty = DependencyProperty.Register(
        nameof(TextSelectionStart), typeof(int), typeof(EditableTextBlock), new PropertyMetadata(default(int)));

    /// <summary>
    /// 进入编辑模式时文本的起始选中位置。
    /// </summary>
    public int TextSelectionStart
    {
        get { return (int)GetValue(TextSelectionStartProperty); }
        set { SetValue(TextSelectionStartProperty, value); }
    }
}