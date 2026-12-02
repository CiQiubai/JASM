namespace GIMI_ModManager.Core.Services.GameBanana.Models;

/// <summary>
/// GameBanana 模组文件 Id。
/// 示例：https://gamebanana.com/dl/&lt;modFileId&gt;
/// </summary>
public record GbModFileId
{
    /// <summary>文件 Id 字符串。</summary>
    public string ModFileId { get; }

    /// <summary>
    /// 使用字符串 Id 构造。
    /// </summary>
    /// <param name="modFileId">文件 Id 字符串。</param>
    public GbModFileId(string modFileId)
    {
        ModFileId = modFileId;
    }

    /// <summary>
    /// 使用整数 Id 构造。
    /// </summary>
    /// <param name="modFileId">文件 Id。</param>
    public GbModFileId(int modFileId)
    {
        ModFileId = modFileId.ToString();
    }

    /// <summary>返回文件 Id 字符串。</summary>
    public override string ToString() => ModFileId;

    /// <summary>隐式转换为字符串。</summary>
    public static implicit operator string(GbModFileId modFileId) => modFileId.ToString();
}