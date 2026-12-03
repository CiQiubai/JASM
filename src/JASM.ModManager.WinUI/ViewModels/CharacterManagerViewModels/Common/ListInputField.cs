using JASM.ModManager.WinUI.Helpers;
using System.Collections.ObjectModel;
using System.Diagnostics;

namespace JASM.ModManager.WinUI.ViewModels.CharacterManagerViewModels;

/// <summary>
/// 列表类型的输入字段，维护可观察的条目集合、默认值及校验规则。
/// </summary>
/// <typeparam name="TItem">列表元素类型。</typeparam>
[DebuggerDisplay("{DebuggerDisplay,nq}")]
public sealed partial class ListInputField<TItem> : BaseInputField
{
    /// <summary>
    /// 使用初始条目初始化列表字段。
    /// </summary>
    /// <param name="values">初始条目；为空时使用空列表。</param>
    public ListInputField(IEnumerable<TItem>? values = null)
    {
        DefaultItems = (values ?? []).ToList();
        Items.AddRange(DefaultItems);
        // 集合变化时，通过比较当前条目与默认条目更新脏标记
        Items.CollectionChanged += (_, _) => IsDirty = !Items.SequenceEqual(DefaultItems);
    }

    /// <summary>
    /// 获取列表的默认条目。
    /// </summary>
    public List<TItem> DefaultItems { get; private set; }

    /// <summary>
    /// 获取当前列表条目集合。
    /// </summary>
    public ObservableCollection<TItem> Items { get; } = new();

    /// <summary>
    /// 获取应用于列表值的校验规则集合。
    /// </summary>
    public FieldValidators<IReadOnlyCollection<TItem>> ValidationRules { get; } = new();

    /// <summary>
    /// 使用全部校验规则校验当前列表值。
    /// </summary>
    /// <param name="form">字段所属的表单。</param>
    public override void Validate(Form form)
    {
        ValidationResults.Clear();

        foreach (var rule in ValidationRules)
        {
            if (rule(new ValidationContext<IReadOnlyCollection<TItem>, Form>(form, this, Items.AsReadOnly())) is { } result)
            {
                AddValidationResult(result);
            }
        }
    }

    /// <summary>
    /// 使用新的条目与默认值重新初始化字段，并清除校验结果与脏标记。
    /// </summary>
    /// <param name="items">新的当前条目。</param>
    /// <param name="defaultValue">新的默认条目。</param>
    public void ReInitializeInput(IEnumerable<TItem> items, IEnumerable<TItem> defaultValue)
    {
        Items.Clear();
        Items.AddRange(items);
        DefaultItems = defaultValue.ToList();
        ValidationResults.Clear();
        IsDirty = false;
    }

    /// <summary>
    /// 使用同一组条目同时作为当前值与默认值重新初始化字段。
    /// </summary>
    /// <param name="items">当前条目，同时作为默认值。</param>
    public void ReInitializeInput(ICollection<TItem> items) => ReInitializeInput(items, items);

    /// <summary>
    /// 将列表恢复为默认条目并重新校验。
    /// </summary>
    /// <param name="form">字段所属的表单。</param>
    public override void Reset(Form form)
    {
        Items.Clear();
        Items.AddRange(DefaultItems);
        Validate(form);
        IsDirty = false;
    }

    private string DebuggerDisplay =>
        $"{nameof(Items)}: {Items.Count} | {nameof(DefaultItems)}.Count: {DefaultItems.Count} | {nameof(IsDirty)}: {IsDirty} | {nameof(IsValid)}: {IsValid} | {nameof(ValidationRules)}.Count: {ValidationRules.Count}";
}