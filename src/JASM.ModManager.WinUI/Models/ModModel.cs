using CommunityToolkit.Mvvm.ComponentModel;
using JASM.ModManager.Core.Contracts.Entities;
using JASM.ModManager.Core.Entities;
using JASM.ModManager.Core.Entities.Mods.Contract;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.Helpers;
using JASM.ModManager.WinUI.Services.Notifications;
using System.Collections.ObjectModel;

namespace JASM.ModManager.WinUI.Models;

/// <summary>
/// 界面上展示与编辑的模组数据模型，包含模组的基本信息、设置以及快捷键交换配置。
/// </summary>
public partial class ModModel : ObservableObject, IEquatable<ModModel>
{
    /// <summary>
    /// 模组的唯一标识。
    /// </summary>
    public Guid Id { get; private init; }

    /// <summary>
    /// 模组所属的可模组化对象（角色）。
    /// </summary>
    public IModdableObject Character { get; private init; }

    /// <summary>
    /// 模组是否已启用。
    /// </summary>
    [ObservableProperty]
    public partial bool IsEnabled { get; set; }

    /// <summary>
    /// 模组所在文件夹的名称（可能带有禁用前缀）。
    /// </summary>
    [ObservableProperty]
    public partial string FolderName { get; set; } = string.Empty;

    /// <summary>
    /// 模组文件夹的完整路径。
    /// </summary>
    [ObservableProperty]
    public partial string FolderPath { get; set; } = string.Empty;


    /// <summary>
    /// 模组的显示名称。
    /// </summary>
    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    /// <summary>
    /// 模组来源页面的 URL。
    /// </summary>
    [ObservableProperty]
    public partial string ModUrl { get; set; } = string.Empty;

    /// <summary>
    /// 模组版本号。
    /// </summary>
    [ObservableProperty]
    public partial string ModVersion { get; set; } = string.Empty;

    /// <summary>
    /// 模组的添加时间。
    /// </summary>
    [ObservableProperty]
    public partial DateTime DateAdded { get; set; }

    /// <summary>
    /// 模组预览图地址，未设置时使用占位图。
    /// </summary>
    [ObservableProperty]
    public partial Uri ImagePath { get; set; } = PlaceholderImagePath;

    /// <summary>
    /// 模组作者。
    /// </summary>
    [ObservableProperty]
    public partial string Author { get; set; } = string.Empty;

    /// <summary>
    /// 角色皮肤覆盖项，用于指定该模组替换的角色皮肤。
    /// </summary>
    [ObservableProperty]
    public partial string CharacterSkinOverride { get; set; } = string.Empty;

    /// <summary>
    /// 合并后的 ini 文件路径；无合并 ini 时为 <see langword="null"/>。
    /// </summary>
    [ObservableProperty]
    public partial string? ModIniPath { get; set; } = null;

    /// <summary>
    /// 是否忽略合并 ini 中的配置。
    /// </summary>
    [ObservableProperty]
    public partial bool IgnoreMergedIni { get; set; } = true;


    /// <summary>
    /// 该模组相关的通知集合。
    /// </summary>
    [ObservableProperty]
    public partial ObservableCollection<ModNotification> ModNotifications { get; set; } = new();

    /// <summary>
    /// 通用占位图地址。
    /// </summary>
    public static Uri PlaceholderImagePath => PlaceholderImage.Uri;

    /// <summary>
    /// 该模组的快捷键交换配置。
    /// </summary>
    public ObservableCollection<SkinModKeySwapModel> SkinModKeySwaps { get; set; } = new();


    /// <summary>
    /// 创建空模型，供某些 UI 组件（如设计器或模板）使用。
    /// </summary>
    public ModModel()
    {
        Id = Guid.Empty;
        Character = null!;
    }


    /// <summary>
    /// 从角色皮肤条目创建模组模型。
    /// </summary>
    /// <param name="modEntry">角色皮肤条目，包含模组、所属角色及启用状态。</param>
    /// <returns>对应的模组模型。</returns>
    public static ModModel FromMod(CharacterSkinEntry modEntry)
    {
        return FromMod(modEntry.Mod, modEntry.ModList.Character, modEntry.IsEnabled);
    }

