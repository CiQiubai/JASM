using GIMI_ModManager.Core.GamesService.Interfaces;
using System.Diagnostics;

namespace GIMI_ModManager.Core.GamesService.Models;

/// <summary>
/// 属性元素的实现，例如原神的元素或崩坏星穹铁道的属性。
/// </summary>
[DebuggerDisplay("{" + nameof(DisplayName) + "}")]
internal class Element : IGameElement, IEquatable<Element>
{
    /// <summary>
    /// 初始化空的元素实例。
    /// </summary>
    public Element()
    {
    }

    /// <summary>
    /// 元素的唯一内部名。
    /// </summary>
    public InternalName InternalName { get; init; } = null!;

    /// <summary>
    /// 用户可见的显示名。
    /// </summary>
    public string DisplayName { get; set; } = null!;

    /// <summary>
    /// 元素图标的 URI。
    /// </summary>
    public Uri? ImageUri { get; set; } = null;


    /// <summary>
    /// 创建内部名为 "None" 的占位元素，用于表示未设置元素。
    /// </summary>
    /// <returns>占位元素实例。</returns>
    public static IGameElement NoneElement()
    {
        return new Element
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
    /// 按内部名判断两个元素是否相等。
    /// </summary>
    /// <param name="other">要比较的元素。</param>
    /// <returns>内部名相等时返回 <c>true</c>。</returns>
    public bool Equals(Element? other)
    {
        if (other is null)
            return false;
        if (ReferenceEquals(this, other))
            return true;
        return InternalName.Equals(other.InternalName);
    }

    /// <summary>
    /// 按内部名判断与元素接口实例是否相等。
    /// </summary>
    /// <param name="other">要比较的元素。</param>
    /// <returns>内部名相等时返回 <c>true</c>。</returns>
    public bool Equals(IGameElement? other)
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
    /// <returns>为同一实例或同为 <see cref="Element"/> 且内部名相等时返回 <c>true</c>。</returns>
    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj) || obj is Element other && Equals(other);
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
    /// 比较两个元素是否相等。
    /// </summary>
    public static bool operator ==(Element? left, Element? right)
    {
        return Equals(left, right);
    }

    /// <summary>
    /// 比较两个元素是否不相等。
    /// </summary>
    public static bool operator !=(Element? left, Element? right)
    {
        return !Equals(left, right);
    }
}