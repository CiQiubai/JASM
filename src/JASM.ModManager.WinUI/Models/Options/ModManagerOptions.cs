using System.Text.Json.Serialization;

namespace JASM.ModManager.WinUI.Models.Options;

/// <summary>
/// 模组管理器的核心路径与行为配置。
/// </summary>
public class ModManagerOptions
{
    /// <summary>
    /// 配置节名称。
    /// </summary>
    [JsonIgnore]
    public const string Section = "ModManagerOptions";

    /// <summary>
    /// GIMI 根目录路径。
    /// </summary>
    public string? GimiRootFolderPath { get; set; }

    /// <summary>
    /// 已启用模组所在目录路径。
    /// </summary>
    public string? ModsFolderPath { get; set; }

    /// <summary>
    /// 已卸载（未启用）模组所在目录路径。
    /// </summary>
    public string? UnloadedModsFolderPath { get; set; }

    /// <summary>
    /// 是否把角色皮肤当作独立角色处理。
    /// </summary>
    public bool CharacterSkinsAsCharacters { get; set; }
}