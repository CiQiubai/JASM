using GIMI_ModManager.Core.GamesService;
using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.Core.Helpers;

namespace GIMI_ModManager.WinUI.ViewModels.CharacterManagerViewModels.Validation;

/// <summary>
/// 角色管理表单字段的校验规则扩展方法集合。
/// </summary>
public static partial class Validators
{
    private static ILanguageLocalizer Localizer =>
        InjectServiceLocator.Get<ILanguageLocalizer>();

    /// <summary>
    /// 为内部名称字段添加校验：不能为空、不能与已有对象重名、不能包含非法文件系统字符。
    /// </summary>
    /// <param name="validators">目标校验规则集合。</param>
    /// <param name="allModdableObjects">用于唯一性校验的全部可改装对象。</param>
    public static void AddInternalNameValidators(this FieldValidators<string> validators, ICollection<IModdableObject> allModdableObjects)
    {
        validators.AddRange([
            context => string.IsNullOrWhiteSpace(context.Value.Trim())
                ? new ValidationResult { Message = Localizer.GetLocalizedStringOrDefault("/Dialogs/InternalNameCannotBeEmpty", "Internal name cannot be empty") }
                : null,
            context => allModdableObjects.FirstOrDefault(m => m.InternalNameEquals(context.Value)) is { } existingModdableObject
                ? new ValidationResult
                {
                    Message = Localizer.GetFormattedStringOrDefault("/Dialogs/InternalNameAlreadyInUse",
                        "Internal {0} name already in use by {1}", context.Value, existingModdableObject.DisplayName)
                }
                : null,
            context =>
            {
                var invalidFileSystemChars = Path.GetInvalidFileNameChars();


                foreach (var invalidChar in invalidFileSystemChars)
                {
                    if (context.Value.Contains(invalidChar))
                    {
                        return new ValidationResult
                        {
                            Message = Localizer.GetFormattedStringOrDefault("/Dialogs/InternalNameInvalidCharacter",
                                "Internal name contains invalid filesystem character '{0}'", invalidChar)
                        };
                    }
                }

                return null;
            }
        ]);
    }

    /// <summary>
    /// 为模组文件夹名称字段添加校验：非空时不能与已有对象的模组文件夹名重复（忽略大小写）。
    /// </summary>
    /// <param name="validators">目标校验规则集合。</param>
    /// <param name="allModdableObjects">用于唯一性校验的全部可改装对象。</param>
    public static void AddModFilesNameValidators(this FieldValidators<string> validators, ICollection<IModdableObject> allModdableObjects)
    {
        validators.Add(context => !context.Value.Trim().IsNullOrEmpty() &&
                                  allModdableObjects.FirstOrDefault(m => m.ModFilesName.Equals(context.Value.Trim(), StringComparison.OrdinalIgnoreCase)) is
                                  { } existingModdableObject
            ? new ValidationResult
            {
                Message = Localizer.GetFormattedStringOrDefault("/Dialogs/ModFilesNameAlreadyInUse",
                    "Mod files name already in use by {0}", existingModdableObject.DisplayName)
            }
            : null);
    }

    /// <summary>
    /// 为显示名称字段添加校验：与已有对象重名时给出警告（可能影响搜索）。
    /// </summary>
    /// <param name="validators">目标校验规则集合。</param>
    /// <param name="allModdableObjects">用于重名检测的全部可改装对象。</param>
    public static void AddDisplayNameValidators(this FieldValidators<string> validators, ICollection<IModdableObject> allModdableObjects)
    {
        validators.Add(context => allModdableObjects.FirstOrDefault(m => m.DisplayName.Equals(context.Value.Trim(), StringComparison.OrdinalIgnoreCase)) is
        { } existingModdableObject
            ? new ValidationResult
            {
                Message = Localizer.GetFormattedStringOrDefault("/Dialogs/DisplayNameAlreadyInUse",
                    "Another mod object ({0}) already uses this display name, this may cause oddities with search",
                    existingModdableObject.InternalName),
                Type = ValidationType.Warning
            }
            : null);
    }

