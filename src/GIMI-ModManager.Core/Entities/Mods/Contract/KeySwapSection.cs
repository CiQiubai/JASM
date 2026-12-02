using GIMI_ModManager.Core.Entities.Mods.FileModels;

namespace GIMI_ModManager.Core.Entities.Mods.Contract;

/// <summary>
/// 一个按键切换节对外暴露的配置数据。
/// </summary>
public record KeySwapSection
{
    /// <summary>
    /// 节名，默认 <c>Unknown</c>。
    /// </summary>
    public string SectionName { get; init; } = "Unknown";

    /// <summary>
    /// 前进切换热键。
    /// </summary>
    public string? ForwardKey { get; init; }

    /// <summary>
    /// 后退切换热键。
    /// </summary>
    public string? BackwardKey { get; init; }

    /// <summary>
    /// 变体数量（由 <c>$swapvar</c> 值的个数推导）。
    /// </summary>
    public int? Variants { get; init; }

    /// <summary>
    /// 切换类型，默认 <c>Unknown</c>。
    /// </summary>
    public string Type { get; init; } = "Unknown";


    // 将 ini 解析得到的内部模型转换为对外契约模型。
    internal static KeySwapSection FromIniKeySwapSection(IniKeySwapSection iniKeySwapSection)
    {
        return new KeySwapSection
        {
            SectionName = iniKeySwapSection.SectionKey,
            ForwardKey = iniKeySwapSection.ForwardHotkey,
            BackwardKey = iniKeySwapSection.BackwardHotkey,
            Variants = iniKeySwapSection.SwapVar?.Length,
            Type = iniKeySwapSection.Type ?? "Unknown"
        };
    }
}