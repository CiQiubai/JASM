using System.Text.Json;
using GIMI_ModManager.Core.GamesService.JsonModels;
using GIMI_ModManager.Core.Helpers;

// Walk up from the build output folder to the repository root (the folder containing src\GIMI-ModManager.sln).
var toolDir = new DirectoryInfo(AppContext.BaseDirectory);

while (toolDir is not null && !File.Exists(Path.Combine(toolDir.FullName, "src", "GIMI-ModManager.sln")))
{
    toolDir = toolDir.Parent;
}

if (toolDir is null)
{
    Console.WriteLine("Could not locate the repository root (src\\GIMI-ModManager.sln).");
    return;
}

Console.WriteLine(toolDir.FullName);

var jsonPath = Path.Combine(toolDir.FullName, "characters.json");
var jsonNewPath = Path.Combine(toolDir.FullName, "charactersNew.json");


var json = File.ReadAllText(jsonPath);

var characters = JsonSerializer.Deserialize<List<JsonOverride>>(json, Json.Options);


characters!.ForEach(c =>
{
    c.Image = null;
    c.Keys = null;
    (c.InGameSkins ?? []).ForEach(s => { s.Image = null; });

    if (c.InGameSkins != null && c.InGameSkins.Count == 0)
    {
        c.InGameSkins = null;
    }
});


File.WriteAllText(jsonNewPath, JsonSerializer.Serialize(characters, Json.Options));