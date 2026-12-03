using System.Text.Json.Serialization;

namespace JASM.ModManager.Core.GamesService.JsonModels;

/// <summary>
/// 角色皮肤 JSON 配置模型。
/// </summary>
internal class JsonCharacterSkin : JsonBaseNameable
{
    /// <summary>
    /// 用于匹配模组文件夹的名称。
    /// </summary>
    public string? ModFilesName { get; set; }

    /// <summary>
    /// 图片文件名。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Image { get; set; }

    /// <summary>
    /// 上线日期字符串。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ReleaseDate { get; set; }

    /// <summary>
    /// 稀有度。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Rarity { get; set; }
}