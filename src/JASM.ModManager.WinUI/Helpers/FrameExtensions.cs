using Microsoft.UI.Xaml.Controls;

namespace JASM.ModManager.WinUI.Helpers;

/// <summary>
/// <see cref="Frame"/> 的扩展方法。
/// </summary>
public static class FrameExtensions
{
    /// <summary>
    /// 通过反射获取当前页面内容对象的 <c>ViewModel</c> 属性值。
    /// </summary>
    /// <param name="frame">承载页面的导航框架。</param>
    /// <returns>页面的 ViewModel；当页面不存在或未定义 <c>ViewModel</c> 属性时返回 <see langword="null"/>。</returns>
    public static object? GetPageViewModel(this Frame frame) =>
        frame?.Content?.GetType().GetProperty("ViewModel")?.GetValue(frame.Content, null);
}