using System.Text.Json.Serialization;

namespace GIMI_ModManager.Core.GamesService.JsonModels;

/// <summary>
/// 可命名对象的 JSON 配置基类，包含内部名与显示名。
/// </summary>
internal class JsonBaseNameable
{
    /// <summary>
    /// 对象的唯一内部名，用于标识与模组匹配。
    /// </summary>
    public string? InternalName { get; set; }

    /// <summary>
    /// 用户可见的显示名；为 <c>null</c> 时序列化会忽略该属性。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DisplayName { get; set; }
}