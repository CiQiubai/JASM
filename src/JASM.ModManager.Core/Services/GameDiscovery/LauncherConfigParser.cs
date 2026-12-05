using System.Text.Json;

namespace JASM.ModManager.Core.Services.GameDiscovery;

/// <summary>
/// 解析启动器保存的安装信息文件（HoYoPlay <c>gamedata.dat</c>、Kuro <c>kr_starter_game.json</c>）。
/// 只按属性名提取字符串路径，不依赖文件的具体结构。
/// </summary>
public static class LauncherConfigParser
{
    private const int MaxDepth = 8;

    /// <summary>
    /// 递归提取 JSON 中名称匹配的字符串属性值。
    /// </summary>
    /// <param name="content">JSON 文本。</param>
    /// <param name="propertyNames">可能保存安装路径的属性名（忽略大小写）。</param>
    /// <returns>去重后的路径列表；内容无效时返回空集合。</returns>
    public static IReadOnlyList<string> ExtractInstallPaths(string? content,
        IReadOnlyCollection<string> propertyNames)
    {
        if (string.IsNullOrWhiteSpace(content) || propertyNames.Count == 0)
            return [];

        try
        {
            using var document = JsonDocument.Parse(content);
            var paths = new List<string>();
            Collect(document.RootElement, propertyNames, 0, paths);
            return paths;
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static void Collect(JsonElement element, IReadOnlyCollection<string> propertyNames, int depth,
        List<string> paths)
    {
        if (depth > MaxDepth)
            return;

        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    if (property.Value.ValueKind != JsonValueKind.String)
                    {
                        Collect(property.Value, propertyNames, depth + 1, paths);
                        continue;
                    }

                    if (!propertyNames.Contains(property.Name, StringComparer.OrdinalIgnoreCase))
                        continue;

                    var value = property.Value.GetString()?.Trim();

                    if (!string.IsNullOrEmpty(value) &&
                        !paths.Contains(value, StringComparer.OrdinalIgnoreCase))
                        paths.Add(value);
                }

                break;

            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                    Collect(item, propertyNames, depth + 1, paths);

                break;
        }
    }
}