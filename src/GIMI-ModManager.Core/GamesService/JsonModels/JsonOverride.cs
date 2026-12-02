using System.Text.Json.Serialization;

namespace GIMI_ModManager.Core.GamesService.JsonModels;

/// <summary>
/// 语言/显示名覆盖配置，用于在不修改主配置文件的前提下替换显示信息。
/// </summary>
internal class JsonOverride : JsonBaseNameable
{
    /// <summary>
    /// 复数形式的显示名（用于分类）。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DisplayNamePlural { get; set; }

    /// <summary>
    /// 是否禁用该对象。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? IsDisabled { get; set; }

    /// <summary>
    /// 要添加的搜索关键字。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ICollection<string>? Keys { get; set; }

    /// <summary>
    /// 添加新关键字前是否清除已有关键字。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? RemoveExistingKeys { get; set; }

    /// <summary>
    /// 图片文件名。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Image { get; set; }

    /// <summary>
    /// 皮肤显示名的覆盖配置。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ICollection<JsonOverride>? InGameSkins { get; set; }
}