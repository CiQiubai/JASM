using System.Text.Json;

namespace GIMI_ModManager.Core.Helpers;

public static class Json
{
    /// <summary>
    /// Shared serializer options. Indented output and case-insensitive reading mirror the previous Newtonsoft.Json defaults.
    /// </summary>
    public static JsonSerializerOptions Options { get; } = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static T? ToObject<T>(string value)
    {
        return JsonSerializer.Deserialize<T>(value, Options);
    }

    public static string Stringify(object value)
    {
        return JsonSerializer.Serialize(value, Options);
    }
}