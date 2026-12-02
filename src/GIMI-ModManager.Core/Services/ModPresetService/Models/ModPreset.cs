using GIMI_ModManager.Core.Services.ModPresetService.JsonModels;

namespace GIMI_ModManager.Core.Services.ModPresetService.Models;

/// <summary>
/// 模组预设：一组模组条目的有序集合，可用于快速启用/禁用成套模组。
/// </summary>
public class ModPreset
{
    private ModPreset(string name, IEnumerable<ModPresetEntry>? mods = null)
    {
        Name = name;
        if (mods != null)
            _mods.AddRange(mods);
    }

    /// <summary>预设是否为只读（内置预设不可修改）。</summary>
    public bool IsReadOnly { get; internal set; }

    /// <summary>预设名称。</summary>
    public string Name { get; internal set; }

    private readonly List<ModPresetEntry> _mods = [];

    /// <summary>预设包含的模组条目（只读视图）。</summary>
    public IReadOnlyList<ModPresetEntry> Mods => _mods;

    /// <summary>预设排序索引。</summary>
    public int Index { get; internal set; }

    /// <summary>预设创建时间。</summary>
    public DateTime Created { get; init; } = DateTime.Now;


    internal void AddMods(IEnumerable<ModPresetEntry> mods)
    {
        _mods.AddRange(mods);
    }

    internal void RemoveMods(IEnumerable<ModPresetEntry> mods)
    {
        foreach (var mod in mods)
            _mods.Remove(mod);
    }


    // 创建新的空预设并设置排序索引。
    internal static ModPreset Create(string name, int index)
    {
        return new ModPreset(name)
        {
            Index = index
        };
    }


    // 从 JSON 模型还原预设对象。
    internal static ModPreset FromJson(string name, JsonModPreset json)
    {
        return new ModPreset(name, json.Mods.Select(ModPresetEntry.FromJson))
        {
            Index = json.Index,
            Created = json.Created,
            IsReadOnly = json.IsReadOnly
        };
    }


    // 序列化为 JSON 持久化模型。
    internal JsonModPreset ToJson()
    {
        return new JsonModPreset
        {
            Index = Index,
            Mods = _mods.Select(x => x.ToJson()).ToList(),
            Created = Created,
            IsReadOnly = IsReadOnly
        };
    }
}