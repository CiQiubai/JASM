using JASM.ModManager.Core.GamesService.Interfaces;
using System.Diagnostics.CodeAnalysis;

namespace JASM.ModManager.WinUI.ViewModels.CharacterDetailsViewModels;

/// <summary>
/// 模组详情页面所需的上下文信息，描述当前展示的可改装对象及选中的皮肤。
/// </summary>
public sealed record ModDetailsPageContext
{
    /// <summary>
    /// 初始化模组详情页面上下文。
    /// </summary>
    /// <param name="shownModObject">当前展示的可改装对象。</param>
    /// <param name="characterSkin">选中的角色皮肤；非角色对象时为 <c>null</c>。</param>
    public ModDetailsPageContext(IModdableObject shownModObject, ICharacterSkin? characterSkin)
    {
        ShownModObject = shownModObject;
        // 仅当展示对象本身是角色时才记录角色引用
        if (shownModObject is ICharacter character)
            Character = character;

        SelectedSkin = characterSkin;
    }

    /// <summary>
    /// 获取用于显示的模组对象名称。角色使用非默认皮肤名称，否则使用对象自身名称。
    /// </summary>
    public string ModObjectDisplayName => IsCharacter && !SelectedSkin.IsDefault ? SelectedSkin.DisplayName : ShownModObject.DisplayName;

    /// <summary>
    /// 获取当前展示的可改装对象。
    /// </summary>
    public IModdableObject ShownModObject { get; }

    /// <summary>
    /// 获取当前展示的角色；当展示对象不是角色时为 <c>null</c>。
    /// </summary>
    public ICharacter? Character { get; }

    /// <summary>
    /// 获取当前角色的皮肤集合；非角色对象时为 <c>null</c>。
    /// </summary>
    public ICollection<ICharacterSkin>? Skins => Character?.Skins;

    /// <summary>
    /// 获取当前选中的角色皮肤。
    /// </summary>
    public ICharacterSkin? SelectedSkin { get; }

    /// <summary>
    /// 获取一个值，指示当前展示对象是否为角色且已选中皮肤。
    /// </summary>
    [MemberNotNullWhen(true, nameof(Character), nameof(SelectedSkin), nameof(Skins))]
    public bool IsCharacter => ShownModObject is ICharacter && Character != null && SelectedSkin != null;
}