using CommunityToolkit.Mvvm.ComponentModel;
using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.WinUI.Services.Notifications;
using System.Collections.ObjectModel;

namespace GIMI_ModManager.WinUI.Models;

/// <summary>
/// 角色总览网格中单个角色卡片的数据模型。
/// </summary>
public partial class CharacterGridItemModel : ObservableObject, IEquatable<CharacterGridItemModel>,
    IEquatable<IModdableObject>
{
    /// <summary>
    /// 该卡片对应的可模组化对象（角色）。
    /// </summary>
    [ObservableProperty]
    public partial IModdableObject Character { get; set; }

    /// <summary>
    /// 角色卡片显示的图片地址，未设置时使用占位图。
    /// </summary>
    [ObservableProperty]
    public partial Uri ImageUri { get; set; }

    /// <summary>
    /// 是否被固定在列表前列。
    /// </summary>
    [ObservableProperty]
    public partial bool IsPinned { get; set; }

    /// <summary>
    /// 是否显示警告标记。
    /// </summary>
    [ObservableProperty]
    public partial bool Warning { get; set; }

    /// <summary>
    /// 是否在总览中隐藏。
    /// </summary>
    [ObservableProperty]
    public partial bool IsHidden { get; set; }

    /// <summary>
    /// 是否存在需要提示的通知。
    /// </summary>
    [ObservableProperty]
    public partial bool Notification { get; set; }

    /// <summary>
    /// 通知对应的关注类型，用于决定显示哪种图标。
    /// </summary>
    [ObservableProperty]
    public partial AttentionType NotificationType { get; set; }

    /// <summary>
    /// 该角色下的模组总数。
    /// </summary>
    [ObservableProperty]
    public partial int ModCount { get; set; }

    /// <summary>
    /// 模组数量的显示文本，例如 "2 / 5" 表示 5 个模组中启用了 2 个。
    /// </summary>
    [ObservableProperty]
    public partial string ModCountString { get; set; } = string.Empty;

    /// <summary>
    /// 是否至少有一个模组。
    /// </summary>
    [ObservableProperty]
    public partial bool HasMods { get; set; }

    /// <summary>
    /// 是否至少有一个已启用的模组。
    /// </summary>
    [ObservableProperty]
    public partial bool HasEnabledMods { get; set; }

    /// <summary>
    /// 该角色下的模组集合。
    /// </summary>
    public ObservableCollection<CharacterModItem> Mods { get; } = new();

    /// <summary>
    /// 创建角色卡片模型。
    /// </summary>
    /// <param name="character">对应的可模组化对象（角色）。</param>
    public CharacterGridItemModel(IModdableObject character)
    {
        Character = character;
        // 角色没有图片时回退到全局占位图。
        ImageUri = character.ImageUri ?? ModModel.PlaceholderImagePath;
    }

    /// <summary>
    /// 用给定的模组集合替换当前模组列表，并重新计算模组数量相关状态。
    /// </summary>
    /// <param name="mods">该角色下的模组集合。</param>
    public void SetMods(IEnumerable<CharacterModItem> mods)
    {
        Mods.Clear();
        var enabledMods = 0;
        foreach (var mod in mods)
        {
            Mods.Add(mod);
            if (mod.IsEnabled)
                enabledMods++;
        }

        ModCount = Mods.Count;
        HasMods = ModCount > 0;
        HasEnabledMods = enabledMods > 0;

        // 全部启用时只显示总数，部分启用时显示 "已启用 / 总数"。
        if (HasEnabledMods)
            ModCountString = enabledMods == ModCount ? enabledMods.ToString() : $"{enabledMods} / {ModCount}";
        else
            ModCountString = ModCount.ToString();
    }

    /// <summary>
    /// 按角色对象比较两个卡片模型是否相等。
    /// </summary>
    /// <param name="other">要比较的卡片模型。</param>
    /// <returns>角色相同时返回 <see langword="true"/>。</returns>
    public bool Equals(CharacterGridItemModel? other)
    {
        if (ReferenceEquals(null, other))
            return false;
        if (ReferenceEquals(this, other))
            return true;
        return Character.Equals(other.Character);
    }

    /// <summary>
    /// 判断本卡片是否对应给定的可模组化对象。
    /// </summary>
    /// <param name="other">要比较的可模组化对象。</param>
    /// <returns>内部名称匹配时返回 <see langword="true"/>。</returns>
    public bool Equals(IModdableObject? other)
    {
        if (ReferenceEquals(null, other))
            return false;
        if (ReferenceEquals(this, other))
            return true;
        return Character.InternalNameEquals(other.InternalName);
    }

    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj) || obj is CharacterGridItemModel other && Equals(other);
    }

    public override int GetHashCode() => Character.GetHashCode();

    public static bool operator ==(CharacterGridItemModel? left, CharacterGridItemModel? right) => Equals(left, right);

    public static bool operator !=(CharacterGridItemModel? left, CharacterGridItemModel? right) => !Equals(left, right);


    public override string ToString()
    {
        return Character.DisplayName;
    }
}

/// <summary>
/// 角色卡片中单个模组的简要信息。
/// </summary>
/// <param name="Name">模组名称。</param>
/// <param name="IsEnabled">模组是否已启用。</param>
/// <param name="DateAdded">模组的添加时间。</param>
public record CharacterModItem(string Name, bool IsEnabled, DateTime DateAdded);