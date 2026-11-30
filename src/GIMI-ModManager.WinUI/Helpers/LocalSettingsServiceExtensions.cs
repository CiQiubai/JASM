using GIMI_ModManager.WinUI.Models.Settings;

namespace GIMI_ModManager.WinUI.Helpers;

public static class LocalSettingsServiceExtensions
{
    public static Task<CharacterDetailsSettings> ReadCharacterDetailsSettingsAsync(
        this ILocalSettingsService localSettingsService,
        SettingScope scope = SettingScope.App) =>
        localSettingsService.ReadOrCreateSettingAsync<CharacterDetailsSettings>(CharacterDetailsSettings.Key,
            scope);
}