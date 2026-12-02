using GIMI_ModManager.Core.Entities.Mods.FileModels;

namespace GIMI_ModManager.Core.Entities.Mods;

/// <summary>
/// 解析 3DMigoto ini 文件的辅助方法集合，主要处理键值对与节（section）的识别。
/// </summary>
public static class IniConfigHelpers
{
    /// <summary>
    /// 解析一个按键切换节内的键值行。
    /// 遇到下一个节或行数用尽时停止；若节内没有定义前进/后退热键，则返回 <c>null</c>。
    /// </summary>
    /// <param name="fileLines">属于该节的行（不含节头本身）。</param>
    /// <param name="sectionLine">节头文本，如 <c>[KeySwap]</c>。</param>
    public static IniKeySwapSection? ParseKeySwap(ICollection<string> fileLines, string sectionLine)
    {
        var skinModKeySwap = new IniKeySwapSection
        {
            SectionKey = sectionLine.Trim()
        };

        foreach (var line in fileLines)
        {
            if (IsIniKey(line, IniKeySwapSection.ForwardIniKey))
                skinModKeySwap.ForwardHotkey = GetIniValue(line);

            else if (IsIniKey(line, IniKeySwapSection.BackwardIniKey))
                skinModKeySwap.BackwardHotkey = GetIniValue(line);

            else if (IsIniKey(line, IniKeySwapSection.TypeIniKey))
                skinModKeySwap.Type = GetIniValue(line);

            else if (IsIniKey(line, IniKeySwapSection.SwapVarIniKey))
                skinModKeySwap.SwapVar = GetIniValue(line)?.Split(',');

            else if (IsSection(line))
                break;
        }

        var result = skinModKeySwap.AnyValues() ? skinModKeySwap : null;
        return result;
    }

    /// <summary>
    /// 从 <c>key = value</c> 形式的行中取出值部分；注释行或格式不符时返回 <c>null</c>。
    /// </summary>
    public static string? GetIniValue(string line)
    {
        if (IsComment(line))
            return null;

        var split = line.Split('=');

        if (split.Length <= 2)
            return split.Length != 2 ? null : split[1].Trim();


        // 值中可能包含 '='，因此将第一个 '=' 之后的所有片段重新拼接。
        split[1] = string.Join("", split.Skip(1));
        return split[1].Trim();
    }

    /// <summary>
    /// 从 <c>key = value</c> 形式的行中取出键部分；注释行或无法识别时返回 <c>null</c> 或首个片段。
    /// </summary>
    public static string? GetIniKey(string line)
    {
        if (IsComment(line))
            return null;

        var split = line.Split('=');
        return split.Length != 2 ? split.FirstOrDefault()?.Trim() : split[0].Trim();
    }

    /// <summary>
    /// 判断该行是否为 ini 注释（以分号开头）。
    /// </summary>
    public static bool IsComment(string line) => line.Trim().StartsWith(";");

    /// <summary>
    /// 判断该行是否为节头（形如 <c>[Section]</c>）。
    /// 指定 <paramref name="sectionKey"/> 时，仅匹配该节（允许带或不带方括号）。
    /// </summary>
    public static bool IsSection(string line, string? sectionKey = null)
    {
        line = line.Trim();
        if (sectionKey is null && line.StartsWith("[") && line.EndsWith("]"))
            return true;

        if (sectionKey is not null && line.Equals($"[{sectionKey}]", StringComparison.CurrentCultureIgnoreCase))
            return true;

        if (sectionKey is not null && (sectionKey.StartsWith("[") && sectionKey.EndsWith("]")) &&
            line.Equals(sectionKey, StringComparison.CurrentCultureIgnoreCase))
            return true;

        return false;
    }

    /// <summary>
    /// 判断该行是否以指定键开头（不区分大小写）。
    /// </summary>
    public static bool IsIniKey(string line, string key) =>
        line.Trim().StartsWith(key, StringComparison.CurrentCultureIgnoreCase);

    /// <summary>
    /// 将键值格式化为 ini 行；值为 <c>null</c> 时返回 <c>null</c>。
    /// </summary>
    public static string? FormatIniKey(string key, string? value) =>
        value is not null ? $"{key} = {value}" : null;
}
