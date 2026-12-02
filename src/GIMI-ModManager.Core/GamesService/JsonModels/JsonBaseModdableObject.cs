namespace GIMI_ModManager.Core.GamesService.JsonModels;

/// <summary>
/// 可修改对象的 JSON 配置基类，定义模组匹配相关的可选字段。
/// </summary>
internal class JsonBaseModdableObject : JsonBaseNameable
{
    /// <summary>
    /// 用于匹配模组文件夹的名称。
    /// </summary>
    public string? ModFilesName { get; set; }

    /// <summary>
    /// 是否为包含多个模组的合集。
    /// </summary>
    public bool? IsMultiMod { get; set; }

    /// <summary>
    /// 图片文件名（相对于对应图片目录）。
    /// </summary>
    public string? Image { get; set; }

    /// <summary>
    /// 所属分类的内部名。
    /// </summary>
    public string? ModCategory { get; set; }
}