using JASM.ModManager.Core.Services.GameBanana.Models;
using System.Diagnostics.CodeAnalysis;

namespace JASM.ModManager.Core.Services.GameBanana;

/// <summary>
/// GameBanana URL 解析辅助工具。
/// </summary>
public static class GameBananaUrlHelper
{
    /// <summary>
    /// 尝试从 GameBanana 链接中解析出模组 Id。
    /// </summary>
    /// <param name="url">待解析的 URL。</param>
    /// <param name="modId">解析成功时输出模组 Id，否则为 <c>null</c>。</param>
    /// <returns>成功解析时返回 <c>true</c>。</returns>
    public static bool TryGetModIdFromUrl(Uri url, [NotNullWhen(true)] out GbModId? modId)
    {
        modId = null;

        // 仅接受 gamebanana.com 的 https 链接。
        if (url.Host != "gamebanana.com" || url.Scheme != Uri.UriSchemeHttps)
            return false;


        var segments = url.Segments;

        if (segments.Length < 2)
            return false;

        // 取路径最后一段作为模组 Id。
        modId = new GbModId(segments.Last());

        // 最后一段若仍包含斜杠，说明链接缺少有效 Id。
        if (modId.ModId.Contains('/'))
            return false;

        return true;
    }

}