using GIMI_ModManager.WinUI.Contracts.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Navigation;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage.Streams;
using Windows.System;

// 要详细了解 WinUI、WinUI 项目结构以及我们的项目模板，
// 请参见：http://aka.ms/winui-project-info.

namespace GIMI_ModManager.WinUI.Views;

/// <summary>
/// 彩蛋页面，播放内嵌音频并展示可点击的趣味内容。
/// </summary>
public sealed partial class EasterEggPage : Page
{
    /// <summary>
    /// 由依赖注入容器提供的导航服务。
    /// </summary>
    [Inject]
    public partial INavigationService NavigationService { get; }

    /// <summary>
    /// 播放内嵌彩蛋音频的媒体播放器，离开页面或卸载时置空。
    /// </summary>
    public MediaPlayer? MediaPlayer { get; private set; }

    // 从程序集资源中加载的彩蛋音频流
    private IRandomAccessStream _stream = typeof(App).Assembly.GetManifestResourceStream
        ("GIMI_ModManager.WinUI.Assets.easterEgg.mp3").AsRandomAccessStream();

    /// <summary>
    /// 初始化页面组件，并在卸载时停止播放并释放音频流。
    /// </summary>
    public EasterEggPage()
    {
        InitializeComponent();
        Unloaded += (sender, args) =>
        {
            MediaPlayer?.Pause();
            MediaPlayer = null;
            _mediaPlayer?.Pause();
            MediaPlayer = null;
            _stream.Dispose();
        };
    }


    /// <summary>
    /// 导航到本页时创建媒体播放器并开始播放内嵌音频。
    /// </summary>
    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);

        MediaPlayer = new MediaPlayer();
        MediaPlayer.Source =
            MediaSource.CreateFromStream(_stream, "audio/mp3");
        MediaPlayer.Play();
    }

    /// <summary>
    /// 离开本页时停止所有播放并清空导航后退栈，防止用户回退到彩蛋页。
    /// </summary>
    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        MediaPlayer?.Pause();
        MediaPlayer = null;
        _mediaPlayer?.Pause();
        MediaPlayer = null;
        NavigationService.Frame?.BackStack.Clear();
    }


    /// <summary>
    /// 依次打开工具主页与一个彩蛋视频链接。
    /// </summary>
    private async void ButtonBase_OnClick(object sender, RoutedEventArgs e)
    {
        await Launcher.LaunchUriAsync(new Uri("https://gamebanana.com/tools/14574"));
        await Launcher.LaunchUriAsync(new Uri("https://www.youtube.com/watch?v=dQw4w9WgXcQ?autoplay=1"));
    }

    // 防止图片加载失败时反复替换图片源造成循环
    private bool _isFailed;

    /// <summary>
    /// 图片加载失败时替换为备用的表情包图片，且只尝试一次。
    /// </summary>
    private void Image_OnImageFailed(object sender, ExceptionRoutedEventArgs e)
    {
        if (_isFailed)
        {
            return;
        }

        _isFailed = true;
        Image.Source = new BitmapImage(new Uri("https://media.tenor.com/cxBKOemPWZIAAAAC/pepe-clap.gif"));
    }

    // 指针悬停时临时播放的提示音播放器
    private MediaPlayer? _mediaPlayer;

    /// <summary>
    /// 指针进入时播放网络提示音并暂停背景音乐。
    /// </summary>
    private void UIElement_OnPointerEntered(object sender, PointerRoutedEventArgs e)
    {
        //https://www.myinstants.com/media/sounds/999-social-credit-siren.mp3
        _mediaPlayer = new MediaPlayer();

        _mediaPlayer.Source =
            MediaSource.CreateFromUri(new Uri("https://www.myinstants.com/media/sounds/999-social-credit-siren.mp3"));

        _mediaPlayer.Play();
        MediaPlayer?.Pause();
    }

    /// <summary>
    /// 指针离开时停止提示音并恢复背景音乐。
    /// </summary>
    private void UIElement_OnPointerExited(object sender, PointerRoutedEventArgs e)
    {
        _mediaPlayer?.Pause();
        _mediaPlayer = null;
        MediaPlayer?.Play();
    }
}