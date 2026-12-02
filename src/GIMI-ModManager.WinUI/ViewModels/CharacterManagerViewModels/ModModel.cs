using GIMI_ModManager.Core.Contracts.Entities;

namespace GIMI_ModManager.WinUI.ViewModels.CharacterManagerViewModels;

/// <summary>
/// 角色管理界面中展示的模组信息模型，包含显示名称与添加日期。
/// </summary>
/// <param name="displayName">模组显示名称。</param>
/// <param name="dateAdded">模组添加日期的文本表示。</param>
public class ModModel(string displayName, string dateAdded)
{
    /// <summary>
    /// 从模组实体创建信息模型。若无法读取到添加日期，则使用 "Unknown" 作为占位文本。
    /// </summary>
    /// <param name="mod">源模组实体。</param>
    /// <returns>对应的模组信息模型。</returns>
    public static ModModel FromMod(ISkinMod mod)
    {
        // 仅当设置可读取且包含添加日期时才显示日期，否则回退为 "Unknown"
        var dateAdded = mod.Settings.TryGetSettings(out var settings) && settings.DateAdded.HasValue ? settings.DateAdded.Value.ToShortDateString() : "Unknown";
        return new ModModel(mod.GetDisplayName(), dateAdded);
    }

    /// <summary>
    /// 获取模组显示名称。
    /// </summary>
    public string DisplayName { get; } = displayName;

    /// <summary>
    /// 获取模组添加日期的文本表示。
    /// </summary>
    public string DateAdded { get; } = dateAdded;
}