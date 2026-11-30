namespace GIMI_ModManager.Core.Contracts.Services;

/// <summary>
/// JSON-backed key/value settings store. Lives in Core so it can be exercised without a host or a
/// real user profile; the WinUI layer only supplies the folder layout through
/// <see cref="Services.LocalSettingsServiceOptions"/>.
/// </summary>
public interface ILocalSettingsService
{
    /// <summary>
    /// JASM/ folder
    /// </summary>
    public string GameScopedSettingsLocation { get; }

    /// <summary>
    /// JASM/ApplicationData_Genshin
    /// </summary>
    public string ApplicationDataFolder { get; }

    public void SetApplicationDataFolderName(string folderName);

    public Task<T?> ReadSettingAsync<T>(string key, SettingScope settingScope = SettingScope.Game);

    public Task<T> ReadOrCreateSettingAsync<T>(string key, SettingScope settingScope = SettingScope.Game)
        where T : new();

    public Task SaveSettingAsync<T>(string key, T value, SettingScope settingScope = SettingScope.Game)
        where T : notnull;

    public T? ReadSetting<T>(string key, SettingScope settingScope = SettingScope.Game);
}
