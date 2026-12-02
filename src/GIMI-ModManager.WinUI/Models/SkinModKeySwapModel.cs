using CommunityToolkit.Mvvm.ComponentModel;
using GIMI_ModManager.Core.Entities.Mods.Contract;
using GIMI_ModManager.Core.Helpers;

namespace GIMI_ModManager.WinUI.Models;

/// <summary>
/// 模组快捷键交换（KeySwap）配置的界面模型。
/// </summary>
public partial class SkinModKeySwapModel : ObservableObject, IEquatable<SkinModKeySwapModel>
{
    /// <summary>
    /// 快捷键交换配置所在的 ini 节名称。
    /// </summary>
    [ObservableProperty]
    public partial string SectionKey { get; set; } = string.Empty;

    /// <summary>
    /// 生效条件表达式。
    /// </summary>
    [ObservableProperty]
    public partial string? Condition { get; set; }

    /// <summary>
    /// 切换至下一变体的快捷键。
    /// </summary>
    [ObservableProperty]
    public partial string? ForwardHotkey { get; set; }

    /// <summary>
    /// 切换至上一变体的快捷键。
    /// </summary>
    [ObservableProperty]
    public partial string? BackwardHotkey { get; set; }

    /// <summary>
    /// 快捷键交换的类型。
    /// </summary>
    [ObservableProperty]
    public partial string? Type { get; set; }

    /// <summary>
    /// 变体数量的显示文本，未知时为 "Unknown"。
    /// </summary>
    [ObservableProperty]
    public partial string VariationsCount { get; set; } = "Unknown";

    /// <summary>
    /// 从 ini 中的快捷键交换配置创建界面模型。
    /// </summary>
    /// <param name="skinSwapSetting">ini 中的快捷键交换配置。</param>
    /// <returns>对应的界面模型。</returns>
    public static SkinModKeySwapModel FromKeySwapSettings(KeySwapSection skinSwapSetting)
    {
        return new SkinModKeySwapModel
        {
            SectionKey = skinSwapSetting.SectionName,
            ForwardHotkey = skinSwapSetting.ForwardKey,
            BackwardHotkey = skinSwapSetting.BackwardKey,
            Type = skinSwapSetting.Type,
            VariationsCount = skinSwapSetting.Variants?.ToString() ?? "Unknown"
        };
    }

    /// <summary>
    /// 批量从 ini 中的快捷键交换配置创建界面模型。
    /// </summary>
    /// <param name="skinSwapSettings">ini 中的快捷键交换配置数组。</param>
    /// <returns>对应的界面模型数组。</returns>
    public static SkinModKeySwapModel[] FromKeySwapSettings(KeySwapSection[] skinSwapSettings)
        => skinSwapSettings.Select(FromKeySwapSettings).ToArray();


    /// <summary>
    /// 比较两个快捷键交换配置是否等价。空的快捷键视为相等，但忽略节名称与变体数量。
    /// </summary>
    /// <param name="other">要比较的模型。</param>
    /// <returns>条件、前后快捷键与类型均匹配时返回 <see langword="true"/>。</returns>
    public bool Equals(SkinModKeySwapModel? other)
    {
        if (ReferenceEquals(null, other))
            return false;
        if (ReferenceEquals(this, other))
            return true;
        return Condition == other.Condition &&
               (ForwardHotkey == other.ForwardHotkey ||
                ForwardHotkey.IsNullOrEmpty() && other.ForwardHotkey.IsNullOrEmpty())
               &&
               (BackwardHotkey == other.BackwardHotkey ||
                BackwardHotkey.IsNullOrEmpty() && other.BackwardHotkey.IsNullOrEmpty()) &&
               Type == other.Type;
    }

    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj) || obj is SkinModKeySwapModel other && Equals(other);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(Condition, ForwardHotkey, BackwardHotkey, Type);
    }

    /// <summary>
    /// 供 <c>SequenceEqual</c> 等需要自定义比较器的 API 使用的相等比较器。
    /// </summary>
    public static IEqualityComparer<SkinModKeySwapModel> EqualityComparer { get; } =
        new SkinModKeySwapModelEqualityComparer();

    /// <summary>
    /// <see cref="SkinModKeySwapModel"/> 的相等比较器实现。
    /// </summary>
    public class SkinModKeySwapModelEqualityComparer : IEqualityComparer<SkinModKeySwapModel>
    {
        /// <summary>
        /// 比较两个模型是否相等。
        /// </summary>
        /// <param name="x">第一个模型。</param>
        /// <param name="y">第二个模型。</param>
        /// <returns>相等时返回 <see langword="true"/>。</returns>
        public bool Equals(SkinModKeySwapModel? x, SkinModKeySwapModel? y)
        {
            if (ReferenceEquals(x, y))
                return true;
            if (x is null || y is null)
                return false;
            return x.Equals(y);
        }

        /// <summary>
        /// 获取模型的哈希值。
        /// </summary>
        /// <param name="obj">目标模型。</param>
        /// <returns>模型自身的哈希值。</returns>
        public int GetHashCode(SkinModKeySwapModel obj)
        {
            return obj.GetHashCode();
        }
    }
}