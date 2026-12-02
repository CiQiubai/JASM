using System.Text.Json.Serialization;

namespace GIMI_ModManager.WinUI.Models.Settings;

/// <summary>
/// 角色详情页的持久化设置。
/// </summary>
public class CharacterDetailsSettings
{
    /// <summary>
    /// 该设置在设置存储中使用的键。
    /// </summary>
    [JsonIgnore]
    public const string Key = "CharacterDetailsSettings";

    /// <summary>
    /// 是否使用图库视图展示模组。
    /// </summary>
    public bool GalleryView { get; set; } = false;

    /// <summary>
    /// 是否只允许单选。
    /// </summary>
    public bool SingleSelect { get; set; }

    /// <summary>
    /// 上次使用的排序方式。
    /// </summary>
    public string? SortingMethod { get; set; }

    /// <summary>
    /// 是否按降序排序；为 <see langword="null"/> 表示尚未设置。
    /// </summary>
    public bool? SortByDescending { get; set; }

    /// <summary>
    /// 是否显示模组文件夹名称列。
    /// </summary>
    public bool ModFolderNameColumnVisible { get; set; }
}