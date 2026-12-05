using System.Text.RegularExpressions;

namespace JASM.ModManager.Core.Services.GameDiscovery;

/// <summary>
/// 解析 Steam 的 <c>libraryfolders.vdf</c>，提取所有库目录。
/// </summary>
public static partial class SteamLibraryVdfParser
{
    /// <summary>
    /// 从 VDF 文本中提取 <c>"path"</c> 值。
    /// </summary>
    /// <param name="content">VDF 文本。</param>
    /// <returns>库目录列表；无匹配时返回空集合。</returns>
    public static IReadOnlyList<string> ParseLibraryPaths(string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
            return [];

        var paths = new List<string>();

        foreach (Match match in PathEntryRegex().Matches(content))
        {
            var value = match.Groups["value"].Value.Replace("\\\\", "\\").Trim();

            if (value.Length == 0)
                continue;

            if (!paths.Contains(value, StringComparer.OrdinalIgnoreCase))
                paths.Add(value);
        }

        return paths;
    }

    [GeneratedRegex("\"path\"\\s+\"(?<value>(?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase)]
    private static partial Regex PathEntryRegex();
}