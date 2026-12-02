using System.Text.Json;
using GIMI_ModManager.Core.GamesService.JsonModels;
using GIMI_ModManager.Core.Helpers;

// 开发辅助工具：读取 characters.json，去除其中的图片与键位数据，输出精简后的 charactersNew.json。

// 从编译输出目录向上查找仓库根目录（即包含 src\GIMI-ModManager.sln 的文件夹）。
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
    // 清空图片与键位，避免把体积大的资源数据写入精简文件。
    c.Image = null;
    c.Keys = null;
    (c.InGameSkins ?? []).ForEach(s => { s.Image = null; });

    // 空集合统一置为 null，保持 JSON 简洁。
    if (c.InGameSkins != null && c.InGameSkins.Count == 0)
    {
        c.InGameSkins = null;
    }
});


File.WriteAllText(jsonNewPath, JsonSerializer.Serialize(characters, Json.Options));