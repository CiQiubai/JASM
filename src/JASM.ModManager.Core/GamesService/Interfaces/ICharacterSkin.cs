using System.Text.Json.Serialization;

namespace JASM.ModManager.Core.GamesService.Interfaces;

/// <summary>
/// 角色皮肤，可作为独立的模组目标。
/// </summary>
public interface ICharacterSkin : IRarity, IImageSupport, INameable, IEquatable<ICharacterSkin>
{
    /// <summary>
    /// 该皮肤所属的角色。
    /// </summary>
    [JsonIgnore]
    public ICharacter Character { get; }

    /// <summary>
    /// 是否为角色的默认皮肤。
    /// </summary>
    public bool IsDefault { get; }

    /// <summary>
    /// 皮肤上线日期。
    /// </summary>
    public DateTime? ReleaseDate { get; }

    /// <summary>
    /// 用于匹配模组文件的静态名称，不应修改。
    /// 为空时表示不参与自动模组检测。
    /// </summary>
    public string ModFilesName { get; }

    /// <summary>
    /// 创建当前皮肤的副本。
    /// </summary>
    /// <returns>新的皮肤实例。</returns>
    public ICharacterSkin Clone();
}