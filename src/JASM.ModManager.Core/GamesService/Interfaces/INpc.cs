using System.Text.Json.Serialization;

namespace JASM.ModManager.Core.GamesService.Interfaces;

/// <summary>
/// 游戏中的非玩家角色（NPC），可作为模组目标。
/// </summary>
public interface INpc : IModdableObject, IEquatable<INpc>, IDateSupport
{
    /// <summary>
    /// NPC 的未修改版本（即默认状态）。
    /// </summary>
    [JsonIgnore]
    public INpc DefaultNPC { get; }

    /// <summary>
    /// NPC 所属地区集合。
    /// </summary>
    public ICollection<IRegion> Regions { get; }
}