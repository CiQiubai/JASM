using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.GamesService.JsonModels;
using System.Diagnostics;

namespace JASM.ModManager.Core.GamesService.Models;

/// <summary>
/// 角色皮肤的具体实现，可独立作为模组目标。
/// </summary>
[DebuggerDisplay("{" + nameof(DisplayName) + "}" + " {" + nameof(InternalName) + "}")]
public class CharacterSkin : ICharacterSkin
{
    /// <summary>
    /// 是否为角色的默认皮肤。
    /// </summary>
    public bool IsDefault { get; internal set; }

    /// <summary>
    /// 用于匹配模组文件夹的名称。
    /// </summary>
    public string ModFilesName { get; internal set; } = null!;

    /// <summary>
    /// 皮肤稀有度，-1 表示未设置。
    /// </summary>
    public int Rarity { get; internal set; } = -1;

    /// <summary>
    /// 皮肤图片的 URI。
    /// </summary>
    public Uri? ImageUri { get; set; } = null;

    /// <summary>
    /// 用户可见的显示名。
    /// </summary>
    public string DisplayName { get; set; } = null!;

    /// <summary>
    /// 皮肤的唯一内部名。
    /// </summary>
    public InternalName InternalName { get; init; } = null!;

    /// <summary>
    /// 该皮肤所属的角色。
    /// </summary>
    public ICharacter Character { get; internal set; } = null!;

    /// <summary>
    /// 皮肤上线日期。
    /// </summary>
    public DateTime? ReleaseDate { get; internal set; } = null;


    /// <summary>
    /// 根据 JSON 配置创建皮肤实例。
    /// </summary>
    /// <param name="character">皮肤所属角色。</param>
    /// <param name="jsonSkin">皮肤 JSON 配置。</param>
    /// <returns>新的皮肤实例。</returns>
    /// <exception cref="Character.InvalidJsonConfigException">JSON 中缺少内部名时抛出。</exception>
    internal static CharacterSkin FromJson(ICharacter character, JsonCharacterSkin jsonSkin)
    {
        var internalName = jsonSkin.InternalName ??
                           throw new Character.InvalidJsonConfigException("InternalName can never be missing or null");

        var characterSkin = new CharacterSkin
        {
            InternalName = new InternalName(internalName),
            ModFilesName = jsonSkin.ModFilesName ?? string.Empty,
            DisplayName = jsonSkin.DisplayName ?? internalName,
            // 稀有度超出 0-5 范围时视为未设置
            Rarity = jsonSkin.Rarity is >= 0 and <= 5 ? jsonSkin.Rarity.Value : -1,
            // 日期解析失败时使用 DateTime.MaxValue 表示未知
            ReleaseDate = DateTime.TryParse(jsonSkin.ReleaseDate, out var date) ? date : DateTime.MaxValue,
            Character = character
        };

        return characterSkin;
    }

    /// <summary>
    /// 创建当前皮肤的浅拷贝（引用类型字段直接复用）。
    /// </summary>
    /// <returns>新的皮肤实例。</returns>
    public ICharacterSkin Clone()
    {
        return new CharacterSkin
        {
            IsDefault = IsDefault,
            ModFilesName = ModFilesName,
            Rarity = Rarity,
            ImageUri = ImageUri,
            DisplayName = DisplayName,
            InternalName = InternalName,
            Character = Character,
            ReleaseDate = ReleaseDate
        };
    }

    /// <summary>
    /// 供 JSON 反序列化使用的无参构造函数。
    /// </summary>
    internal CharacterSkin()
    {
    }

    /// <summary>
    /// 创建属于指定角色的皮肤实例。
    /// </summary>
    /// <param name="character">皮肤所属角色。</param>
    public CharacterSkin(ICharacter character)
    {
        Character = character;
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
    /// 按内部名判断两个皮肤是否相等。
    /// </summary>
    /// <param name="other">要比较的皮肤。</param>
    /// <returns>内部名相等时返回 <c>true</c>。</returns>
    public bool Equals(ICharacterSkin? other)
    {
        if (ReferenceEquals(null, other))
            return false;
        if (ReferenceEquals(this, other))
            return true;
        return InternalName.Equals(other.InternalName);
    }
}