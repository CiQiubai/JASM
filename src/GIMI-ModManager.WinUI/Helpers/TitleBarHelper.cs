using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using System.Runtime.InteropServices;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace GIMI_ModManager.WinUI.Helpers;

// 用于规避自定义标题栏缺陷的辅助类。
// 免责声明：下面使用的资源键名与颜色值可能会变化，请不要依赖它们。
// https://github.com/microsoft/TemplateStudio/issues/4516

/// <summary>
/// 自定义标题栏辅助类，负责按主题更新窗口标题栏颜色，并规避自定义标题栏的已知显示缺陷。
/// </summary>
internal class TitleBarHelper
{
    // 窗口激活状态相关常量，对应 Win32 WM_ACTIVATE 消息的 wParam 取值。
    private const int WAINACTIVE = 0x00;
    private const int WAACTIVE = 0x01;
    private const int WMACTIVATE = 0x0006;

    // 获取当前前台窗口句柄。
    [DllImport("user32.dll")]
    private static extern IntPtr GetActiveWindow();

    // 向窗口发送消息，用于模拟激活/取消激活以刷新标题栏。
    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, IntPtr lParam);

    /// <summary>
    /// 根据指定主题刷新自定义标题栏的前景、按钮背景、描边等资源颜色。
    /// </summary>
    /// <param name="window">要刷新标题栏的窗口。</param>
    /// <param name="theme">要应用的元素主题；为 <see cref="ElementTheme.Default"/> 时按系统背景色推断实际主题。</param>
    public static void UpdateTitleBar(WindowEx window, ElementTheme theme)
    {
        // 只有在窗口内容扩展到标题栏区域时才需要处理标题栏颜色。
        if (window.ExtendsContentIntoTitleBar)
        {
            // 主题为默认时，根据系统背景色推断当前是浅色还是深色主题。
            if (theme == ElementTheme.Default)
            {
                var uiSettings = new UISettings();
                var background = uiSettings.GetColorValue(UIColorType.Background);

                theme = background == Colors.White ? ElementTheme.Light : ElementTheme.Dark;
            }

            // 若仍无法确定主题，则回退到应用请求的主题。
            if (theme == ElementTheme.Default)
            {
                theme = Application.Current.RequestedTheme == ApplicationTheme.Light ? ElementTheme.Light : ElementTheme.Dark;
            }

            // 标题文字颜色。
            Application.Current.Resources["WindowCaptionForeground"] = theme switch
            {
                ElementTheme.Dark => new SolidColorBrush(Colors.White),
                ElementTheme.Light => new SolidColorBrush(Colors.Black),
                _ => new SolidColorBrush(Colors.Transparent)
            };

            // 禁用状态下的标题文字颜色（0x66 表示约 40% 不透明度）。
            Application.Current.Resources["WindowCaptionForegroundDisabled"] = theme switch
            {
                ElementTheme.Dark => new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)),
                ElementTheme.Light => new SolidColorBrush(Color.FromArgb(0x66, 0x00, 0x00, 0x00)),
                _ => new SolidColorBrush(Colors.Transparent)
            };

            // 鼠标悬停时的标题栏按钮背景色（0x33 表示约 20% 不透明度）。
            Application.Current.Resources["WindowCaptionButtonBackgroundPointerOver"] = theme switch
            {
                ElementTheme.Dark => new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
                ElementTheme.Light => new SolidColorBrush(Color.FromArgb(0x33, 0x00, 0x00, 0x00)),
                _ => new SolidColorBrush(Colors.Transparent)
            };

            // 按下时的标题栏按钮背景色。
            Application.Current.Resources["WindowCaptionButtonBackgroundPressed"] = theme switch
            {
                ElementTheme.Dark => new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)),
                ElementTheme.Light => new SolidColorBrush(Color.FromArgb(0x66, 0x00, 0x00, 0x00)),
                _ => new SolidColorBrush(Colors.Transparent)
            };

            // 鼠标悬停时的标题栏按钮描边颜色。
            Application.Current.Resources["WindowCaptionButtonStrokePointerOver"] = theme switch
            {
                ElementTheme.Dark => new SolidColorBrush(Colors.White),
                ElementTheme.Light => new SolidColorBrush(Colors.Black),
                _ => new SolidColorBrush(Colors.Transparent)
            };

            // 按下时的标题栏按钮描边颜色。
            Application.Current.Resources["WindowCaptionButtonStrokePressed"] = theme switch
            {
                ElementTheme.Dark => new SolidColorBrush(Colors.White),
                ElementTheme.Light => new SolidColorBrush(Colors.Black),
                _ => new SolidColorBrush(Colors.Transparent)
            };

            // 标题栏背景保持透明，以便内容区延伸绘制。
            Application.Current.Resources["WindowCaptionBackground"] = new SolidColorBrush(Colors.Transparent);
            Application.Current.Resources["WindowCaptionBackgroundDisabled"] = new SolidColorBrush(Colors.Transparent);

            // 通过模拟一次"取消激活 → 激活"的消息往返，强制窗口重绘标题栏以应用新颜色。
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
            if (hwnd == GetActiveWindow())
            {
                SendMessage(hwnd, WMACTIVATE, WAINACTIVE, IntPtr.Zero);
                SendMessage(hwnd, WMACTIVATE, WAACTIVE, IntPtr.Zero);
            }
            else
            {
                SendMessage(hwnd, WMACTIVATE, WAACTIVE, IntPtr.Zero);
                SendMessage(hwnd, WMACTIVATE, WAINACTIVE, IntPtr.Zero);
            }
        }
    }

    /// <summary>
    /// 根据标题栏当前的实际主题，设置标题文字颜色并刷新标题栏。
    /// </summary>
    /// <param name="window">要刷新标题栏的窗口。</param>
    /// <param name="actualTheme">标题栏当前实际生效的主题。</param>
    public static void ApplySystemThemeToCaptionButtons(WindowEx window, ElementTheme actualTheme)
    {
        var res = Application.Current.Resources;
        if (actualTheme == ElementTheme.Dark)
        {
            res["WindowCaptionForeground"] = Colors.White;
        }
        else
        {
            res["WindowCaptionForeground"] = Colors.Black;
        }

        UpdateTitleBar(window, actualTheme);
    }
}