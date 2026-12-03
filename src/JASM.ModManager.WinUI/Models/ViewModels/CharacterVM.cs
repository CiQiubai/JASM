using CommunityToolkit.Mvvm.ComponentModel;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.Helpers;
using System.Collections.ObjectModel;

namespace JASM.ModManager.WinUI.Models.ViewModels;

/// <summary>
/// 角色信息的视图模型，用于界面展示角色的名称、图片、稀有度等属性及其皮肤列表。
/// </summary>
public partial class CharacterVM : ObservableObject, IEquatable<CharacterVM>
{
    /// <summary>
    /// 角色缺少图片时使用的占位图地址。
    /// </summary>
    public static Uri PlaceholderImagePath => PlaceholderImage.Uri;

    /// <summary>
    /// 角色的内部名称。
    /// </summary>
    public string InternalName { get; private set; } = string.Empty;


    /// <summary>
    /// 角色的显示名称。
    /// </summary>
    [ObservableProperty]
    public partial string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// 角色的别名/搜索关键词集合。
    /// </summary>
    [ObservableProperty]
    public partial ObservableCollection<string> Keys { get; set; } = new();

    /// <summary>
    /// 角色上线日期；未知时为 <see cref="DateTime.MinValue"/>。
    /// </summary>
    public DateTime ReleaseDate { get; set; } = DateTime.MinValue;

    /// <summary>
    /// 角色图片地址，默认为占位图。
    /// </summary>
    [ObservableProperty]
    public partial Uri ImageUri { get; set; } = PlaceholderImagePath;

    /// <summary>
    /// 角色稀有度；-1 表示未指定。
    /// </summary>
    public int Rarity { get; set; } = -1;

    /// <summary>
    /// 角色元素（如元素类型）的显示名称。
    /// </summary>
    public string Element { get; set; } = string.Empty;

    /// <summary>
    /// 角色职业/武器类型的显示名称。
    /// </summary>
    public string Class { get; set; } = string.Empty;

    /// <summary>
    /// 角色所属地区（可能多个）的显示名称。
    /// </summary>
    public string[] Region { get; set; } = Array.Empty<string>();

    /// <summary>
    /// 角色的游戏内皮肤列表。
    /// </summary>
    public ObservableCollection<SkinVM> InGameSkins { get; set; } = new();


    /// <summary>
    /// 从游戏角色信息创建视图模型。
    /// </summary>
    /// <param name="character">游戏角色接口实例。</param>
    /// <returns>对应的角色视图模型。</returns>
    public static CharacterVM FromCharacter(ICharacter character)
    {
        var model = new CharacterVM
        {
            InternalName = character.InternalName,
            DisplayName = character.DisplayName,
            // 未提供上线日期时使用最大值，使其在按日期排序时排在最后。
            ReleaseDate = character.ReleaseDate ?? DateTime.MaxValue,
            ImageUri = character.ImageUri ?? PlaceholderImagePath,
            Rarity = character.Rarity,
            Element = character.Element.DisplayName,
            Class = character.Class.DisplayName,
            Region = character.Regions.Select(x => x.DisplayName).ToArray(),
            InGameSkins = new ObservableCollection<SkinVM>(character.Skins.Select(SkinVM.FromSkin))
        };

        character.Keys.ForEach(key => model.Keys.Add(key));

        return model;
    }

    /// <summary>
    /// 创建空的角色视图模型。
    /// </summary>
    public CharacterVM()
    {
    }

    /// <summary>
    /// 批量从游戏角色信息创建视图模型。
    /// </summary>
    /// <param name="character">游戏角色接口集合。</param>
    /// <returns>角色视图模型序列。</returns>
    public static IEnumerable<CharacterVM> FromCharacters(IEnumerable<ICharacter> character)
    {
        return character.Select(FromCharacter);
    }

