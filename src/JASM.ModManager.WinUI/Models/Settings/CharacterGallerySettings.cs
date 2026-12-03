using System.Text.Json.Serialization;

namespace JASM.ModManager.WinUI.Models.Settings;

/// <summary>
/// 角色图库页的持久化设置。
/// </summary>
public class CharacterGallerySettings
{
    /// <summary>
    /// 该设置在设置存储中使用的键。
    /// </summary>
    [JsonIgnore]
    public const string Key = "CharacterGallerySettings";

    /// <summary>
    /// 图库项目的行高。
    /// </summary>
    public int ItemHeight { get; set; } = 300;

    /// <summary>
    /// 图库项目的期望宽度。
    /// </summary>
    public int ItemDesiredWidth { get; set; } = 500;

    /// <summary>
    /// 是否启用单选模式。
    /// </summary>
    public bool IsSingleSelection { get; set; } = true;

    /// <summary>
    /// 导航窗格是否处于展开状态。
    /// </summary>
    public bool IsNavPaneOpen { get; set; } = false;

    /// <summary>
    /// 删除时是否弹出确认对话框。
    /// </summary>
    public bool CanDeleteDialogPrompt { get; set; } = true;

    /// <summary>
    /// 是否按降序排序。
    /// </summary>
    public bool SortByDescending { get; set; } = false;

    /// <summary>
    /// 上次使用的排序方式。
    /// </summary>
    public string? SortingMethod { get; set; }
}