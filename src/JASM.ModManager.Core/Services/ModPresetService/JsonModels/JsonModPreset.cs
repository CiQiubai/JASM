namespace JASM.ModManager.Core.Services.ModPresetService.JsonModels;

/// <summary>
/// 模组预设的 JSON 持久化模型。
/// </summary>
internal class JsonModPreset
{
    /// <summary>预设是否为只读（内置预设不允许修改）。</summary>
    public bool IsReadOnly { get; set; }

    /// <summary>预设创建时间，默认取当前时间。</summary>
    public DateTime Created { get; set; } = DateTime.Now;

    /// <summary>预设排序索引。</summary>
    public int Index { get; set; }

    /// <summary>预设包含的模组条目。</summary>
    public List<JsonModPresetEntry> Mods { get; set; } = new();
}