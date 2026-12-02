using GIMI_ModManager.Core.GamesService;
using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.Core.Helpers;
using GIMI_ModManager.WinUI.Services;
using GIMI_ModManager.WinUI.ViewModels.CharacterManagerViewModels.Validation;

namespace GIMI_ModManager.WinUI.ViewModels.CharacterManagerViewModels;

/// <summary>
/// 创建角色表单，包含名称、模组文件夹名、发布日期、图片、稀有度、元素、快捷键与多模组标记等字段。
/// </summary>
public partial class CreateCharacterForm : Form
{
    [Inject]
    public partial ILanguageLocalizer Localizer { get; set; }

    /// <summary>
    /// 获取角色内部名称字段。
    /// </summary>
    public StringInputField InternalName { get; } = new(string.Empty);

    /// <summary>
    /// 获取角色显示名称字段。
    /// </summary>
    public StringInputField DisplayName { get; } = new(string.Empty);

    /// <summary>
    /// 获取模组文件夹名称字段。
    /// </summary>
    public StringInputField ModFilesName { get; } = new(string.Empty);

    /// <summary>
    /// 获取角色发布日期字段，默认当前时间。
    /// </summary>
    public InputField<DateTimeOffset> ReleaseDate { get; } = new(DateTime.Now);

    /// <summary>
    /// 获取角色图片字段，默认使用静态占位图。
    /// </summary>
    public InputField<Uri> Image { get; } = new(ImageHandlerService.StaticPlaceholderImageUri);

    /// <summary>
    /// 获取角色稀有度字段，默认值为 5。
    /// </summary>
    public InputField<int> Rarity { get; } = new(5);

    /// <summary>
    /// 获取角色快捷键列表字段。
    /// </summary>
    public ListInputField<string> Keys { get; } = new();

    /// <summary>
    /// 获取角色元素字段，默认值为 "none"。
    /// </summary>
    public InputField<string> Element { get; } = new("none");

    /// <summary>
    /// 获取是否支持多模组的标记字段。
    /// </summary>
    public InputField<bool> IsMultiMod { get; } = new(false);

    /// <summary>
    /// 为各字段注册校验规则并标记表单已初始化。
    /// </summary>
    /// <param name="allModdableObjects">全部可改装对象，用于名称与快捷键的唯一性校验。</param>
    /// <param name="elements">可选游戏元素，用于元素字段校验。</param>
    public void Initialize(ICollection<IModdableObject> allModdableObjects, ICollection<IGameElement> elements)
    {
        InternalName.ValidationRules.AddInternalNameValidators(allModdableObjects);

        ModFilesName.ValidationRules.AddModFilesNameValidators(allModdableObjects);

        DisplayName.ValidationRules.AddDisplayNameValidators(allModdableObjects);

        DisplayName.ValidationRules.Add(context => context.Value != string.Empty && context.Value.Trim().IsNullOrEmpty()
            ? new ValidationResult { Message = Localizer.GetLocalizedStringOrDefault("/Dialogs/DisplayNameCannotBeEmpty", "Display name cannot be empty") }
            : null);

        Image.ValidationRules.AddImageValidators();

        Rarity.ValidationRules.AddRarityValidators();

        Element.ValidationRules.AddElementValidators(elements);

        Keys.ValidationRules.AddKeysValidators(allModdableObjects.OfType<ICharacter>().ToList());

        IsInitialized = true;
    }

    //public CreateCharacterForm()
    //{
    //    var fields = GetType()
    //        .GetProperties().Where(p => p.PropertyType.IsAssignableTo(typeof(BaseInputField)))
    //        .Select(p => new
    //        {
    //            Property = (BaseInputField)p.GetValue(this)!,
    //            PropertyName = p.Name
    //        });

    //    foreach (var field in fields)
    //    {
    //        field.Property.FieldName = field.PropertyName;
    //        field.Property.PropertyChanged += (sender, _) => OnValueChanged((BaseInputField)sender!);
    //        Fields.Add(field.Property);
    //    }
    //}

    /// <summary>
    /// 字段值变化时调用：校验字段，并在内部名称变化时用其首字母大写形式更新显示名称的占位提示。
    /// </summary>
    /// <param name="field">发生变化的字段。</param>
    public override void OnValueChanged(BaseInputField field)
    {
        if (!IsInitialized)
            return;
        var oldValidValue = IsValid;

        AnyFieldDirty = Fields.Any(f => f.IsDirty);
        field.Validate(this);


        // 显示名称为空时，用内部名称首字母大写的形式作为占位提示
        if (field.FieldName == nameof(InternalName) && DisplayName.Value.IsNullOrEmpty())
        {
            var internalName = InternalName.Value.Trim();
            if (internalName.Length > 1)
                DisplayName.PlaceHolderText = internalName[0].ToString().ToUpper() + internalName.Substring(1);
            else
                DisplayName.PlaceHolderText = string.Empty;
        }

        if (oldValidValue != IsValid)
            OnPropertyChanged(nameof(IsValid));
    }
}