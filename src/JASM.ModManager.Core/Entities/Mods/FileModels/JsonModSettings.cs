using System.Text.Json.Serialization;

namespace JASM.ModManager.Core.Entities.Mods.FileModels;

/// <summary>
/// 模组设置文件的 JSON 持久化模型。空值属性不会被写出，以保持配置文件精简。
/// </summary>
internal class JsonModSettings
{
    /// <summary>
    /// 模组 ID 的字符串形式。
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// 用户自定义的模组名称。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CustomName { get; set; }

    /// <summary>
    /// 模组作者。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Author { get; set; }

    /// <summary>
    /// 模组版本。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Version { get; set; }

    /// <summary>
    /// 模组来源页面链接。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ModUrl { get; set; }

    /// <summary>
    /// 模组预览图的相对路径。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ImagePath { get; set; }

    /// <summary>
    /// 合并后的 ini 相对路径；空字符串表示用户已关闭按键交换。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? MergedIniPath { get; set; }

    /// <summary>
    /// 手动指定的角色/皮肤覆盖值。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CharacterSkinOverride { get; set; }

    /// <summary>
    /// 模组描述。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Description { get; set; }

    /// <summary>
    /// 模组加入时间。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DateAdded { get; set; }

    /// <summary>
    /// 上次检查更新的时间。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LastChecked { get; set; }

    /// <summary>
    /// 任意键值对偏好设置。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, string>? Preferences { get; set; }
}