namespace JASM.ModManager.WinUI.Behaviors;

/// <summary>
/// 页面标题栏在 <c>NavigationView</c> 中的显示方式。
/// </summary>
public enum NavigationViewHeaderMode
{
    /// <summary>始终显示标题栏。</summary>
    Always,
    /// <summary>从不显示标题栏。</summary>
    Never,
    /// <summary>保留标题内容，但不强制常驻显示（<c>AlwaysShowHeader</c> 为 <see langword="false"/>）。</summary>
    Minimal
}