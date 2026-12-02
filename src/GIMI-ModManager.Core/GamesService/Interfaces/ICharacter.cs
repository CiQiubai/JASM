using System.Text.Json.Serialization;

namespace GIMI_ModManager.Core.GamesService.Interfaces;

/// <summary>
/// 游戏中的可游玩角色。
/// </summary>
public interface ICharacter : IRarity, IDateSupport, IModdableObject, IEquatable<ICharacter>
{
    /// <summary>
    /// 角色的未修改版本（即默认状态），用于还原用户覆盖。
    /// </summary>
    [JsonIgnore]
    public ICharacter DefaultCharacter { get; }

    /// <summary>
    /// 角色所属游戏职业（如原神的武器类型、崩坏星穹铁道的命途）。
    /// </summary>
    public IGameClass Class { get; }

    /// <summary>
    /// 角色属性元素。
    /// </summary>
    public IGameElement Element { get; }

    /// <summary>
    /// 用于搜索匹配的额外关键字集合。
    /// </summary>
    public ICollection<string> Keys { get; internal set; }

    /// <summary>
    /// 角色所属地区集合。
    /// </summary>
    public ICollection<IRegion> Regions { get; }

    /// <summary>
    /// 角色的皮肤集合，首个元素为默认皮肤。
    /// </summary>
    public ICollection<ICharacterSkin> Skins { get; }
}