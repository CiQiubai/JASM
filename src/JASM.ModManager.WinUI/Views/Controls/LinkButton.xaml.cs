using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;

// 要详细了解 WinUI、WinUI 项目结构以及我们的项目模板，
// 请参见：http://aka.ms/winui-project-info.

namespace JASM.ModManager.WinUI.Views.Controls;

/// <summary>
/// 超链接样式按钮，支持点击打开本地文件夹或通过右键菜单复制链接。
/// </summary>
public sealed partial class LinkButton : UserControl
{
    /// <summary>
    /// 初始化控件组件。
    /// </summary>
    public LinkButton()
    {
        InitializeComponent();
    }


    /// <summary>
    /// 标识 <see cref="Link"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty LinkProperty = DependencyProperty.Register(
        nameof(Link), typeof(Uri), typeof(LinkButton), new PropertyMetadata(default(Uri)));

    /// <summary>
    /// 链接地址，可为本地文件路径或网页地址。
    /// </summary>
    public Uri Link
    {
        get { return (Uri)GetValue(LinkProperty); }
        set { SetValue(LinkProperty, value); }
    }

    /// <summary>
    /// 标识 <see cref="Text"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(LinkButton), new PropertyMetadata(default(string)));

    /// <summary>
    /// 按钮显示的文字。
    /// </summary>
    public string Text
    {
        get { return (string)GetValue(TextProperty); }
        set { SetValue(TextProperty, value); }
    }

    /// <summary>
    /// 标识 <see cref="TextStyle"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty TextStyleProperty = DependencyProperty.Register(
        nameof(TextStyle), typeof(Style), typeof(LinkButton), new PropertyMetadata(default(Style)));

    /// <summary>
    /// 按钮文字的样式。
    /// </summary>
    public Style TextStyle
    {
        get { return (Style)GetValue(TextStyleProperty); }
        set { SetValue(TextStyleProperty, value); }
    }

    /// <summary>
    /// 点击按钮时，若链接指向本地文件则打开其所在文件夹。
    /// </summary>
    private async void ButtonBase_OnClick(object sender, RoutedEventArgs e)
    {
        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if (Link != null && Link.IsFile)
        {
            await Launcher.LaunchFolderPathAsync(Link.LocalPath);
        }
    }

    /// <summary>
    /// 将链接文本（本地路径或完整地址）复制到剪贴板。
    /// </summary>
    private void MenuFlyoutItem_CopyLink(object sender, RoutedEventArgs e)
    {
        if (Link is null)
            return;
        var dataPackage = new DataPackage();
        // 本地文件复制为路径，其他链接复制为完整 URI 字符串
        var linkText = Link.Scheme == Uri.UriSchemeFile ? Link.LocalPath : Link.ToString();
        dataPackage.SetText(linkText);
        Clipboard.SetContent(dataPackage);
    }
}