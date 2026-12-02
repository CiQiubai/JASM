using GIMI_ModManager.Core.GamesService.Interfaces;

namespace GIMI_ModManager.Core.GamesService.Models;

/// <summary>
/// 游戏物件（非角色、非 NPC 的可修改对象）。
/// </summary>
public class GameObject : BaseModdableObject, IGameObject
{
    /// <summary>
    /// 基于已有可修改对象创建游戏物件。
    /// </summary>
    /// <param name="moddableObject">要包装的可修改对象。</param>
    protected internal GameObject(IModdableObject moddableObject) : base(moddableObject)
    {
    }
}

/// <summary>
/// 游戏物件接口。
/// </summary>
public interface IGameObject : IModdableObject
{
}