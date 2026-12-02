using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.Core.GamesService.JsonModels;

namespace GIMI_ModManager.Core.GamesService.Models;

/// <summary>
/// NPC 的具体实现。
/// </summary>
public class Npc : INpc
{
    /// <summary>
    /// 用户可见的显示名。
    /// </summary>
    public string DisplayName { get; set; }

    /// <summary>
    /// NPC 的唯一内部名。
    /// </summary>
    public InternalName InternalName { get; init; }

    /// <summary>
    /// NPC 图片的 URI。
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
    /// 上线日期，默认 <see cref="DateTime.MinValue"/> 表示未知。
    /// </summary>
    public DateTime? ReleaseDate { get; set; } = DateTime.MinValue;

    /// <summary>
    /// 所属分类，固定为 NPC 分类。
    /// </summary>
    public ICategory ModCategory { get; internal init; } = Category.CreateForNpc();

    /// <summary>
    /// 是否为用户创建的自定义对象。
    /// </summary>
    public bool IsCustomModObject { get; init; }

    /// <summary>
    /// NPC 的未修改版本。
    /// </summary>
    public INpc DefaultNPC { get; internal init; } = null!;

    /// <summary>
    /// NPC 所属地区集合。
    /// </summary>
    public ICollection<IRegion> Regions { get; internal set; } = Array.Empty<IRegion>();

    private Npc(InternalName internalName, string displayName)
    {
        InternalName = internalName;
        DisplayName = displayName;
    }

    /// <summary>
    /// 根据 JSON 配置创建 NPC 实例。
    /// </summary>
    /// <param name="jsonNpc">NPC JSON 配置。</param>
    /// <param name="imageFolder">图片所在目录。</param>
    /// <returns>新的 NPC 实例。</returns>
    /// <exception cref="Character.InvalidJsonConfigException">JSON 中缺少内部名时抛出。</exception>
    internal static Npc FromJson(JsonNpc jsonNpc, string imageFolder)
    {
        var internalNameString = jsonNpc.InternalName ??
                                 throw new Character.InvalidJsonConfigException(
                                     "InternalName can never be missing or null");

        var internalName = new InternalName(internalNameString);

        var npc = new Npc(internalName, jsonNpc.DisplayName ?? internalName)
        {
            ModFilesName = jsonNpc.ModFilesName ?? string.Empty,
            IsMultiMod = jsonNpc.IsMultiMod ?? false
        };

        npc.ImageUri = MapperHelpers.GetImageUri(internalName, imageFolder, npc.ModCategory, jsonNpc.Image);

        return npc;
    }


    /// <summary>
    /// 返回显示名与内部名的可读描述。
    /// </summary>
    public override string ToString() => $"{DisplayName} ({InternalName})";

    /// <summary>
    /// 按内部名判断与可修改对象是否相等。
    /// </summary>
    /// <param name="other">要比较的对象。</param>
    /// <returns>内部名相等时返回 <c>true</c>。</returns>
    public bool Equals(IModdableObject? other) => InternalName.DefaultEquatable(this, other);

    /// <summary>
    /// 按内部名判断与可命名对象是否相等。
    /// </summary>
    /// <param name="other">要比较的对象。</param>
    /// <returns>内部名相等时返回 <c>true</c>。</returns>
    public bool Equals(INameable? other) => InternalName.DefaultEquatable(this, other);

    /// <summary>
    /// 按内部名判断两个 NPC 是否相等。
    /// </summary>
    /// <param name="other">要比较的 NPC。</param>
    /// <returns>内部名相等时返回 <c>true</c>。</returns>
    public bool Equals(INpc? other) => InternalName.DefaultEquatable(this, other);
}