    /// <summary>
    /// 按内部名称（忽略大小写）判断两个角色视图模型是否相等。
    /// </summary>
    /// <param name="other">要比较的角色视图模型。</param>
    /// <returns>内部名称相同时返回 <see langword="true"/>。</returns>
    public bool Equals(CharacterVM? other)
    {
        if (ReferenceEquals(null, other))
            return false;
        if (ReferenceEquals(this, other))
            return true;
        return string.Equals(InternalName, other.InternalName, StringComparison.OrdinalIgnoreCase);
    }

    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj) || obj is CharacterVM other && Equals(other);
    }

    public override int GetHashCode()
    {
        return StringComparer.OrdinalIgnoreCase.GetHashCode(InternalName);
    }

    public static bool operator ==(CharacterVM? left, CharacterVM? right)
    {
        return Equals(left, right);
    }

    public static bool operator !=(CharacterVM? left, CharacterVM? right)
    {
        return !Equals(left, right);
    }
}

/// <summary>
/// 角色皮肤信息的视图模型。
/// </summary>
public partial class SkinVM : ObservableObject
{
    /// <summary>
    /// 皮肤缺少图片时使用的占位图地址。
    /// </summary>
    public static Uri PlaceholderImagePath => PlaceholderImage.Uri;

    /// <summary>
    /// 皮肤的内部名称。
    /// </summary>
    public string InternalName { get; init; } = string.Empty;

    /// <summary>
    /// 皮肤的显示名称。
    /// </summary>
    [ObservableProperty]
    public partial string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// 该皮肤对应模组文件的前缀。
    /// </summary>
    [ObservableProperty]
    public partial string ModFilesPrefix { get; set; } = string.Empty;

    /// <summary>
    /// 皮肤图片地址，默认为占位图。
    /// </summary>
    [ObservableProperty]
    public partial Uri ImageUri { get; set; } = PlaceholderImagePath;

    /// <summary>
    /// 是否为角色的默认皮肤。
    /// </summary>
    public bool IsDefault { get; private set; }

    /// <summary>
    /// 从游戏角色皮肤创建视图模型；图片按皮肤、角色、占位图的顺序回退。
    /// </summary>
    /// <param name="skin">游戏角色皮肤。</param>
    /// <returns>对应的皮肤视图模型。</returns>
    public static SkinVM FromSkin(ICharacterSkin skin)
    {
        var imageUri = skin.ImageUri ?? skin.Character.ImageUri ?? PlaceholderImagePath;


        return new SkinVM
        {
            DisplayName = skin.DisplayName,
            ModFilesPrefix = skin.ModFilesName,
            InternalName = skin.InternalName,
            ImageUri = imageUri,
            IsDefault = skin.IsDefault
        };
    }

    /// <summary>
    /// 批量从游戏角色皮肤创建视图模型。
    /// </summary>
    /// <param name="skins">游戏角色皮肤集合。</param>
    /// <returns>皮肤视图模型序列。</returns>
    public static IEnumerable<SkinVM> FromSkin(IEnumerable<ICharacterSkin> skins)
    {
        return skins.Select(FromSkin);
    }

    /// <summary>
    /// 创建空的皮肤视图模型。
    /// </summary>
    public SkinVM()
    {
    }

    /// <summary>
    /// 按内部名称判断两个皮肤视图模型是否相等。
    /// </summary>
    /// <param name="other">要比较的皮肤视图模型。</param>
    /// <returns>内部名称匹配时返回 <see langword="true"/>。</returns>
    public bool InternalNameEquals(SkinVM? other)
    {
        if (ReferenceEquals(null, other))
            return false;
        if (ReferenceEquals(this, other))
            return true;
        return InternalNameEquals(other.InternalName);
    }


    /// <summary>
    /// 按内部名称判断当前皮肤是否与给定名称匹配（忽略大小写，并兼容默认皮肤前缀的差异）。
    /// </summary>
    /// <param name="other">要比较的内部名称。</param>
    /// <returns>名称匹配时返回 <see langword="true"/>。</returns>
    public bool InternalNameEquals(string? other)
    {
        if (ReferenceEquals(null, other))
            return false;
        if (ReferenceEquals(this, other))
            return true;

        // 还需要兼容默认前缀的情况：旧版本模组管理器在内部名称中不带该前缀。
        return string.Equals(InternalName, other,
                   StringComparison.OrdinalIgnoreCase)
               ||
               string.Equals(InternalName, other.Replace("Default_", "", StringComparison.OrdinalIgnoreCase),
                   StringComparison.OrdinalIgnoreCase)
               || string.Equals(InternalName, "Default_" + other,
                   StringComparison.OrdinalIgnoreCase);
    }
}