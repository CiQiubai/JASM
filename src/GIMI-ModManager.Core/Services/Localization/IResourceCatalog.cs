namespace GIMI_ModManager.Core.Services.Localization;

/// <summary>
/// 对 <c>Strings/</c> 目录下松散资源文件的只读视图。XAML 本地化器用它应用属于某个 Uid 的所有条目，
/// 而 <see cref="ReswStringLocalizerFactory"/> 使用同一快照响应 <c>IStringLocalizer</c> 查询。
/// </summary>
public interface IResourceCatalog
{
    /// <summary>当当前 UI 区域性没有资源时使用的默认语言。</summary>
    string DefaultLanguage { get; }

    /// <summary>
    /// 从磁盘发现的语言代码（小写），且始终包含 <see cref="DefaultLanguage"/>。
    /// </summary>
    IReadOnlyList<string> AvailableLanguages { get; }

    /// <summary>
    /// 获取当前 UI 区域性下为 <paramref name="uid"/> 注册的条目。与 <c>IStringLocalizer</c> 不同，
    /// 这里不会回退到 <see cref="DefaultLanguage"/>：缺失的键会保留 XAML 中的字面值。
    /// </summary>
    IReadOnlyList<LocalizedResourceItem> GetItems(string uid);

    /// <summary>重新读取所有资源文件并原子地替换缓存快照。</summary>
    void Reload();
}
