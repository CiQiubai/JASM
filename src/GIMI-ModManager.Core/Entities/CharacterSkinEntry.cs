using GIMI_ModManager.Core.Contracts.Entities;

namespace GIMI_ModManager.Core.Entities;

/// <summary>
/// 模组列表中的一个条目，将模组与它所属的列表及启用状态关联起来。
/// </summary>
public class CharacterSkinEntry : IEqualityComparer<CharacterSkinEntry>
{
    /// <summary>
    /// 创建模组列表条目。
    /// </summary>
    /// <param name="mod">关联的模组。</param>
    /// <param name="modList">条目所属的模组列表。</param>
    /// <param name="isEnabled">条目初始启用状态。</param>
    internal CharacterSkinEntry(ISkinMod mod, ICharacterModList modList, bool isEnabled)
    {
        Mod = mod;
        ModList = modList;
        IsEnabled = isEnabled;
    }

    /// <summary>
    /// 条目 ID，与模组 ID 一致。
    /// </summary>
    public Guid Id => Mod.Id;

    /// <summary>
    /// 条目对应的模组。
    /// </summary>
    public ISkinMod Mod { get; }

    /// <summary>
    /// 条目所属的模组列表。
    /// </summary>
    public ICharacterModList ModList { get; }

    /// <summary>
    /// 模组是否已启用。
    /// </summary>
    public bool IsEnabled { get; internal set; }

    /// <summary>
    /// 按 ID 比较两个条目是否相同。
    /// </summary>
    public bool Equals(CharacterSkinEntry? x, CharacterSkinEntry? y)
    {
        if (ReferenceEquals(x, y))
            return true;
        if (ReferenceEquals(x, null))
            return false;
        if (ReferenceEquals(y, null))
            return false;
        if (x.GetType() != y.GetType())
            return false;
        return x.Id.Equals(y.Id);
    }

    public int GetHashCode(CharacterSkinEntry obj) => obj.Id.GetHashCode();

    public override string ToString() => "CharacterSkinEntry: " + Mod.Name + " (" + Id + ")";
}