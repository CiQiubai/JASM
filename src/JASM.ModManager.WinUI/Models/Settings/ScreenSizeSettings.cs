using System.Text.Json.Serialization;
using Windows.Foundation;

namespace JASM.ModManager.WinUI.Models.Settings;

/// <summary>
/// 主窗口尺寸与位置的持久化设置。
/// </summary>
public class ScreenSizeSettings
{
    /// <summary>
    /// 创建默认的窗口尺寸设置。
    /// </summary>
    public ScreenSizeSettings()
    {
    }

    /// <summary>
    /// 使用给定的宽高创建窗口尺寸设置，宽高会转换为整数像素。
    /// </summary>
    /// <param name="width">窗口宽度。</param>
    /// <param name="height">窗口高度。</param>
    public ScreenSizeSettings(double width, double height)
    {
        Width = Convert.ToInt32(width);
        Height = Convert.ToInt32(height);
    }

    /// <summary>
    /// 该设置在设置存储中使用的键。
    /// </summary>
    [JsonIgnore]
    public const string Key = "ScreenSize";

    /// <summary>
    /// 是否持久化窗口尺寸。
    /// </summary>
    public bool PersistWindowSize { get; set; } = true;

    /// <summary>
    /// 窗口宽度（像素）。
    /// </summary>
    public int Width { get; set; }

    /// <summary>
    /// 窗口高度（像素）。
    /// </summary>
    public int Height { get; set; }

    /// <summary>
    /// 是否持久化窗口位置。
    /// </summary>
    public bool PersistWindowPosition { get; set; } = true;

    /// <summary>
    /// 窗口左上角的 X 坐标。
    /// </summary>
    public int XPosition { get; set; }

    /// <summary>
    /// 窗口左上角的 Y 坐标。
    /// </summary>
    public int YPosition { get; set; }

    /// <summary>
    /// 窗口是否处于全屏状态。
    /// </summary>
    public bool IsFullScreen { get; set; }

    /// <summary>
    /// 以双精度浮点数表示的窗口宽度，供界面 API 使用。
    /// </summary>
    [JsonIgnore]
    public double WidthAsDouble => Convert.ToDouble(Width);

    /// <summary>
    /// 以双精度浮点数表示的窗口高度，供界面 API 使用。
    /// </summary>
    [JsonIgnore]
    public double HeightAsDouble => Convert.ToDouble(Height);

    /// <summary>
    /// 以 <see cref="Size"/> 形式表示的窗口尺寸。
    /// </summary>
    [JsonIgnore]
    public Size Size => new(WidthAsDouble, HeightAsDouble);
}