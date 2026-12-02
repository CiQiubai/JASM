namespace GIMI_ModManager.Core.Contracts.Services;

/// <summary>
/// 基于 JSON 文件的键值设置存储。实现位于 Core，因此无需宿主或真实用户配置即可测试；
/// WinUI 层仅通过 <see cref="Services.LocalSettingsServiceOptions"/> 提供目录布局。
/// </summary>
public interface ILocalSettingsService
{
    /// <summary>
    /// 游戏级设置所在目录（JASM/ 文件夹）。
    /// </summary>
    public string GameScopedSettingsLocation { get; }

    /// <summary>
    /// 应用数据目录（如 JASM/ApplicationData_Genshin）。
    /// </summary>
    public string ApplicationDataFolder { get; }

    /// <summary>
    /// 设置应用数据目录的名称（用于按游戏切换配置）。
    /// </summary>
    public void SetApplicationDataFolderName(string folderName);

    /// <summary>
    /// 异步读取设置；键不存在时返回默认值。
    /// </summary>
    /// <param name="key">设置键。</param>
    /// <param name="settingScope">设置作用域，默认为游戏级。</param>
    public Task<T?> ReadSettingAsync<T>(string key, SettingScope settingScope = SettingScope.Game);

    /// <summary>
    /// 异步读取设置；不存在时创建一个新的 <typeparamref name="T"/> 实例。
    /// </summary>
    public Task<T> ReadOrCreateSettingAsync<T>(string key, SettingScope settingScope = SettingScope.Game)
        where T : new();

    /// <summary>
    /// 异步保存设置。
    /// </summary>
    public Task SaveSettingAsync<T>(string key, T value, SettingScope settingScope = SettingScope.Game)
        where T : notnull;

    /// <summary>
    /// 同步读取设置；键不存在时返回默认值。
    /// </summary>
    public T? ReadSetting<T>(string key, SettingScope settingScope = SettingScope.Game);
}
