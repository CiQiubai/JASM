using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.Helpers;
using System.Text.Json;

namespace GIMI_ModManager.Core.Services;

/// <summary>
/// 本地设置服务：以 JSON 文件形式读写应用级与游戏级的键值设置，并缓存于内存。
/// </summary>
public class LocalSettingsService : ILocalSettingsService
{
    private const string DefaultApplicationDataFolder = "ApplicationData";
    private const string DefaultLocalSettingsFileName = "LocalSettings.json";
    private const string DefaultAppScopedSettingsFileName = "LocalAppSettings.json";

    private readonly IFileService _fileService;

    /// <summary>
    /// JASM 根目录，由 <see cref="LocalSettingsServiceOptions"/> 提供。
    /// </summary>
    private readonly string _jasmApplicationDataFolder;

    private readonly string _localSettingsFile = DefaultLocalSettingsFileName;
    private readonly string _appScopedSettingsFile;

    private readonly string _folderSuffix;
    private string _applicationDataFolder;

    private IDictionary<string, string> _appScopedSettings;
    private IDictionary<string, string> _gameScopedSettings;

    private bool _isInitialized;

    /// <summary>
    /// 创建设置服务实例。
    /// </summary>
    /// <param name="fileService">用于读写设置文件的文件服务。</param>
    /// <param name="options">可选的目录布局配置，未提供时使用默认值。</param>
    public LocalSettingsService(IFileService fileService, LocalSettingsServiceOptions? options = null)
    {
        options ??= new LocalSettingsServiceOptions();

        _fileService = fileService;
        _folderSuffix = options.FolderSuffix;
        _jasmApplicationDataFolder = options.ApplicationDataRoot;

        _applicationDataFolder = GetDataFolderPath(DefaultApplicationDataFolder);
        _appScopedSettingsFile = AppendFolderSuffix(DefaultAppScopedSettingsFileName);

        _appScopedSettings = new Dictionary<string, string>();
        _gameScopedSettings = new Dictionary<string, string>();
    }

    /// <summary>游戏级设置文件的完整路径。</summary>
    public string GameScopedSettingsLocation => Path.Combine(_applicationDataFolder, _localSettingsFile);

    /// <summary>应用级设置文件的完整路径。</summary>
    public string AppScopedSettingsLocation => Path.Combine(_jasmApplicationDataFolder, _appScopedSettingsFile);

    /// <summary>当前使用的游戏数据目录。</summary>
    public string ApplicationDataFolder => _applicationDataFolder;

    private string GetDataFolderPath(string folderName) =>
        Path.Combine(_jasmApplicationDataFolder, folderName) + _folderSuffix;

    // 在文件名主干与扩展名之间插入文件夹后缀，例如 settings_Debug.json。
    private string AppendFolderSuffix(string fileName) =>
        Path.GetFileNameWithoutExtension(fileName) + _folderSuffix + Path.GetExtension(fileName);

    /// <summary>
    /// 首次使用时从磁盘加载应用级与游戏级设置到内存缓存；已初始化则直接返回。
    /// </summary>
    private async Task InitializeAsync()
    {
        if (_isInitialized)
            return;

        // IFileService.Read 对缺失文件返回空实例，IFileService.Save 会自动创建目录，
        // 因此本类无需直接访问 File/Directory。
        var readAppSettingsTask = Task.Run(() =>
            _fileService.Read<Dictionary<string, string>>(_jasmApplicationDataFolder, _appScopedSettingsFile));

        _gameScopedSettings = await Task.Run(() =>
            _fileService.Read<Dictionary<string, string>>(_applicationDataFolder, _localSettingsFile));

        _appScopedSettings = await readAppSettingsTask;

        _isInitialized = true;
    }

    /// <summary>
    /// 切换游戏数据目录名称（例如切换到不同游戏），并重置初始化状态以便重新加载设置。
    /// </summary>
    /// <param name="folderName">新的数据目录名称。</param>
    /// <exception cref="ArgumentException">目录名为空。</exception>
    public void SetApplicationDataFolderName(string folderName)
    {
        if (string.IsNullOrEmpty(folderName))
            throw new ArgumentException("Folder name cannot be null or empty", nameof(folderName));

        _applicationDataFolder = GetDataFolderPath(folderName);

        // 目录已变化，清空缓存并标记为未初始化，下次读取时重新从磁盘加载。
        _isInitialized = false;
        _gameScopedSettings = new Dictionary<string, string>();
    }

    /// <summary>
    /// 异步读取指定键的设置；不存在时返回默认值。
    /// </summary>
    /// <param name="key">设置键。</param>
    /// <param name="settingScope">读取作用域，默认为游戏级。</param>
    public async Task<T?> ReadSettingAsync<T>(string key, SettingScope settingScope = SettingScope.Game)
    {
        await InitializeAsync();

        var settings = GetSettings(settingScope);

        if (settings.TryGetValue(key, out var obj))
            return Json.ToObject<T>(obj);


        return default;
    }

    /// <summary>
    /// 异步读取指定键的设置；不存在时创建并返回新的 <typeparamref name="T"/> 实例（不写回磁盘）。
    /// </summary>
    /// <param name="key">设置键。</param>
    /// <param name="settingScope">读取作用域，默认为游戏级。</param>
    public async Task<T> ReadOrCreateSettingAsync<T>(string key, SettingScope settingScope = SettingScope.Game)
        where T : new()
    {
        var setting = await ReadSettingAsync<T>(key, settingScope);
        return setting ?? new T();
    }

    /// <summary>
    /// 异步保存设置，并立即写入对应作用域的 JSON 文件。
    /// </summary>
    /// <param name="key">设置键。</param>
    /// <param name="value">要保存的值。</param>
    /// <param name="settingScope">保存作用域，默认为游戏级。</param>
    public async Task SaveSettingAsync<T>(string key, T value, SettingScope settingScope = SettingScope.Game)
        where T : notnull
    {
        await InitializeAsync();

        var settings = GetSettings(settingScope);

        settings[key] = Json.Stringify(value);

        var json = Json.Stringify(settings);

        var folderPath = settingScope == SettingScope.App ? _jasmApplicationDataFolder : _applicationDataFolder;

        var fileName = settingScope == SettingScope.App ? _appScopedSettingsFile : _localSettingsFile;

        await Task.Run(() => _fileService.Save(folderPath, fileName, json)).ConfigureAwait(false);
    }

    /// <summary>
    /// 同步读取指定键的设置；不存在时返回默认值。
    /// </summary>
    /// <param name="key">设置键。</param>
    /// <param name="settingScope">读取作用域，默认为游戏级。</param>
    public T? ReadSetting<T>(string key, SettingScope settingScope = SettingScope.Game)
    {
        var settings = GetSettings(settingScope);

        if (settings.TryGetValue(key, out var obj))
            return JsonSerializer.Deserialize<T>(obj, Json.Options);

        return default;
    }

    /// <summary>
    /// 根据作用域返回对应的内存设置字典。
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">作用域取值非法。</exception>
    private IDictionary<string, string> GetSettings(SettingScope settingScope)
    {
        return settingScope switch
        {
            SettingScope.App => _appScopedSettings,
            SettingScope.Game => _gameScopedSettings,
            _ => throw new ArgumentOutOfRangeException(nameof(settingScope), settingScope, null)
        };
    }
}
