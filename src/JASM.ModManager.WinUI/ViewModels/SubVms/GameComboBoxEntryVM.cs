using JASM.ModManager.Core.GamesService;

namespace JASM.ModManager.WinUI.ViewModels.SubVms;

/// <summary>
/// 游戏下拉框中的单个条目，包含游戏标识、显示名称、短名称与图标路径。
/// </summary>
/// <param name="value">该条目对应的受支持游戏枚举值。</param>
public class GameComboBoxEntryVM(SupportedGames value)
{
    /// <summary>
    /// 获取该条目对应的受支持游戏枚举值。
    /// </summary>
    public SupportedGames Value { get; } = value;

    /// <summary>
    /// 获取游戏显示名称。
    /// </summary>
    public required string GameName { get; init; }

    /// <summary>
    /// 获取游戏短名称。
    /// </summary>
    public required string GameShortName { get; init; }

    /// <summary>
    /// 获取游戏图标资源路径。
    /// </summary>
    public required Uri GameIconPath { get; init; }
}