namespace GIMI_ModManager.WinUI.ViewModels.CharacterManagerViewModels;

/// <summary>
/// 字段校验回调的集合，便于按顺序执行多个校验规则。
/// </summary>
/// <typeparam name="T">被校验字段的值类型。</typeparam>
public sealed class FieldValidators<T> : List<ValidationCallback<T>>
{
}

/// <summary>
/// 单个字段校验回调。校验通过时返回 <c>null</c>，否则返回校验结果。
/// </summary>
/// <typeparam name="T">被校验字段的值类型。</typeparam>
/// <param name="context">包含字段值与所属表单的校验上下文。</param>
/// <returns>校验结果；通过时返回 <c>null</c>。</returns>
public delegate ValidationResult? ValidationCallback<T>(ValidationContext<T, Form> context);