using System.Globalization;
using System.Numerics;

namespace GIMI_ModManager.Core.Contracts.Entities;

/// <summary>
/// 对象的内部名称。构造时会被去除首尾空白并转换为小写，所有比较均不区分大小写。
/// </summary>
public sealed class InternalName : IEquatable<InternalName>, IEquatable<string>, IEqualityOperators<InternalName, InternalName, bool>
{
    /// <summary>
    /// 规范化后的名称文本（已去除首尾空白并转为小写）。
    /// </summary>
    public string Id { get; }


    /// <summary>
    /// 使用指定的名称创建内部名称。
    /// </summary>
    /// <param name="id">原始名称，不能为 <c>null</c> 或空字符串。</param>
    public InternalName(string id)
    {
        ArgumentException.ThrowIfNullOrEmpty(id, nameof(id));
        Id = id.Trim().ToLower(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// 判断两个内部名称是否相同（不区分大小写）。
    /// </summary>
    public bool Equals(InternalName? other)
    {
        if (ReferenceEquals(null, other))
            return false;
        if (ReferenceEquals(this, other))
            return true;
        return string.Equals(Id, other.Id, StringComparison.OrdinalIgnoreCase);
    }

    // 供 == / != 运算符使用的空安全比较实现。
    private static bool Equals(InternalName? other, InternalName? other2)
    {
        if (ReferenceEquals(null, other))
            return false;
        if (ReferenceEquals(null, other2))
            return false;
        if (ReferenceEquals(other2, other))
            return true;
        return string.Equals(other2.Id, other.Id, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 判断当前内部名称是否与给定字符串相等（不区分大小写）。
    /// </summary>
    public bool Equals(string? other)
    {
        if (ReferenceEquals(null, other))
            return false;
        return string.Equals(Id, other, StringComparison.OrdinalIgnoreCase);
    }

    public override bool Equals(object? obj) =>
        ReferenceEquals(this, obj) || obj is string stringOther && Equals(stringOther) ||
        obj is InternalName other && Equals(other);

    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Id);

    public static bool operator ==(InternalName? left, InternalName? right) => Equals(left, right);

    public static bool operator !=(InternalName? left, InternalName? right) => !Equals(left, right);

    public override string ToString() => Id;

    /// <summary>
    /// 隐式转换为规范化后的名称字符串。
    /// </summary>
    public static implicit operator string(InternalName internalName) => internalName.Id;

    // INameable 的默认相等性实现：引用相同或内部名称相等即视为相同。
    internal static bool DefaultEquatable(INameable @this, INameable? other)
    {
        if (ReferenceEquals(null, other))
            return false;
        if (ReferenceEquals(@this, other))
            return true;
        return @this.InternalNameEquals(other);
    }
}
