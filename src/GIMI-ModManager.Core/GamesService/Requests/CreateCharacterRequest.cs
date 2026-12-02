using GIMI_ModManager.Core.GamesService.Models;

namespace GIMI_ModManager.Core.GamesService.Requests;

/// <summary>
/// 创建自定义角色的请求参数。
/// </summary>
public class CreateCharacterRequest
{
    /// <summary>
    /// 新角色的唯一内部名，不能与现有对象重复。
    /// </summary>
    public required InternalName InternalName { get; set; }

    /// <summary>
    /// 用户可见的显示名。
    /// </summary>
    public required string DisplayName { get; set; }

    /// <summary>
    /// 用于搜索匹配的额外关键字。
    /// </summary>
    public string[]? Keys { get; set; }

    /// <summary>
    /// 角色上线日期。
    /// </summary>
    public DateTime? ReleaseDate { get; set; }

    /// <summary>
    /// 角色图片；创建新角色时会被复制到自定义图片目录。
    /// </summary>
    public Uri? Image { get; set; }

    /// <summary>
    /// 角色稀有度。
    /// </summary>
    public required int Rarity { get; set; }

    /// <summary>
    /// 属性元素的内部名。
    /// </summary>
    public string? Element { get; set; }

    /// <summary>
    /// 游戏职业的内部名。
    /// </summary>
    public string? Class { get; set; }

    /// <summary>
    /// 所属地区内部名集合。
    /// </summary>
    public string[]? Region { get; set; }

    /// <summary>
    /// 用于匹配模组文件夹的名称。
    /// </summary>
    public string? ModFilesName { get; set; }

    /// <summary>
    /// 是否为多模组合集。
    /// </summary>
    public bool IsMultiMod { get; set; }
}