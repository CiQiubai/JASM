using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.ObjectModel;

namespace GIMI_ModManager.WinUI.ViewModels.CharacterManagerViewModels;

/// <summary>
/// 表单输入字段的抽象基类，维护字段值、脏标记以及校验结果集合。
/// </summary>
public abstract partial class BaseInputField : ObservableObject
{
    /// <summary>
    /// 获取或设置字段名称。
    /// </summary>
    public string FieldName { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置字段值是否已被修改。
    /// </summary>
    [ObservableProperty]
    public partial bool IsDirty { get; set; }

    /// <summary>
    /// 获取当前字段的全部校验结果。
    /// </summary>
    public ObservableCollection<ValidationResult> ValidationResults { get; } = new();

    /// <summary>
    /// 获取所有错误级别的校验结果。
    /// </summary>
    public IEnumerable<ValidationResult> Errors => ValidationResults.Where(r => r.Type == ValidationType.Error);

    /// <summary>
    /// 获取所有警告级别的校验结果。
    /// </summary>
    public IEnumerable<ValidationResult> Warnings => ValidationResults.Where(r => r.Type == ValidationType.Warning);

    /// <summary>
    /// 获取所有提示级别的校验结果。
    /// </summary>
    public IEnumerable<ValidationResult> Information => ValidationResults.Where(r => r.Type == ValidationType.Information);

    /// <summary>
    /// 获取字段当前是否有效（不存在任何错误）。
    /// </summary>
    public bool IsValid => !Errors.Any();

    /// <summary>
    /// 在指定表单上下文中校验该字段。
    /// </summary>
    /// <param name="form">字段所属的表单。</param>
    public abstract void Validate(Form form);

    /// <summary>
    /// 重置该字段的校验状态与值。
    /// </summary>
    /// <param name="form">字段所属的表单。</param>
    public abstract void Reset(Form form);

    /// <summary>
    /// 向校验结果集合追加一条结果。
    /// </summary>
    /// <param name="result">要添加的校验结果。</param>
    protected void AddValidationResult(ValidationResult result) => ValidationResults.Add(result);
}

/// <summary>
/// 空操作字段，校验与重置均不做任何处理，用于占位。
/// </summary>
public sealed class NoOpField : BaseInputField
{
    /// <inheritdoc />
    public override void Validate(Form form)
    {
    }

    /// <inheritdoc />
    public override void Reset(Form form)
    {
    }
}

/// <summary>
/// 校验上下文，携带所属表单、被校验字段及字段当前值。
/// </summary>
/// <typeparam name="TValue">字段值类型。</typeparam>
/// <typeparam name="TForm">表单类型。</typeparam>
public readonly struct ValidationContext<TValue, TForm>(TForm form, BaseInputField field, TValue value) where TForm : Form
{
    /// <summary>
    /// 获取字段所属的表单。
    /// </summary>
    public TForm Form { get; } = form;

    /// <summary>
    /// 获取被校验的字段。
    /// </summary>
    public BaseInputField Field { get; } = field;

    /// <summary>
    /// 获取字段当前值。
    /// </summary>
    public TValue Value { get; } = value;
}

/// <summary>
/// 表示单条校验结果，包含提示信息与严重级别。
/// </summary>
public class ValidationResult
{
    /// <summary>
    /// 获取校验结果的消息文本。
    /// </summary>
    public required string Message { get; init; }

    /// <summary>
    /// 获取校验结果的级别，默认为错误。
    /// </summary>
    public ValidationType Type { get; init; } = ValidationType.Error;
}

/// <summary>
/// 校验结果的严重级别。
/// </summary>
public enum ValidationType
{
    /// <summary>提示信息。</summary>
    Information,

    /// <summary>警告。</summary>
    Warning,

    /// <summary>错误。</summary>
    Error
}