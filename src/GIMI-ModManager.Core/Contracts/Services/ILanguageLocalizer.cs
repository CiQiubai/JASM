using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace GIMI_ModManager.Core.Contracts.Services;

/// <summary>
/// 多语言本地化服务，负责加载语言资源并提供按 UID 取文本的能力。
/// </summary>
public interface ILanguageLocalizer
{
    /// <summary>
    /// 当前语言发生变化时触发。
    /// </summary>
    public event EventHandler? LanguageChanged;

    /// <summary>
    /// 初始化本地化服务并加载可用语言。
    /// </summary>
    public Task InitializeAsync();

    /// <summary>
    /// 当前使用的语言。
    /// </summary>
    public ILanguage CurrentLanguage { get; }

    /// <summary>
    /// 当资源在 <see cref="CurrentLanguage"/> 中缺失时使用的回退语言。
    /// </summary>
    public ILanguage FallbackLanguage { get; }

    /// <summary>
    /// 所有可用语言。
    /// </summary>
    public IReadOnlyList<ILanguage> AvailableLanguages { get; }

    /// <summary>
    /// 切换当前语言。
    /// </summary>
    /// <param name="language">目标语言。</param>
    public Task SetLanguageAsync(ILanguage language);

    /// <summary>
    /// 按语言代码切换当前语言。
    /// </summary>
    /// <param name="languageCode">语言代码，如 <c>zh-cn</c>。</param>
    public Task SetLanguageAsync(string languageCode);

    /// <summary>
    /// 获取指定 UID 的本地化文本；资源缺失时返回 UID 本身。
    /// </summary>
    /// <param name="uid">资源唯一标识。</param>
    public string GetLocalizedString(string uid);

    /// <summary>
    /// 获取指定 UID 的本地化文本，资源缺失时返回给定的默认值。
    /// </summary>
    /// <param name="uid">资源唯一标识。</param>
    /// <param name="defaultValue">资源缺失时的回退值。</param>
    /// <param name="useUidAsDefaultValue">为 <c>true</c> 时以 UID 作为回退值。</param>
    /// <returns>本地化文本；当传入的默认值为 <c>null</c> 且无可用回退时返回 <c>null</c>。</returns>
    [return: NotNullIfNotNull(nameof(defaultValue))]
    public string? GetLocalizedStringOrDefault(string uid, string? defaultValue = null,
        bool? useUidAsDefaultValue = null);
}

/// <summary>
/// 表示一种可用语言。
/// </summary>
public interface ILanguage : IEquatable<ILanguage>, IEquatable<CultureInfo>
{
    /// <summary>
    /// 语言代码，如 <c>zh-cn</c>。
    /// </summary>
    public string LanguageCode { get; }

    /// <summary>
    /// 语言的本地化显示名称。
    /// </summary>
    public string LanguageName { get; }
}

/// <summary>
/// <see cref="ILanguage"/> 的默认实现，根据语言代码解析本地化名称。
/// </summary>
public class Language : ILanguage
{
    /// <summary>
    /// 语言代码（小写）。
    /// </summary>
    public string LanguageCode { get; }

    /// <summary>
    /// 语言的本地化显示名称；无法识别时退化为语言代码。
    /// </summary>
    public string LanguageName { get; }

    /// <summary>
    /// 根据语言代码创建语言实例。
    /// </summary>
    /// <param name="languageCode">语言代码，大小写不敏感。</param>
    public Language(string languageCode)
    {
        LanguageCode = languageCode.Trim().ToLower();
        try
        {
            LanguageName = CultureInfo.GetCultureInfo(LanguageCode).NativeName;
        }
        catch (CultureNotFoundException)
        {
            // 未知语言代码：直接以代码作为显示名称，避免构造失败。
            LanguageName = LanguageCode;
        }
    }

    /// <summary>
    /// 按语言代码比较两个语言是否相同（不区分大小写）。
    /// </summary>
    public bool Equals(ILanguage? other)
    {
        return other != null && LanguageCode.Equals(other.LanguageCode, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 按文化名称比较语言与文化信息是否相同（不区分大小写）。
    /// </summary>
    public bool Equals(CultureInfo? other)
    {
        return other != null && LanguageCode.Equals(other.Name, StringComparison.OrdinalIgnoreCase);
    }

    public override bool Equals(object? obj)
    {
        if (ReferenceEquals(null, obj))
            return false;
        if (ReferenceEquals(this, obj))
            return true;

        return obj is ILanguage other && Equals(other) ||
               obj is CultureInfo otherCultureInfo && Equals(otherCultureInfo);
    }

    public override int GetHashCode()
    {
        return LanguageCode.GetHashCode();
    }

    public override string ToString()
    {
        return $"{LanguageName} ({LanguageCode})";
    }
}