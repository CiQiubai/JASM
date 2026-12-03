using System.Globalization;

namespace JASM.ModManager.Core.Contracts.Services;

/// <summary>
/// <see cref="ILanguageLocalizer"/> 的格式化扩展：带占位符的 UI 文案无法用纯字符串表达，
/// 因此资源中以 <c>{0}</c> 形式保存模板，再在调用处套用参数。
/// </summary>
public static class LanguageLocalizerExtensions
{
    /// <summary>
    /// 获取指定 UID 的本地化模板并套用格式化参数；资源缺失时使用英文默认模板。
    /// </summary>
    /// <param name="localizer">本地化服务。</param>
    /// <param name="uid">资源唯一标识。</param>
    /// <param name="defaultValue">资源缺失时的英文回退模板。</param>
    /// <param name="args">模板参数，对应模板中的 <c>{0}</c>、<c>{1}</c> 等占位符。</param>
    /// <returns>格式化后的文本。</returns>
    public static string GetFormattedStringOrDefault(this ILanguageLocalizer localizer, string uid,
        string defaultValue, params object?[] args)
    {
        var template = localizer.GetLocalizedStringOrDefault(uid, defaultValue) ?? defaultValue;

        return args.Length == 0 ? template : string.Format(CultureInfo.CurrentCulture, template, args);
    }
}
