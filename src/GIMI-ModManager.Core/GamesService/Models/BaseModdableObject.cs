using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.Core.GamesService.JsonModels;
using GIMI_ModManager.Core.Helpers;

namespace GIMI_ModManager.Core.GamesService.Models;

/// <summary>
/// <see cref="IModdableObject"/> 的最小实现，可作为其他实现的基类。
/// 该类不是抽象类，因为它也可以直接作为自定义可修改对象使用。
/// </summary>
public class BaseModdableObject : IModdableObject
{
    /// <summary>
    /// 用户可见的显示名。
    /// </summary>
    public string DisplayName { get; set; }

    /// <summary>
    /// 唯一内部名。
    /// </summary>
    public InternalName InternalName { get; init; }

    /// <summary>
    /// 对象图片的 URI。
    /// </summary>
    public Uri? ImageUri { get; set; }

    /// <summary>
    /// 用于匹配模组文件夹的名称。
    /// </summary>
    public string ModFilesName { get; set; } = string.Empty;

    /// <summary>
    /// 是否为多模组合集。
    /// </summary>
    public bool IsMultiMod { get; set; }

    /// <summary>
    /// 对象所属分类。
    /// </summary>
    public ICategory ModCategory { get; }

    /// <summary>
    /// 是否为用户创建的自定义对象。
    /// </summary>
    public bool IsCustomModObject { get; init; }

    private BaseModdableObject(InternalName internalName, string displayName, ICategory modCategory)
    {
        InternalName = internalName;
        DisplayName = displayName;
        ModCategory = modCategory;
    }

    /// <summary>
    /// 从已有可修改对象复制通用字段的构造函数。
    /// </summary>
    /// <param name="moddableObject">作为数据源的源对象。</param>
    protected BaseModdableObject(IModdableObject moddableObject)
    {
        InternalName = moddableObject.InternalName;
        DisplayName = moddableObject.DisplayName;
        ModCategory = moddableObject.ModCategory;
        ImageUri = moddableObject.ImageUri;
        ModFilesName = moddableObject.ModFilesName;
        IsMultiMod = moddableObject.IsMultiMod;
    }


    /// <summary>
    /// 根据 JSON 配置创建可修改对象实例。
    /// </summary>
    /// <param name="json">JSON 配置数据。</param>
    /// <param name="category">对象所属分类。</param>
    /// <param name="imageFolder">图片所在目录。</param>
    /// <param name="isCustomModObject">是否标记为用户自定义对象。</param>
    /// <returns>新的可修改对象实例。</returns>
    /// <exception cref="Character.InvalidJsonConfigException">JSON 中缺少内部名时抛出。</exception>
    internal static BaseModdableObject FromJson(JsonBaseModdableObject json, ICategory category, string imageFolder, bool isCustomModObject = false)
    {
        var internalNameString = json.InternalName ??
                                 throw new Character.InvalidJsonConfigException(
                                     "InternalName can never be missing or null");

        var internalName = new InternalName(internalNameString);

        return new BaseModdableObject(
            internalName,
            json.DisplayName.IsNullOrEmpty() ? internalNameString : json.DisplayName,
            category
        )
        {
            ImageUri = MapperHelpers.GetImageUri(internalName, imageFolder, category, jsonImageFileName: json.Image),
            ModFilesName = json.ModFilesName ?? string.Empty,
            IsMultiMod = json.IsMultiMod ?? false,
            IsCustomModObject = isCustomModObject
        };
    }

    /// <summary>
    /// 按内部名判断两个可修改对象是否相等。
    /// </summary>
    /// <param name="other">要比较的对象。</param>
    /// <returns>内部名相等时返回 <c>true</c>。</returns>
    public bool Equals(IModdableObject? other)
    {
        return InternalName.DefaultEquatable(this, other);
    }

    /// <summary>
    /// 按内部名判断与可命名对象是否相等。
    /// </summary>
    /// <param name="other">要比较的对象。</param>
    /// <returns>内部名相等时返回 <c>true</c>。</returns>
    public bool Equals(INameable? other)
    {
        return InternalName.DefaultEquatable(this, other);
    }
}