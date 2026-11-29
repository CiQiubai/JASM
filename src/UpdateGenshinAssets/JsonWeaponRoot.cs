using System.Text.Json.Serialization;

namespace UpdateGenshinAssets;

public class Datum
{
    [JsonPropertyName("object_type")]
    public string ObjectType { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; }

    [JsonPropertyName("type")]
    public string Type { get; set; }

    [JsonPropertyName("rarity")]
    public int Rarity { get; set; }

    [JsonPropertyName("thumbnail")]
    public string Thumbnail { get; set; }

    [JsonPropertyName("link")]
    public string Link { get; set; }
}

public class JsonWeaponRoot
{
    [JsonPropertyName("version")]
    public string Version { get; set; }

    [JsonPropertyName("data")]
    public List<Datum> Data { get; set; }
}