using JASM.ModManager.Core.GamesService.Interfaces;
using System.Diagnostics;

namespace JASM.ModManager.Core.GamesService.Models;

/// <summary>
/// 游戏职业/武器类型的实现，例如原神的武器类型或崩坏星穹铁道的命途。
/// </summary>
[DebuggerDisplay("{" + nameof(DisplayName) + "}")]
internal class Class : IGameClass, IEquatable<Class>
{
    /// <summary>
    /// 初始化空的职业实例。
    /// </summary>
    public Class()
    {
    }

    /// <summary>
    /// 职业的唯一内部名。
    /// </summary>
    public InternalName InternalName { get; init; } = null!;

    /// <summary>
    /// 用户可见的显示名。
    /// </summary>
    public string DisplayName { get; set; } = null!;

    /// <summary>
    /// 职业图标的 URI。
    /// </summary>
    public Uri? ImageUri { get; set; } = null;

    /// <summary>
    /// 创建内部名为 "None" 的占位职业，用于表示未设置职业。
    /// </summary>
    /// <returns>占位职业实例。</returns>
    public static Class NoneClass()
    {
        return new Class
        {
            InternalName = new InternalName("None"),
            DisplayName = "None",
            ImageUri = null
        };
    }

    /// <summary>
    /// 按内部名与任意可命名对象比较是否相等。
    /// </summary>
    /// <param name="other">要比较的对象。</param>
    /// <returns>内部名相等时返回 <c>true</c>。</returns>
    public bool Equals(INameable? other) => InternalName.DefaultEquatable(this, other);

    /// <summary>
    /// 按内部名判断两个职业是否相等。
    /// </summary>
    /// <param name="other">要比较的职业。</param>
    /// <returns>内部名相等时返回 <c>true</c>。</returns>
    public bool Equals(Class? other)
    {
        if (other is null)
            return false;
        if (ReferenceEquals(this, other))
            return true;
        return InternalName.Equals(other.InternalName);
    }

    /// <summary>
    /// 按内部名判断与职业接口实例是否相等。
    /// </summary>
    /// <param name="other">要比较的职业。</param>
    /// <returns>内部名相等时返回 <c>true</c>。</returns>
    public bool Equals(IGameClass? other)
    {
        if (other is null)
            return false;
        if (ReferenceEquals(this, other))
            return true;
        return InternalName.Equals(other.InternalName);
    }

    /// <summary>
    /// 比较当前对象与指定对象是否相等。
    /// </summary>
    /// <param name="obj">要比较的对象。</param>
    /// <returns>为同一实例或同为 <see cref="Class"/> 且内部名相等时返回 <c>true</c>。</returns>
    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj) || obj is Class other && Equals(other);
    }

    /// <summary>
    /// 获取基于内部名的哈希码。
    /// </summary>
    /// <returns>内部名的哈希码。</returns>
    public override int GetHashCode()
    {
        return InternalName.GetHashCode();
    }

    /// <summary>
    /// 比较两个职业是否相等。
    /// </summary>
    public static bool operator ==(Class? left, Class? right)
    {
        return Equals(left, right);
    }

    /// <summary>
    /// 比较两个职业是否不相等。
    /// </summary>
    public static bool operator !=(Class? left, Class? right)
    {
        return !Equals(left, right);
    }
}