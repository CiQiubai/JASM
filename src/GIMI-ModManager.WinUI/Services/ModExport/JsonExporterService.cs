using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.Entities;
using GIMI_ModManager.Core.Entities.Mods.Contract;
using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.Core.Services.ModPresetService;
using GIMI_ModManager.Core.Services.ModPresetService.Models;
using System.Collections.Concurrent;
using System.Reflection;

namespace GIMI_ModManager.WinUI.Services.ModExport;

/// <summary>JSON 导出服务：将当前模组与预设信息汇总为可导出的 JSON 结构。</summary>
/// <param name="skinManagerService">模组管理服务。</param>
/// <param name="modPresetService">预设管理服务。</param>
public class JsonExporterService(ISkinManagerService skinManagerService, ModPresetService modPresetService)
{
    private readonly ISkinManagerService _skinManagerService = skinManagerService;
    private readonly ModPresetService _modPresetService = modPresetService;


    /// <summary>生成包含全部预设与模组信息的导出对象。</summary>
    /// <returns>导出根对象。</returns>
    public async Task<JsonExportRoot> CreateExportJsonAsync()
    {
        var json = new JsonExportRoot
        {
            Version = "1.0",
            JASMVersion = Assembly.GetExecutingAssembly().GetName().Version?.ToString()
        };

        var presets = _modPresetService.GetPresets();

        var presetJson = new List<JsonExportPresetInfo>();

        foreach (var modPreset in presets)
        {
            presetJson.Add(JsonExportPresetInfo.Create(modPreset));
        }

        await _skinManagerService.RefreshModsAsync().ConfigureAwait(false);

        var allModLists = _skinManagerService.CharacterModLists;

        var allMods = allModLists.SelectMany(x => x.Mods).ToList();

        // 并行读取模组设置；使用并发集合汇总结果
        var jsonModInfoList = new ConcurrentBag<JsonExportModInfo>();

        await Parallel.ForEachAsync(allMods, async (modEntry, token) =>
        {
            var modSettings = await modEntry.Mod.Settings.TryReadSettingsAsync(true, token).ConfigureAwait(false);

            var modInfo = JsonExportModInfo.Create(modEntry.ModList.Character, modEntry, modSettings);
            jsonModInfoList.Add(modInfo);
        }).ConfigureAwait(false);


        json.Presets = presetJson.OrderBy(p => p.Name).ToArray();
        json.Mods = jsonModInfoList.OrderBy(m => m.Id).ToArray();

        return json;
    }
}

/// <summary>JSON 导出文件的根结构。</summary>
public class JsonExportRoot
{
    /// <summary>导出格式版本。</summary>
    public string? Version { get; set; }
    /// <summary>生成导出时的 JASM 版本。</summary>
    public string? JASMVersion { get; set; }
    /// <summary>导出的模组列表。</summary>
    public JsonExportModInfo[] Mods { get; set; } = [];

    /// <summary>导出的预设列表。</summary>
    public JsonExportPresetInfo[] Presets { get; set; } = [];
}

/// <summary>导出文件中的预设信息。</summary>
public class JsonExportPresetInfo
{
    /// <summary>由预设对象创建导出信息。</summary>
    /// <param name="preset">源预设。</param>
    public static JsonExportPresetInfo Create(ModPreset preset)
    {
        return new JsonExportPresetInfo
        {
            Name = preset.Name,
            Created = preset.Created.ToString("O"),
            IsReadOnly = preset.IsReadOnly,
            Index = preset.Index,
            Mods = preset.Mods.Select(JsonExportPresetModInfo.Create).ToArray()
        };
    }

    /// <summary>预设的排序索引。</summary>
    public int Index { get; set; }

    /// <summary>预设是否为只读。</summary>
    public bool IsReadOnly { get; set; }

    /// <summary>预设创建时间（ISO 8601 字符串）。</summary>
    public string? Created { get; set; }

    /// <summary>预设名称。</summary>
    public string? Name { get; set; }

