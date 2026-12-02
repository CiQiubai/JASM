using CommunityToolkit.Mvvm.ComponentModel;
using System.Diagnostics;

namespace GIMI_ModManager.WinUI.ViewModels.CharacterManagerViewModels;

/// <summary>
/// 单值类型的输入字段，维护当前值、默认值、脏标记及校验规则。
/// </summary>
/// <typeparam name="T">字段值类型。</typeparam>
[DebuggerDisplay("{DebuggerDisplay,nq}")]
public partial class InputField<T> : BaseInputField
{
    /// <summary>
    /// 获取字段的默认值。
    /// </summary>
    public T DefaultValue { get; private set; }

    /// <summary>
    /// 获取或设置字段当前值。
    /// </summary>
    [ObservableProperty]
    public partial T Value { get; set; }

    /// <summary>
    /// 使用初始值初始化字段，初始值同时作为默认值。
    /// </summary>
    /// <param name="value">字段初始值。</param>
    public InputField(T value)
    {
        Value = value;
        DefaultValue = value;


        // 当前值或默认值变化时重新计算脏标记
        PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(Value) or nameof(DefaultValue))
                IsDirty = !EqualityComparer<T>.Default.Equals(Value, DefaultValue);
        };
    }

    /// <summary>
    /// 获取应用于字段值的校验规则集合。
    /// </summary>
    public FieldValidators<T> ValidationRules { get; } = new();

    /// <summary>
    /// 使用全部校验规则校验当前值。
    /// </summary>
    /// <param name="form">字段所属的表单。</param>
    public override void Validate(Form form)
    {
        ValidationResults.Clear();

        foreach (var rule in ValidationRules)
        {
            if (rule(new ValidationContext<T, Form>(form, this, Value)) is { } result)
            {
                AddValidationResult(result);
            }
        }
    }

    /// <summary>
    /// 使用新的当前值与默认值重新初始化字段，并清除校验结果与脏标记。
    /// </summary>
    /// <param name="value">新的当前值。</param>
    /// <param name="defaultValue">新的默认值。</param>
    public void ReInitializeInput(T value, T defaultValue)
    {
        Value = value;
        DefaultValue = defaultValue;
        ValidationResults.Clear();
        IsDirty = false;
    }

    /// <summary>
    /// 使用同一值同时作为当前值与默认值重新初始化字段，并清除校验结果与脏标记。
    /// </summary>
    /// <param name="valueAndDefaultValue">同时作为当前值与默认值的值。</param>
    public void ReInitializeInput(T valueAndDefaultValue) => ReInitializeInput(valueAndDefaultValue, valueAndDefaultValue);

    /// <summary>
    /// 将字段恢复为默认值并重新校验，同时清除脏标记。
    /// </summary>
    /// <param name="form">字段所属的表单。</param>
    public override void Reset(Form form)
    {
        Value = DefaultValue;
        Validate(form);
        IsDirty = false;
    }

    private string DebuggerDisplay =>
        $"{nameof(Value)}: {Value} | {nameof(DefaultValue)}: {DefaultValue} | {nameof(IsDirty)}: {IsDirty} | {nameof(IsValid)}: {IsValid} | {nameof(ValidationRules)}.Count: {ValidationRules.Count}";
}