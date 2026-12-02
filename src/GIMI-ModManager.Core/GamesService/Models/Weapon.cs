using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.Core.GamesService.JsonModels;

namespace GIMI_ModManager.Core.GamesService.Models;

/// <summary>
/// 武器的具体实现。
/// </summary>
public class Weapon : BaseModdableObject, IWeapon
{
    /// <summary>
    /// 武器稀有度。
    /// </summary>
    public int Rarity { get; private init; }

    /// <summary>
    /// 武器所属职业（武器类型）。
    /// </summary>
    public IGameClass GameClass { get; }

    private Weapon(IModdableObject moddableObject, IGameClass gameClass) : base(moddableObject)
    {
        GameClass = gameClass;
    }

    /// <summary>
    /// 根据 JSON 配置创建武器实例。
    /// </summary>
    /// <param name="json">武器 JSON 配置。</param>
    /// <param name="imageFolder">图片所在目录。</param>
    /// <param name="rarity">武器稀有度。</param>
    /// <param name="gameClasses">可选职业列表，用于将配置中的类型名映射为职业对象。</param>
    /// <returns>新的武器实例；类型未匹配时使用占位职业。</returns>
    internal static IWeapon FromJson(JsonWeapon json, string imageFolder, int rarity,
        IEnumerable<IGameClass> gameClasses)
    {
        // 类型名未匹配到任何职业时回退到 None 占位职业
        var gameClass = gameClasses.FirstOrDefault(x => x.InternalName.Equals(json.Type)) ?? Class.NoneClass();
        return new Weapon(FromJson(json, Category.CreateForWeapons(), imageFolder), gameClass)
        {
            Rarity = rarity
        };
    }
}