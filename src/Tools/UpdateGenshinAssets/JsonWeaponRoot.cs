using System.Text.Json.Serialization;

namespace UpdateGenshinAssets;

/// <summary>
/// 上游武器数据中的单条记录。
/// </summary>
public class Datum
{
    [JsonPropertyName("object_type")]
    public string ObjectType { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("rarity")]
    public int Rarity { get; set; }

    [JsonPropertyName("thumbnail")]
    public string Thumbnail { get; set; } = string.Empty;

    [JsonPropertyName("link")]
    public string Link { get; set; } = string.Empty;
}

/// <summary>
/// 上游武器数据 JSON 的根对象，包含数据版本与武器列表。
/// </summary>
public class JsonWeaponRoot
{
    [JsonPropertyName("version")]
    public string Version { get; set; } = string.Empty;

    [JsonPropertyName("data")]
    public List<Datum> Data { get; set; } = [];
}