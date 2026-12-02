namespace GIMI_ModManager.Core.Contracts.Entities;

/// <summary>
/// 模组分类的抽象。每个分类在模组根目录下拥有独立的子文件夹。
/// </summary>
public interface ICategory : INameable, IEquatable<ICategory>
{
    /// <summary>
    /// 分类名称的复数形式，用于界面展示。
    /// </summary>
    public string DisplayNamePlural { get; internal set; }

    /// <summary>
    /// 该分类对应的内置分类枚举值。
    /// </summary>
    ModCategory ModCategory { get; init; }

    /// <summary>
    /// 该分类下可模组化对象的运行时类型。
    /// </summary>
    public Type ModdableObjectType { get; }
}

/// <summary>
/// 内置的模组分类枚举。
/// </summary>
public enum ModCategory
{
    Character,
    NPC,
    Object,
    Ui,
    Gliders,
    Weapons,
    Custom
}
