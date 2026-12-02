using CommunityToolkit.Mvvm.ComponentModel;

namespace GIMI_ModManager.WinUI.ViewModels.CharacterManagerViewModels;

/// <summary>
/// 表单抽象基类，自动收集派生类中的输入字段并维护整体有效性与脏状态。
/// </summary>
public abstract partial class Form : ObservableObject
{
    /// <summary>
    /// 获取或设置表单是否已完成初始化。
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsValid))]
    public partial bool IsInitialized { get; set; }

    /// <summary>
    /// 获取表单当前是否整体有效：已初始化且所有字段均有效。
    /// </summary>
    public bool IsValid => IsInitialized && Fields.All(f => f.IsValid);

    /// <summary>
    /// 获取或设置是否存在任意已修改的字段。
    /// </summary>
    [ObservableProperty]
    public partial bool AnyFieldDirty { get; set; }

    /// <summary>
    /// 获取表单包含的全部输入字段。
    /// </summary>
    public List<BaseInputField> Fields { get; } = [];

    /// <summary>
    /// 初始化表单，通过反射收集派生类中所有 <see cref="BaseInputField"/> 属性并订阅其变更。
    /// </summary>
    public Form()
    {
        var fields = GetType()
            .GetProperties().Where(p => p.PropertyType.IsAssignableTo(typeof(BaseInputField)))
            .Select(p => new
            {
                Property = (BaseInputField)p.GetValue(this)!,
                PropertyName = p.Name
            });


        foreach (var field in fields)
        {
            field.Property.FieldName = field.PropertyName;
            field.Property.PropertyChanged += (sender, _) => OnValueChanged((BaseInputField)sender!);
            Fields.Add(field.Property);
        }
    }

    /// <summary>
    /// 字段值变化时调用：重新计算脏状态并校验该字段。
    /// </summary>
    /// <param name="field">发生变化的字段。</param>
    public virtual void OnValueChanged(BaseInputField field)
    {
        if (!IsInitialized)
            return;
        var oldValidValue = IsValid;

        AnyFieldDirty = Fields.Any(f => f.IsDirty);
        field.Validate(this);


        if (oldValidValue != IsValid)
            OnPropertyChanged(nameof(IsValid));
    }

    /// <summary>
    /// 校验表单中的所有字段并通知整体有效性可能已变化。
    /// </summary>
    public virtual void ValidateAllFields()
    {
        if (!IsInitialized)
            return;
        foreach (var field in Fields)
        {
            field.Validate(this);
        }

        OnPropertyChanged(nameof(IsValid));
    }
}