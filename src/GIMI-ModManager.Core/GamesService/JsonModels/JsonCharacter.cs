using System.Text.Json.Serialization;

namespace GIMI_ModManager.Core.GamesService.JsonModels;

/// <summary>
/// 角色 JSON 配置模型，对应 characters.json 中的单个角色条目。
/// </summary>
internal class JsonCharacter : JsonBaseNameable
{
    /// <summary>
    /// 用于搜索匹配的额外关键字。
    /// </summary>
    public string[]? Keys { get; set; }

    /// <summary>
    /// 上线日期字符串，解析失败时会被视为最大值。
    /// </summary>
    public string? ReleaseDate { get; set; }

    /// <summary>
    /// 图片文件名。
    /// </summary>
    public string? Image { get; set; }

    /// <summary>
    /// 稀有度，有效范围为 0 到 10。
    /// </summary>
    public int? Rarity { get; set; }

    /// <summary>
    /// 属性元素的内部名。
    /// </summary>
    public string? Element { get; set; } = string.Empty;

    /// <summary>
    /// 游戏职业的内部名。
    /// </summary>
    public string? Class { get; set; } = string.Empty;

    /// <summary>
    /// 所属地区内部名集合。
    /// </summary>
    public string[]? Region { get; set; } = Array.Empty<string>();

    /// <summary>
    /// 用于匹配模组文件夹的名称。
    /// </summary>
    public string? ModFilesName { get; set; }

    /// <summary>
    /// 是否为多模组合集。
    /// </summary>
    public bool? IsMultiMod { get; set; }

    /// <summary>
    /// 游戏内额外皮肤配置。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonCharacterSkin[]? InGameSkins { get; set; } = Array.Empty<JsonCharacterSkin>();
}