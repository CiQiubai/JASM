using System.Text.Json;

namespace JASM.ModManager.Core.Services.GameDiscovery;

/// <summary>
/// 解析 Epic Games Launcher 的清单文件（<c>.item</c>）。
/// </summary>
public static class EpicManifestParser
{
    /// <summary>
    /// 解析清单文本。
    /// </summary>
    /// <param name="content">清单 JSON 文本。</param>
    /// <returns>清单条目；内容无效时返回 <c>null</c>。</returns>
    public static EpicManifestEntry? Parse(string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
            return null;

        try
        {
            using var document = JsonDocument.Parse(content);
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
                return null;

            var installLocation = ReadString(root, "InstallLocation");
            var displayName = ReadString(root, "DisplayName");

            if (string.IsNullOrWhiteSpace(installLocation))
                return null;

            return new EpicManifestEntry(displayName, installLocation);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? ReadString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;
}

/// <summary>
/// Epic 清单中的安装位置与显示名。
/// </summary>
/// <param name="DisplayName">显示名。</param>
/// <param name="InstallLocation">安装目录。</param>
public sealed record EpicManifestEntry(string? DisplayName, string? InstallLocation);