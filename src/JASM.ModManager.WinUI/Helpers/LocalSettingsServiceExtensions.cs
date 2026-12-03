using JASM.ModManager.WinUI.Models.Settings;

namespace JASM.ModManager.WinUI.Helpers;

/// <summary>
/// <see cref="ILocalSettingsService"/> 的便捷扩展方法。
/// </summary>
public static class LocalSettingsServiceExtensions
{
    /// <summary>
    /// 读取角色详情页的设置；若不存在则使用默认值创建。
    /// </summary>
    /// <param name="localSettingsService">本地设置服务。</param>
    /// <param name="scope">设置作用域，默认为应用级。</param>
    /// <returns>角色详情页设置实例。</returns>
    public static Task<CharacterDetailsSettings> ReadCharacterDetailsSettingsAsync(
        this ILocalSettingsService localSettingsService,
        SettingScope scope = SettingScope.App) =>
        localSettingsService.ReadOrCreateSettingAsync<CharacterDetailsSettings>(CharacterDetailsSettings.Key,
            scope);
}