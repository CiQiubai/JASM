// 用于生成原神 Mod 所需的武器资源文件。
// 数据来源：https://github.com/tokafew420/genshin-impact-tools


using System.Text.Json;
using GIMI_ModManager.Core.GamesService.JsonModels;
using UpdateGenshinAssets;

var client = new HttpClient();

// 明确标识请求来源，并按 JSON 格式请求数据。
client.DefaultRequestHeaders.Add("User-Agent", "JASM-Just_Another_Skin_Manager");
client.DefaultRequestHeaders.Add("Accept", "application/json");

var response = await client.GetAsync("https://raw.githubusercontent.com/tokafew420/genshin-impact-tools/main/data/weapons.json");

var content = await response.Content.ReadAsStringAsync();

var root = JsonSerializer.Deserialize<JsonWeaponRoot>(content);


var weaponsJson = new List<JsonWeapon>();

// 将上游字段映射为 JASM 使用的武器模型；Mod 相关字段留空。
foreach (var jsonWeaponRoot in root!.Data)
{
    var jsonWeapon = new JsonWeapon()
    {
        DisplayName = jsonWeaponRoot.Name,
        InternalName = jsonWeaponRoot.Name,
        Rarity = jsonWeaponRoot.Rarity,
        Image = jsonWeaponRoot.Thumbnail,
        ModFilesName = "",
        IsMultiMod = false,
        Type = jsonWeaponRoot.Type
    };
    weaponsJson.Add(jsonWeapon);
}

// 以缩进格式写入当前工作目录下的 weapons.json。
var json = JsonSerializer.Serialize(weaponsJson, new JsonSerializerOptions()
{
    WriteIndented = true
});

await File.WriteAllTextAsync("weapons.json", json);