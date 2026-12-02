using GIMI_ModManager.Core.Helpers;
using System.Reflection;

namespace GIMI_ModManager.Core.GamesService.Requests;

/// <summary>
/// 覆盖预定义角色属性的请求参数，仅对已设置值的字段生效。
/// </summary>
public class OverrideCharacterRequest
{
    /// <summary>
    /// 新的显示名。
    /// </summary>
    public NewValue<string> DisplayName { get; set; }

    /// <summary>
    /// 是否改为多模组合集。
    /// </summary>
    public NewValue<bool> IsMultiMod { get; set; }

    /// <summary>
    /// 新的角色图片。
    /// </summary>
    public NewValue<Uri?> Image { get; set; }

    /// <summary>
    /// 新的搜索关键字。
    /// </summary>
    public NewValue<string[]> Keys { get; set; }

    /// <summary>
    /// 是否至少有一个可设置属性被赋了新值。
    /// </summary>
    public bool AnyValuesSet => GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => p.PropertyType.IsAssignableTo(typeof(ISettableProperty)))
        .Any(p => (p.GetValue(this) as ISettableProperty)?.IsSet == true);
}