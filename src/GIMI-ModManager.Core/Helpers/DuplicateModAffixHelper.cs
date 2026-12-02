using System.Text.RegularExpressions;

namespace GIMI_ModManager.Core.Helpers;

/// <summary>
/// 处理重名模组文件夹的序号后缀。
/// </summary>
public static partial class DuplicateModAffixHelper
{
    [GeneratedRegex(@"__\d+$", RegexOptions.IgnoreCase)]
    private static partial Regex DuplicateModAffix();

    /// <summary>
    /// 为名称追加重复序号：若末尾已有 <c>__数字</c> 后缀则将其加一，否则追加 <c>__1</c>。
    /// </summary>
    /// <param name="name">可能已带数字后缀的名称。</param>
    /// <returns>带有递增序号的新名称。</returns>
    public static string AppendNumberAffix(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        if (DuplicateModAffix().IsMatch(name))
        {
            // 正则已匹配，但后续拆分/解析失败时统一回退到追加 "__1"。
            var strings = name.Split("__");
            if (strings.Length < 2)
                goto end;

            if (!int.TryParse(strings.Last(), out var number))
                goto end;

            number++;
            name = string.Join("__", strings[..^1]) + "__" + number;
            return name;
        }

        end:
        return name + "__1";
    }
}