using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.Core.Helpers;
using GIMI_ModManager.WinUI.ViewModels.SubVms;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

// 要详细了解 WinUI、WinUI 项目结构以及我们的项目模板，
// 请参见：http://aka.ms/winui-project-info.

namespace GIMI_ModManager.WinUI.Views.Controls;

/// <summary>
/// 文件夹选择控件，包含路径输入框、浏览按钮和校验信息展示区域。
/// </summary>
public sealed partial class FolderSelector : UserControl
{
    /// <summary>
    /// 初始化控件组件，并先赋予一个空的浏览命令，待外部绑定真实实现。
    /// </summary>
    public FolderSelector()
    {
        InitializeComponent();
        BrowseCommand = new AsyncRelayCommand(() => Task.CompletedTask);
    }

    /// <summary>
    /// 路径文本变化时触发，事件参数中携带当前文本。
    /// </summary>
    public event EventHandler<StringEventArgs>? PathChangedEvent;


    #region ValidationErrorText

    private static readonly DependencyProperty ValidationErrorTextProperty = DependencyProperty.Register(
        nameof(ValidationErrorText), typeof(ICollection<InfoMessage>), typeof(FolderSelector),
        new PropertyMetadata(default(ICollection<InfoMessage>)));

    /// <summary>
    /// 路径校验产生的一组提示信息，供界面展示。
    /// </summary>
    public ICollection<InfoMessage> ValidationErrorText
    {
        get => (ICollection<InfoMessage>)GetValue(ValidationErrorTextProperty);
        set => SetValue(ValidationErrorTextProperty, value);
    }

    #endregion

    #region Title

    /// <summary>
    /// 标识 <see cref="Title"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(FolderSelector), new PropertyMetadata("Folder:"));

    /// <summary>
    /// 控件标题，默认为“Folder:”。
    /// </summary>
    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    #endregion

    #region Footer

    private static readonly DependencyProperty FooterProperty = DependencyProperty.Register(
        nameof(Footer), typeof(string), typeof(FolderSelector), new PropertyMetadata(default(string)));

    /// <summary>
    /// 底部说明文字；为空时隐藏底部区域。
    /// </summary>
    public string Footer
    {
        get { return (string)GetValue(FooterProperty); }
        set
        {
            FooterWrapper.Visibility = value.IsNullOrEmpty() ? Visibility.Collapsed : Visibility.Visible;
            SetValue(FooterProperty, value);
        }
    }

    #endregion

    #region SelectedFolderValue

    /// <summary>
    /// 标识 <see cref="SelectedFolderValue"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty SelectedFolderValueProperty = DependencyProperty.Register(
        nameof(SelectedFolderValue), typeof(string), typeof(FolderSelector), new PropertyMetadata(default(string)));

    /// <summary>
    /// 当前选中的文件夹路径。
    /// </summary>
    public string SelectedFolderValue
    {
        get => (string)GetValue(SelectedFolderValueProperty);
        set => SetValue(SelectedFolderValueProperty, value);
    }

    #endregion

    #region BrowseCommand

    private static readonly DependencyProperty BrowseCommandProperty = DependencyProperty.Register(
        nameof(BrowseCommand), typeof(IAsyncRelayCommand), typeof(FolderSelector),
        new PropertyMetadata(default));

    /// <summary>
    /// 点击浏览按钮时执行的命令，通常用于弹出文件夹选择器。
    /// </summary>
    public IAsyncRelayCommand BrowseCommand
    {
        get => (IAsyncRelayCommand)GetValue(BrowseCommandProperty);
        set => SetValue(BrowseCommandProperty, value);
    }

    #endregion

    #region PlaceHolderText

    private static readonly DependencyProperty PlaceHolderTextProperty = DependencyProperty.Register(
        nameof(PlaceHolderText), typeof(string), typeof(FolderSelector), new PropertyMetadata(default(string)));

    /// <summary>
    /// 输入框为空时显示的占位文本。
    /// </summary>
    public string PlaceHolderText
    {
        get { return (string)GetValue(PlaceHolderTextProperty); }
        set { SetValue(PlaceHolderTextProperty, value); }
    }

    #endregion


    /// <summary>
    /// 路径输入框文本变化时，通过 <see cref="PathChangedEvent"/> 通知外部校验。
    /// </summary>
    private void SelectedFolderTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var text = (sender as TextBox)?.Text;
        PathChangedEvent?.Invoke(this, new StringEventArgs(text));
    }

    /// <summary>
    /// 携带字符串值的事件参数，用于传递路径文本。
    /// </summary>
    public class StringEventArgs : EventArgs
    {
        /// <summary>
        /// 使用指定文本初始化事件参数。
        /// </summary>
        /// <param name="value">路径文本。</param>
        public StringEventArgs(string? value)
        {
            Value = value;
        }

        /// <summary>
        /// 路径文本。
        /// </summary>
        public string? Value { get; set; }
    }
}