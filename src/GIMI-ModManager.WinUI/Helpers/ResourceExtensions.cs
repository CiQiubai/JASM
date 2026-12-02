using Microsoft.Windows.ApplicationModel.Resources;

namespace GIMI_ModManager.WinUI.Helpers;

/// <summary>
/// 本地化资源访问的扩展方法。
/// </summary>
public static class ResourceExtensions
{
    // 复用同一个 ResourceLoader 实例，避免重复创建带来的开销。
    private static readonly ResourceLoader _resourceLoader = new();

    /// <summary>
    /// 根据资源键获取本地化字符串。
    /// </summary>
    /// <param name="resourceKey">资源键（.resw 中的名称）。</param>
    /// <returns>本地化后的字符串。</returns>
    public static string GetLocalized(this string resourceKey) => _resourceLoader.GetString(resourceKey);
}