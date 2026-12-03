using JASM.ModManager.Core.GamesService.Interfaces;
using System.Diagnostics;

namespace JASM.ModManager.Core.GamesService.Models;

/// <summary>
/// 地区的具体实现。
/// </summary>
[DebuggerDisplay("{" + nameof(DisplayName) + "}")]
internal class Region : IRegion
{
    /// <summary>
    /// 创建地区实例。
    /// </summary>
    /// <param name="internalName">地区内部名。</param>
    /// <param name="displayName">用户可见的显示名。</param>
    public Region(string internalName, string displayName)
    {
        InternalName = new InternalName(internalName);
        DisplayName = displayName;
    }

    /// <summary>
    /// 地区的唯一内部名。
    /// </summary>
    public InternalName InternalName { get; init; }

    /// <summary>
    /// 用户可见的显示名。
    /// </summary>
    public string DisplayName { get; set; }

    /// <summary>
    /// 按内部名判断与可命名对象是否相等。
    /// </summary>
    /// <param name="other">要比较的对象。</param>
    /// <returns>内部名相等时返回 <c>true</c>。</returns>
    public bool Equals(INameable? other) => InternalName.DefaultEquatable(this, other);
}