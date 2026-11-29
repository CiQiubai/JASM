using System.Text.Json.Serialization;

namespace GIMI_ModManager.Core.GamesService.JsonModels;

internal class JsonBaseNameable
{
    public string? InternalName { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DisplayName { get; set; }
}