namespace GIMI_ModManager.Core.Entities.Mods.FileModels;

/// <summary>
/// 从 ini 文件解析出的按键切换节，键值以字典形式保存。
/// </summary>
public class IniKeySwapSection
{
    /// <summary>
    /// 节内所有键值对（键名 → 原始值）。
    /// </summary>
    public Dictionary<string, string> IniKeyValues { get; } = new();

    /// <summary>
    /// 默认的按键切换节名。
    /// </summary>
    public const string KeySwapIniSection = "KeySwap";

    /// <summary>
    /// 当前节的名称。
    /// </summary>
    public string SectionKey { get; set; } = KeySwapIniSection;

    /// <summary>
    /// 前进热键对应的 ini 键名。
    /// </summary>
    public const string ForwardIniKey = "key";

    /// <summary>
    /// 前进切换热键；键不存在时为 <c>null</c>。
    /// </summary>
    public string? ForwardHotkey
    {
        get => IniKeyValues.TryGetValue(ForwardIniKey, out var value) ? value : null;
        set => IniKeyValues[ForwardIniKey] = value ?? string.Empty;
    }

    /// <summary>
    /// 后退热键对应的 ini 键名。
    /// </summary>
    public const string BackwardIniKey = "back";

    /// <summary>
    /// 后退切换热键；键不存在时为 <c>null</c>。
    /// </summary>
    public string? BackwardHotkey
    {
        get => IniKeyValues.TryGetValue(BackwardIniKey, out var value) ? value : null;
        set => IniKeyValues[BackwardIniKey] = value ?? string.Empty;
    }

    /// <summary>
    /// 切换类型对应的 ini 键名。
    /// </summary>
    public const string TypeIniKey = "type";

    /// <summary>
    /// 切换类型；键不存在时为 <c>null</c>。
    /// </summary>
    public string? Type
    {
        get => IniKeyValues.TryGetValue(TypeIniKey, out var value) ? value : null;
        set => IniKeyValues[TypeIniKey] = value ?? string.Empty;
    }

    /// <summary>
    /// 变体变量列表对应的 ini 键名。
    /// </summary>
    public const string SwapVarIniKey = "$swapvar";

    /// <summary>
    /// <c>$swapvar</c> 定义的变体列表。
    /// </summary>
    public string[]? SwapVar { get; set; }

    /// <summary>
    /// 节内是否至少定义了前进或后退热键。
    /// </summary>
    public bool AnyValues()
    {
        return ForwardHotkey is not null || BackwardHotkey is not null;
    }
}