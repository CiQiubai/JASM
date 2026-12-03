using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.Helpers;
using JASM.ModManager.WinUI.Services;
using JASM.ModManager.WinUI.ViewModels.CharacterManagerViewModels.Validation;

namespace JASM.ModManager.WinUI.ViewModels.CharacterManagerViewModels;

/// <summary>
/// 编辑角色表单，包含内部名称、显示名称、图片、快捷键与多模组标记等字段及对应校验规则。
/// </summary>
public sealed partial class EditCharacterForm : Form
{
    [Inject]
    public partial ILanguageLocalizer Localizer { get; set; }

    /// <summary>
    /// 初始化编辑角色表单。
    /// </summary>
    public EditCharacterForm()
    {
    }

    /// <summary>
    /// 使用现有角色数据填充表单并注册各字段的校验规则。
    /// </summary>
    /// <param name="character">要编辑的角色。</param>
    /// <param name="allModdableObjects">全部可改装对象，用于名称与快捷键的唯一性校验。</param>
    public void Initialize(ICharacter character, ICollection<IModdableObject> allModdableObjects)
    {
        // 校验时排除角色自身，避免与自己冲突
        allModdableObjects = allModdableObjects.Contains(character)
            ? allModdableObjects.Where(mo => !mo.Equals(character)).ToArray()
            : allModdableObjects;

        InternalName.ValidationRules.AddInternalNameValidators(allModdableObjects);
        InternalName.ReInitializeInput(character.InternalName);

        DisplayName.ValidationRules.AddDisplayNameValidators(allModdableObjects);
        DisplayName.ValidationRules.Add(context =>
            context.Value.Trim().IsNullOrEmpty() ? new ValidationResult { Message = Localizer.GetLocalizedStringOrDefault("/Dialogs/DisplayNameCannotBeEmpty", "Display name cannot be empty") } : null);
        DisplayName.ReInitializeInput(character.DisplayName);

        Image.ValidationRules.AddImageValidators();
        // 无自定义图片时使用静态占位图作为默认值
        Image.ReInitializeInput(character.ImageUri ?? ImageHandlerService.StaticPlaceholderImageUri);

        Keys.ValidationRules.AddKeysValidators(allModdableObjects.OfType<ICharacter>().ToList());
        Keys.ReInitializeInput(character.Keys);

        IsMultiMod.ReInitializeInput(character.IsMultiMod);
        IsInitialized = true;
    }

    /// <summary>
    /// 获取角色图片字段。
    /// </summary>
    public InputField<Uri> Image { get; } = new(ImageHandlerService.StaticPlaceholderImageUri);

    /// <summary>
    /// 获取角色内部名称字段。
    /// </summary>
    public StringInputField InternalName { get; } = new(string.Empty);

    /// <summary>
    /// 获取角色显示名称字段。
    /// </summary>
    public StringInputField DisplayName { get; } = new(string.Empty);

    /// <summary>
    /// 获取角色快捷键列表字段。
    /// </summary>
    public ListInputField<string> Keys { get; } = new();

    /// <summary>
    /// 获取是否支持多模组的标记字段。
    /// </summary>
    public InputField<bool> IsMultiMod { get; } = new(false);
}