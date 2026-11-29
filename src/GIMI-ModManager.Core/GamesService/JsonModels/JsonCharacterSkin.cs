using System.Text.Json.Serialization;

namespace GIMI_ModManager.Core.GamesService.JsonModels;

internal class JsonCharacterSkin : JsonBaseNameable
{
    public string? ModFilesName { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Image { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ReleaseDate { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Rarity { get; set; }
}