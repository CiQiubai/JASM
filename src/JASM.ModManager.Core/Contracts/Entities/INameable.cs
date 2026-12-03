namespace JASM.ModManager.Core.Contracts.Entities;

/// <summary>
/// 可通过内部名称（<see cref="InternalName"/>）标识的对象基接口。
/// </summary>
public interface INameable : IEquatable<INameable>
{
    /// <summary>
    /// 展示给用户的名称，允许用户自定义。
    /// </summary>
    string DisplayName { get; internal set; }

    /// <summary>
    /// 内部名称，用于标识对象，不应修改。
    /// </summary>
    InternalName InternalName { get; internal init; }

    /// <summary>
    /// 以不区分大小写的方式比较内部名称。比较不同的 <see cref="INameable"/> 对象时应使用此方法。
    /// </summary>
    bool InternalNameEquals(string? other) => InternalName.Equals(other);

    /// <summary>
    /// 以不区分大小写的方式与另一个对象的内部名称比较。
    /// </summary>
    /// <inheritdoc cref="InternalNameEquals(string?)"/>
    bool InternalNameEquals(INameable other) => InternalNameEquals(other.InternalName);
}
