using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.Core.Helpers;

namespace GIMI_ModManager.Core.GamesService.Models;

/// <summary>
/// 可修改对象的分类，描述一组对象的显示名与对应的模型类型。
/// </summary>
public class Category : ICategory
{
    /// <summary>
    /// 单数形式的显示名。
    /// </summary>
    public string DisplayName { get; set; }

    /// <summary>
    /// 复数形式的显示名。
    /// </summary>
    public string DisplayNamePlural { get; set; }

    /// <summary>
    /// 分类的唯一内部名。
    /// </summary>
    public InternalName InternalName { get; init; }

    /// <summary>
    /// 对应的模组类别枚举。
    /// </summary>
    public ModCategory ModCategory { get; init; }

    /// <summary>
    /// 分类中对象实现的接口类型。
    /// </summary>
    public Type ModdableObjectType { get; }


    private Category(InternalName internalName, ModCategory modCategory, string displayName, string displayNamePlural,
        Type moddableObjectType)
    {
        ModCategory = modCategory;
        DisplayName = displayName;
        DisplayNamePlural = displayNamePlural;
        ModdableObjectType = moddableObjectType;
        InternalName = internalName;
    }


    /// <summary>
    /// 按内部名判断两个分类是否相等。
    /// </summary>
    /// <param name="other">要比较的分类。</param>
    /// <returns>内部名相等时返回 <c>true</c>。</returns>
    public bool Equals(ICategory? other)
    {
        if (ReferenceEquals(null, other))
            return false;
        if (ReferenceEquals(this, other))
            return true;
        return InternalName.Equals(other.InternalName);
    }

    /// <summary>
    /// 按内部名判断与可命名对象是否相等。
    /// </summary>
    /// <param name="other">要比较的对象。</param>
    /// <returns>内部名相等时返回 <c>true</c>。</returns>
    public bool Equals(INameable? other)
    {
        if (ReferenceEquals(null, other))
            return false;
        if (ReferenceEquals(this, other))
            return true;
        return InternalName.Equals(other.InternalName);
    }

    /// <summary>
    /// 创建角色分类。
    /// </summary>
    internal static ICategory CreateForCharacter()
    {
        var internalName = new InternalName("Character");

        return new Category(internalName, ModCategory.Character, "Character", "Characters", typeof(ICharacter));
    }

    /// <summary>
    /// 创建 NPC 分类。
    /// </summary>
    internal static ICategory CreateForNpc()
    {
        var internalName = new InternalName("NPC");

        return new Category(internalName, ModCategory.NPC, "NPC", "NPCs", typeof(INpc));
    }

    /// <summary>
    /// 创建游戏物件分类。
    /// </summary>
    internal static ICategory CreateForObjects()
    {
        var internalName = new InternalName("Object");

        return new Category(internalName, ModCategory.Object, "Object", "Objects", typeof(IGameObject));
    }

    /// <summary>
    /// 创建武器分类。
    /// </summary>
    internal static ICategory CreateForWeapons()
    {
        var internalName = new InternalName("Weapon");

        return new Category(internalName, ModCategory.Weapons, "Weapon", "Weapons", typeof(IWeapon));
    }

    /// <summary>
    /// 创建默认的自定义对象分类。
    /// </summary>
    internal static ICategory CreateDefaultCustom()
    {
        var internalName = new InternalName("Custom");

        return new Category(internalName, ModCategory.Custom, "Custom", "Custom", typeof(IModdableObject));
    }

    /// <summary>
    /// 获取所有预定义分类（角色、NPC、物件、武器）。
    /// </summary>
    /// <returns>预定义分类数组。</returns>
    internal static ICategory[] GetAllPredefinedCategories()
    {
        return new ICategory[]
        {
            CreateForCharacter(),
            CreateForNpc(),
            CreateForObjects(),
            CreateForWeapons()
        };
    }

    /// <summary>
    /// 使用指定的内部名与显示名创建自定义分类。
    /// </summary>
    /// <param name="internalNameString">分类内部名。</param>
    /// <param name="displayName">单数显示名，为空时回退为内部名。</param>
    /// <param name="displayNamePlural">复数显示名，为空时回退为单数显示名。</param>
    /// <returns>新的自定义分类。</returns>
    /// <exception cref="ArgumentException">内部名与现有模组类别枚举名冲突时抛出。</exception>
    internal static ICategory CreateCustom(string internalNameString, string displayName, string displayNamePlural)
    {
        var internalName = new InternalName(internalNameString);
        displayName = displayName.IsNullOrEmpty() ? internalNameString : displayName;
        displayNamePlural = displayNamePlural.IsNullOrEmpty() ? displayName : displayNamePlural;

        var categories = Enum.GetValues<ModCategory>().Select(categoryEnum => categoryEnum.ToString().ToLower());

        if (categories.Contains(internalName.Id))
            throw new ArgumentException($"The internal name '{internalName}' is already used internally in JASM");


        return new Category(internalName, ModCategory.Custom, displayName, displayNamePlural,
            typeof(IModdableObject));
    }
}