    /// <summary>预设包含的模组条目。</summary>
    public JsonExportPresetModInfo[] Mods { get; set; } = [];
}

/// <summary>导出文件中的预设模组条目信息。</summary>
public class JsonExportPresetModInfo
{
    /// <summary>由预设条目创建导出信息。</summary>
    /// <param name="presetEntry">源预设条目。</param>
    public static JsonExportPresetModInfo Create(ModPresetEntry presetEntry)
    {
        return new JsonExportPresetModInfo
        {
            ModId = presetEntry.ModId,
            FolderPath = presetEntry.FullPath,
            ModUrl = presetEntry.SourceUrl?.ToString(),
            AddedAt = presetEntry.AddedAt?.ToString("O"),
            IsMissing = presetEntry.IsMissing,
            CustomName = presetEntry.CustomName,
            Name = presetEntry.Name
        };
    }

    /// <summary>模组名称。</summary>
    public string? Name { get; set; }

    /// <summary>用户自定义名称。</summary>
    public string? CustomName { get; set; }

    /// <summary>条目对应的模组是否已缺失。</summary>
    public bool IsMissing { get; set; }

    /// <summary>加入预设的时间（ISO 8601 字符串）。</summary>
    public string? AddedAt { get; set; }

    /// <summary>模组来源地址。</summary>
    public string? ModUrl { get; set; }

    /// <summary>模组文件夹路径。</summary>
    public string? FolderPath { get; set; }

    /// <summary>模组标识。</summary>
    public Guid ModId { get; set; }
}

/// <summary>导出文件中的模组信息。</summary>
public class JsonExportModInfo
{
    /// <summary>由模组及其设置创建导出信息。</summary>
    /// <param name="moddableObject">模组所属的可修改对象（角色）。</param>
    /// <param name="mod">角色模组条目。</param>
    /// <param name="modSettings">模组设置，可为空。</param>
    public static JsonExportModInfo Create(IModdableObject moddableObject, CharacterSkinEntry mod, ModSettings? modSettings)
    {
        return new JsonExportModInfo
        {
            Id = mod.Mod.Id,
            CustomName = modSettings?.CustomName,
            FolderPath = mod.Mod.FullPath,
            DateAdded = modSettings?.DateAdded?.ToString("O"),
            Author = modSettings?.Author,
            Description = modSettings?.Description,
            CharacterSkinOverride = modSettings?.CharacterSkinOverride,
            ModUrl = modSettings?.ModUrl?.ToString(),
            ImagePath = modSettings?.ImagePath?.ToString(),
            ModdableObjectInternalName = moddableObject.InternalName,
            ModdableObjectDisplayName = moddableObject.DisplayName,
            ModdableObjectCategory = moddableObject.ModCategory.InternalName
        };
    }

    /// <summary>模组预览图路径。</summary>
    public string? ImagePath { get; set; }

    /// <summary>模组来源地址。</summary>
    public string? ModUrl { get; set; }

    /// <summary>角色皮肤覆盖值。</summary>
    public string? CharacterSkinOverride { get; set; }

    /// <summary>所属分类的内部名称。</summary>
    public string? ModdableObjectCategory { get; set; }

    /// <summary>所属角色的显示名称。</summary>
    public string? ModdableObjectDisplayName { get; set; }

    /// <summary>所属角色的内部名称。</summary>
    public string? ModdableObjectInternalName { get; set; }

    /// <summary>模组描述。</summary>
    public string? Description { get; set; }

    /// <summary>模组作者。</summary>
    public string? Author { get; set; }

    /// <summary>模组添加时间（ISO 8601 字符串）。</summary>
    public string? DateAdded { get; set; }

    /// <summary>模组文件夹路径。</summary>
    public string? FolderPath { get; set; }

    /// <summary>用户自定义名称。</summary>
    public string? CustomName { get; set; }

    /// <summary>模组标识。</summary>
    public Guid Id { get; set; }
}