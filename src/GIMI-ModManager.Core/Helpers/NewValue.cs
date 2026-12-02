using System.Diagnostics.CodeAnalysis;

namespace GIMI_ModManager.Core.Helpers;

/// <summary>
/// 表示“可选的新值”：只有通过 <see cref="Set"/> 创建时才标记为已设置，用于区分“未修改”与“显式设为默认值”。
/// </summary>
/// <typeparam name="T">值的类型。</typeparam>
public readonly struct NewValue<T> : ISettableProperty
{
    private NewValue(T valueToSet)
    {
        ValueToSet = valueToSet;
        IsSet = true;
    }

    /// <summary>
    /// 是否已显式设置值。
    /// </summary>
    public bool IsSet { get; }

    /// <summary>
    /// 要设置的值；未设置时为 <typeparamref name="T"/> 的默认值。
    /// </summary>
    public T ValueToSet { get; }

    /// <summary>
    /// 隐式转换为内部保存的值。
    /// </summary>
    public static implicit operator T(NewValue<T> newValue) => newValue.ValueToSet;

    /// <summary>
    /// 创建已设置状态的 <see cref="NewValue{T}"/>。
    /// </summary>
    public static NewValue<T> Set(T value) => new(value);
}

/// <summary>
/// 可判断是否已设置值的属性抽象。
/// </summary>
public interface ISettableProperty
{
    /// <summary>
    /// 是否已设置值。
    /// </summary>
    bool IsSet { get; }
}

/// <summary>
/// <see cref="NewValue{T}"/> 的扩展方法。
/// </summary>
public static class NewValueExtensions
{
    /// <summary>
    /// 将空白字符串的已设置值转换为 <c>null</c>，便于把“清空”统一视为无值。
    /// </summary>
    /// <param name="newValue">待处理的可选新值。</param>
    /// <returns>原值、值为 <c>null</c> 的新值，或输入本身为 <c>null</c> 时返回 <c>null</c>。</returns>
    public static NewValue<string?>? EmptyStringToNull([NotNullIfNotNull(nameof(newValue))] this NewValue<string?>? newValue)
    {
        if (newValue is null)
            return null;

        return string.IsNullOrWhiteSpace(newValue.Value) ? NewValue<string?>.Set(null) : newValue;
    }
}