    /// <summary>
    /// 从皮肤模组与角色信息创建模组模型，并读取其设置与快捷键交换配置。
    /// </summary>
    /// <param name="skinMod">皮肤模组。</param>
    /// <param name="character">模组所属角色。</param>
    /// <param name="isEnabled">模组是否已启用。</param>
    /// <returns>对应的模组模型。</returns>
    public static ModModel FromMod(ISkinMod skinMod, IModdableObject character, bool isEnabled)
    {
        var name = skinMod.Name;
        // 名称可能带有表示禁用状态的前缀，显示前需要去掉。
        if (!string.IsNullOrWhiteSpace(name))
            name = ModFolderHelpers.GetFolderNameWithoutDisabledPrefix(name);

        var modModel = new ModModel
        {
            Id = skinMod.Id,
            Character = character,
            Name = name,
            FolderName = skinMod.Name,
            FolderPath = skinMod.FullPath,
            IsEnabled = isEnabled
        };

        if (skinMod.Settings.GetSettingsLegacy() is ModSettings settings)
            modModel.WithModSettings(settings);

        if (skinMod.KeySwaps is not null && skinMod.KeySwaps.GetKeySwaps() is KeySwapSection[] keySwaps)
            modModel.SetKeySwaps(keySwaps);


        return modModel;
    }

    /// <summary>
    /// 使用模组设置覆盖当前模型的可编辑字段。
    /// </summary>
    /// <param name="settings">模组设置。</param>
    /// <returns>当前模型自身，便于链式调用。</returns>
    public ModModel WithModSettings(ModSettings settings)
    {
        // 仅当设置了自定义名称时才覆盖默认名称。
        if (!string.IsNullOrWhiteSpace(settings.CustomName))
            Name = settings.CustomName;

        // 设置中的可空字段统一转换为空字符串或占位值，避免界面出现 null。
        ModUrl = settings.ModUrl?.ToString() ?? string.Empty;
        ModVersion = settings.Version ?? string.Empty;
        ImagePath = settings.ImagePath ?? PlaceholderImagePath;
        Author = settings.Author ?? string.Empty;
        CharacterSkinOverride = settings.CharacterSkinOverride ?? string.Empty;
        DateAdded = settings.DateAdded ?? DateTime.MinValue;
        ModIniPath = settings.MergedIniPath?.LocalPath;
        IgnoreMergedIni = settings.IgnoreMergedIni;
        return this;
    }


    /// <summary>
    /// 用给定的快捷键交换配置替换当前集合。
    /// </summary>
    /// <param name="keySwaps">快捷键交换配置集合。</param>
    public void SetKeySwaps(IEnumerable<KeySwapSection> keySwaps)
    {
        SkinModKeySwaps.Clear();
        foreach (var keySwapModel in keySwaps)
            SkinModKeySwaps.Add(SkinModKeySwapModel.FromKeySwapSettings(keySwapModel));
    }

    public override string ToString()
    {
        return "ModModel: " + Name + " (" + Id + ")";
    }


    /// <summary>
    /// 按模组 ID 判断两个模型是否相等。
    /// </summary>
    /// <param name="other">要比较的模组模型。</param>
    /// <returns>ID 相同时返回 <see langword="true"/>。</returns>
    public bool Equals(ModModel? other)
    {
        if (ReferenceEquals(null, other))
            return false;
        if (ReferenceEquals(this, other))
            return true;
        return Id.Equals(other.Id);
    }

    public override bool Equals(object? obj)
    {
        if (ReferenceEquals(null, obj))
            return false;
        if (ReferenceEquals(this, obj))
            return true;
        if (obj.GetType() != GetType())
            return false;
        return Equals((ModModel)obj);
    }

    public override int GetHashCode()
    {
        return Id.GetHashCode();
    }


    /// <summary>
    /// 仅比较用户可编辑的设置项（名称、URL、版本、图片、作者与快捷键交换配置），
    /// 用于判断设置是否发生变化。
    /// </summary>
    /// <param name="other">要比较的模组模型。</param>
    /// <returns>设置完全相同时返回 <see langword="true"/>。</returns>
    public bool SettingsEquals(ModModel? other)
    {
        if (ReferenceEquals(null, other))
            return false;
        if (ReferenceEquals(this, other))
            return true;

        return Name == other.Name && ModUrl == other.ModUrl && ModVersion == other.ModVersion &&
               ImagePath == other.ImagePath && Author == other.Author &&
               SkinModKeySwaps.SequenceEqual(other.SkinModKeySwaps, SkinModKeySwapModel.EqualityComparer);
    }
}