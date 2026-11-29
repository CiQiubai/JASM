using System.Reflection;
using System.Text.Json;
using GIMI_ModManager.Core.GamesService.JsonModels;
using GIMI_ModManager.Core.Helpers;

var toolDir = new DirectoryInfo(Assembly.GetEntryAssembly()!.Location + @"..\..\..\..\..\..\");

Console.WriteLine(toolDir.FullName);

var jsonPath = $"{toolDir.FullName}\\characters.json";
var jsonNewPath = $"{toolDir.FullName}\\charactersNew.json";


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