    /// <summary>
    /// 为图片字段添加校验：不能为空、必须是存在的本地文件、扩展名必须受支持。
    /// </summary>
    /// <param name="validators">目标校验规则集合。</param>
    public static void AddImageValidators(this FieldValidators<Uri> validators)
    {
        validators.AddRange([
            context => context.Value == null! ? new ValidationResult { Message = Localizer.GetLocalizedStringOrDefault("/Dialogs/ImageCannotBeEmptyOrNull", "Image cannot be empty or null") } : null, context =>
                !context.Value!.IsFile || !File.Exists(context.Value.LocalPath)
                    ? new ValidationResult() { Message = Localizer.GetLocalizedStringOrDefault("/Dialogs/ImageMustBeAValidExistingImage", "Image must be a valid existing image") }
                    : null,
            context =>
            {
                if (!context.Value!.IsFile) return null;
                var fileExtension = Path.GetExtension((string?)context.Value.LocalPath);

                var isSupportedExtension = Constants.SupportedImageExtensions.Contains(fileExtension, StringComparer.OrdinalIgnoreCase);

                return isSupportedExtension
                    ? null
                    : new ValidationResult
                    {
                        Message =
                            $"Image must be one of the following types: {string.Join(", ", Constants.SupportedImageExtensions)}. The extension {fileExtension} is not supported."
                    };
            }
        ]);
    }

    /// <summary>
    /// 为稀有度字段添加校验：取值范围为 0 到 10。
    /// </summary>
    /// <param name="validators">目标校验规则集合。</param>
    public static void AddRarityValidators(this List<ValidationCallback<int>> validators)
    {
        validators.AddRange([
            context => context.Value < 0 ? new ValidationResult { Message = Localizer.GetLocalizedStringOrDefault("/Dialogs/RarityMustBeGreaterThan1", "Rarity must be greater than -1") } : null,
            context => context.Value > 10 ? new ValidationResult { Message = Localizer.GetLocalizedStringOrDefault("/Dialogs/RarityMustBeLessThan11", "Rarity must be less than 11") } : null
        ]);
    }

    /// <summary>
    /// 为元素字段添加校验：值必须是已存在的游戏元素内部名称。
    /// </summary>
    /// <param name="validators">目标校验规则集合。</param>
    /// <param name="elements">有效的游戏元素集合。</param>
    public static void AddElementValidators(this List<ValidationCallback<string>> validators, ICollection<IGameElement> elements)
    {
        validators.Add(context => elements.Any(e => e.InternalNameEquals(context.Value))
            ? null
            : new ValidationResult
            {
                Message = Localizer.GetFormattedStringOrDefault("/Dialogs/ElementDoesNotExist",
                    "Element {0} does not exist. Valid values {1}", context.Value,
                    string.Join(',', elements.Select(e => e.InternalName)))
            });
    }

    /// <summary>
    /// 为快捷键字段添加校验：快捷键不能与其它角色已占用的快捷键重复（忽略大小写）。
    /// </summary>
    /// <param name="validators">目标校验规则集合。</param>
    /// <param name="allCharacters">用于重复检测的全部角色。</param>
    public static void AddKeysValidators(this FieldValidators<IReadOnlyCollection<string>> validators, ICollection<ICharacter> allCharacters)
    {
        validators.Add(context =>
                {
                    var newKeys = context.Value;
                    if (newKeys.Count == 0)
                        return null;


                    ValueTuple<ICharacter, string>? duplicateKey = null;
                    foreach (var character in allCharacters)
                    {
                        var duplicate = newKeys.FirstOrDefault(k => character.Keys.Contains(k, StringComparer.OrdinalIgnoreCase));
                        if (duplicate is not null)
                        {
                            duplicateKey = (character, duplicate);
                            break;
                        }
                    }

                    if (duplicateKey is null)
                        return null;

                    return new ValidationResult
                    {
                        Message = Localizer.GetFormattedStringOrDefault("/Dialogs/ShortcutKeyAlreadyInUse",
                            "Key {0} is already in use by {1}", duplicateKey.Value.Item2,
                            duplicateKey.Value.Item1.DisplayName)
                    };
                });
    }
}