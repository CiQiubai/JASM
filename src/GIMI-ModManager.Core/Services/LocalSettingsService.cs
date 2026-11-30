using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.Helpers;
using System.Text.Json;

namespace GIMI_ModManager.Core.Services;

public class LocalSettingsService : ILocalSettingsService
{
    private const string DefaultApplicationDataFolder = "ApplicationData";
    private const string DefaultLocalSettingsFileName = "LocalSettings.json";
    private const string DefaultAppScopedSettingsFileName = "LocalAppSettings.json";

    private readonly IFileService _fileService;

    /// <summary>
    /// JASM/ root folder, supplied by <see cref="LocalSettingsServiceOptions"/>.
    /// </summary>
    private readonly string _jasmApplicationDataFolder;

    private readonly string _localSettingsFile = DefaultLocalSettingsFileName;
    private readonly string _appScopedSettingsFile;

    private readonly string _folderSuffix;
    private string _applicationDataFolder;

    private IDictionary<string, string> _appScopedSettings;
    private IDictionary<string, string> _gameScopedSettings;

    private bool _isInitialized;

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

    public string GameScopedSettingsLocation => Path.Combine(_applicationDataFolder, _localSettingsFile);
    public string AppScopedSettingsLocation => Path.Combine(_jasmApplicationDataFolder, _appScopedSettingsFile);

    public string ApplicationDataFolder => _applicationDataFolder;

    private string GetDataFolderPath(string folderName) =>
        Path.Combine(_jasmApplicationDataFolder, folderName) + _folderSuffix;

    private string AppendFolderSuffix(string fileName) =>
        Path.GetFileNameWithoutExtension(fileName) + _folderSuffix + Path.GetExtension(fileName);

    private async Task InitializeAsync()
    {
        if (_isInitialized)
            return;

        // IFileService.Read returns an empty instance for a missing file and IFileService.Save
        // creates the folder, so this class needs no direct File/Directory access.
        var readAppSettingsTask = Task.Run(() =>
            _fileService.Read<Dictionary<string, string>>(_jasmApplicationDataFolder, _appScopedSettingsFile));

        _gameScopedSettings = await Task.Run(() =>
            _fileService.Read<Dictionary<string, string>>(_applicationDataFolder, _localSettingsFile));

        _appScopedSettings = await readAppSettingsTask;

        _isInitialized = true;
    }

    public void SetApplicationDataFolderName(string folderName)
    {
        if (string.IsNullOrEmpty(folderName))
            throw new ArgumentException("Folder name cannot be null or empty", nameof(folderName));

        _applicationDataFolder = GetDataFolderPath(folderName);

        _isInitialized = false;
        _gameScopedSettings = new Dictionary<string, string>();
    }

    public async Task<T?> ReadSettingAsync<T>(string key, SettingScope settingScope = SettingScope.Game)
    {
        await InitializeAsync();

        var settings = GetSettings(settingScope);

        if (settings.TryGetValue(key, out var obj))
            return Json.ToObject<T>(obj);


        return default;
    }

    public async Task<T> ReadOrCreateSettingAsync<T>(string key, SettingScope settingScope = SettingScope.Game)
        where T : new()
    {
        var setting = await ReadSettingAsync<T>(key, settingScope);
        return setting ?? new T();
    }

    public async Task SaveSettingAsync<T>(string key, T value, SettingScope settingScope = SettingScope.Game)
        where T : notnull
    {
        await InitializeAsync();

        var settings = GetSettings(settingScope);

        settings[key] = Json.Stringify(value);

        var json = Json.Stringify(settings);

        var folderPath = settingScope == SettingScope.App ? _jasmApplicationDataFolder : _applicationDataFolder;

        var fileName = settingScope == SettingScope.App ? _appScopedSettingsFile : _localSettingsFile;

        await Task.Run(() => _fileService.Save(folderPath, fileName, json, serializeContent: false)).ConfigureAwait(false);
    }

    public T? ReadSetting<T>(string key, SettingScope settingScope = SettingScope.Game)
    {
        var settings = GetSettings(settingScope);

        if (settings.TryGetValue(key, out var obj))
            return JsonSerializer.Deserialize<T>(obj, Json.Options);

        return default;
    }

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
