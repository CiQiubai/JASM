using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.Helpers;
using System.Text.Json;

namespace JASM.ModManager.Core.Services;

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

    private volatile bool _isInitialized;

    // 串行化初始化，避免并发首次访问时重复读盘并互相覆盖缓存。
    private readonly SemaphoreSlim _initializeLock = new(1, 1);

    // 串行化“改字典 + 序列化 + 写盘”，避免并发保存时序列化到一半的字典或旧快照覆盖新快照。
    private readonly SemaphoreSlim _saveLock = new(1, 1);

    // 保护两个内存字典的读写（Dictionary 不是线程安全的）。
    private readonly Lock _settingsLock = new();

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

        await _initializeLock.WaitAsync().ConfigureAwait(false);
        try
        {
            // 双重检查：等待锁期间可能已被其他调用方完成初始化。
            if (_isInitialized)
                return;

            var appFolder = _jasmApplicationDataFolder;
            var appFile = _appScopedSettingsFile;
            var gameFolder = _applicationDataFolder;
            var gameFile = _localSettingsFile;

            // IFileService.Read 对缺失文件返回空实例，IFileService.Save 会自动创建目录，
            // 因此本类无需直接访问 File/Directory。
            // 两个设置文件互不依赖，可并行读取（原实现先启动 app 任务、再 await game 任务，
            // 在 game 读取较慢时白白拖长了总耗时）。
            var readAppSettingsTask = Task.Run(() =>
                _fileService.Read<Dictionary<string, string>>(appFolder, appFile));
            var readGameSettingsTask = Task.Run(() =>
                _fileService.Read<Dictionary<string, string>>(gameFolder, gameFile));

            await Task.WhenAll(readAppSettingsTask, readGameSettingsTask).ConfigureAwait(false);

            lock (_settingsLock)
            {
                _appScopedSettings = readAppSettingsTask.Result;
                _gameScopedSettings = readGameSettingsTask.Result;
                _isInitialized = true;
            }
        }
        finally
        {
            _initializeLock.Release();
        }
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

        lock (_settingsLock)
        {
            _applicationDataFolder = GetDataFolderPath(folderName);

            // 目录已变化，清空缓存并标记为未初始化，下次读取时重新从磁盘加载。
            _isInitialized = false;
            _gameScopedSettings = new Dictionary<string, string>();
        }
    }

    /// <summary>
    /// 异步读取指定键的设置；不存在时返回默认值。
    /// </summary>
    /// <param name="key">设置键。</param>
    /// <param name="settingScope">读取作用域，默认为游戏级。</param>
    public async Task<T?> ReadSettingAsync<T>(string key, SettingScope settingScope = SettingScope.Game)
    {
        await InitializeAsync().ConfigureAwait(false);

        bool found;
        string? obj;

        lock (_settingsLock)
        {
            var settings = GetSettings(settingScope);
            found = settings.TryGetValue(key, out obj);
        }

        return found ? Json.ToObject<T>(obj!) : default;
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
        await InitializeAsync().ConfigureAwait(false);

        // 同一文件存在并发写入时，先序列化再各自落盘会出现“旧快照覆盖新快照”，因此整体串行化。
        await _saveLock.WaitAsync().ConfigureAwait(false);
        try
        {
            string json;
            string folderPath;
            string fileName;

            // 字典修改与序列化必须在同一把锁内完成，
            // 否则并发保存可能序列化到一半的字典（抛 InvalidOperationException 或写坏 JSON）。
            lock (_settingsLock)
            {
                var settings = GetSettings(settingScope);
                settings[key] = Json.Stringify(value);
                json = Json.Stringify(settings);

                folderPath = settingScope == SettingScope.App ? _jasmApplicationDataFolder : _applicationDataFolder;
                fileName = settingScope == SettingScope.App ? _appScopedSettingsFile : _localSettingsFile;
            }

            await Task.Run(() => _fileService.Save(folderPath, fileName, json)).ConfigureAwait(false);
        }
        finally
        {
            _saveLock.Release();
        }
    }

    /// <summary>
    /// 同步读取指定键的设置；不存在时返回默认值。
    /// </summary>
    /// <param name="key">设置键。</param>
    /// <param name="settingScope">读取作用域，默认为游戏级。</param>
    public T? ReadSetting<T>(string key, SettingScope settingScope = SettingScope.Game)
    {
        string? obj;

        lock (_settingsLock)
        {
            var settings = GetSettings(settingScope);
            if (!settings.TryGetValue(key, out obj))
                return default;
        }

        return JsonSerializer.Deserialize<T>(obj, Json.Options);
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
