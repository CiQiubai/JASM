using GIMI_ModManager.Core.GamesService;

namespace GIMI_ModManager.WinUI.Models.Settings;

/// <summary>
/// 角色总览页的持久化设置，按类别分别保存。
/// </summary>
public class CharacterOverviewSettings
{
    /// <summary>
    /// 根据类别生成该类别对应的设置键。
    /// </summary>
    /// <param name="category">角色类别。</param>
    /// <returns>形如 <c>CharacterOverviewOptions_{内部名称}</c> 的设置键。</returns>
    public static string GetKey(ICategory category) => $"CharacterOverviewOptions_{category.InternalName.Id}";

    /// <summary>
    /// 被固定（置顶）的角色内部名称。
    /// </summary>
    public string[] PinedCharacters { get; set; } = Array.Empty<string>();

    /// <summary>
    /// 被隐藏的角色内部名称。
    /// </summary>
    public string[] HiddenCharacters { get; set; } = Array.Empty<string>();

    /// <summary>
    /// 是否只显示含有模组的角色。
    /// </summary>
    public bool ShowOnlyCharactersWithMods { get; set; } = false;

    /// <summary>
    /// 是否只显示含有已启用模组的角色。
    /// </summary>
    public bool ShowOnlyCharactersWithEnabledMods { get; set; } = false;

    /// <summary>
    /// 是否按降序排序。
    /// </summary>
    public bool SortByDescending { get; set; } = false;

    /// <summary>
    /// 上次使用的排序方式。
    /// </summary>
    public string? SortingMethod { get; set; }

    /// <summary>
    /// 是否只显示带有通知的模组。
    /// </summary>
    public bool ShowOnlyModsWithNotifications { get; set; }
}