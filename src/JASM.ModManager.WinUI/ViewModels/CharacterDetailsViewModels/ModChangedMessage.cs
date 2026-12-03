using JASM.ModManager.Core.Entities;
using JASM.ModManager.Core.Entities.Mods.Contract;

namespace JASM.ModManager.WinUI.ViewModels.CharacterDetailsViewModels;

/// <summary>
/// 表示某个模组发生变更的消息，用于在视图模型之间广播模组修改事件。
/// </summary>
/// <param name="sender">消息发送者。</param>
/// <param name="SkinEntry">发生变更的角色皮肤条目。</param>
/// <param name="Settings">变更后的模组设置；若无法获取则为 <c>null</c>。</param>
public record ModChangedMessage(object sender, CharacterSkinEntry SkinEntry, ModSettings? Settings);