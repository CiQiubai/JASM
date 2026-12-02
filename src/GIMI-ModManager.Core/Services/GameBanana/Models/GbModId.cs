namespace GIMI_ModManager.Core.Services.GameBanana.Models;

/// <summary>
/// GameBanana 模组 Id。
/// 示例：https://gamebanana.com/apiv11/Mod/&lt;modId&gt;/ProfilePage
/// </summary>
public record GbModId
{
    /// <summary>模组 Id 字符串。</summary>
    public string ModId { get; }

    /// <summary>
    /// 使用字符串 Id 构造。
    /// </summary>
    /// <param name="modId">模组 Id 字符串。</param>
    public GbModId(string modId)
    {
        ModId = modId;
    }

    /// <summary>
    /// 使用整数 Id 构造。
    /// </summary>
    /// <param name="modId">模组 Id。</param>
    public GbModId(int modId)
    {
        ModId = modId.ToString();
    }

    /// <summary>返回模组 Id 字符串。</summary>
    public override string ToString() => ModId;

    /// <summary>隐式转换为字符串。</summary>
    public static implicit operator string(GbModId modId) => modId.ToString();
}