namespace GIMI_ModManager.Core.Contracts.Services;

/// <summary>
/// 设置的存储作用域。
/// </summary>
public enum SettingScope
{
    /// <summary>
    /// 作用于整个应用程序的设置。
    /// </summary>
    App,

    /// <summary>
    /// 仅作用于当前游戏配置的设置。
    /// </summary>
    Game
}
