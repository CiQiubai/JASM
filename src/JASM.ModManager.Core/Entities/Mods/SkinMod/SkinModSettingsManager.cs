using JASM.ModManager.Core.Contracts.Entities;
using JASM.ModManager.Core.Contracts.Results;
using JASM.ModManager.Core.Entities.Mods.Contract;
using JASM.ModManager.Core.Entities.Mods.Exceptions;
using JASM.ModManager.Core.Entities.Mods.FileModels;
using JASM.ModManager.Core.Entities.Mods.Helpers;
using JASM.ModManager.Core.Helpers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using JsonSerializer = System.Text.Json.JsonSerializer;

namespace JASM.ModManager.Core.Entities.Mods.SkinMod;

/// <summary>
/// 模组设置文件的读写管理器，负责加载、缓存与保存 <c>.JASM_ModConfig.json</c>。
/// </summary>
public class SkinModSettingsManager
{
    private readonly ISkinMod _skinMod;
    private readonly IReadOnlyCollection<string> _supportedImageExtensions = Constants.SupportedImageExtensions;
    private readonly string _configFileName = Constants.ModConfigFileName;
    private const string ImageName = ".JASM_Cover";

    private string SettingsFilePath => Path.Combine(_skinMod.FullPath, _configFileName);

    private ModSettings? _settings;

    /// <summary>
    /// 已加载的设置中是否记录了合并 ini 路径。
    /// </summary>
    public bool HasMergedIni => _settings?.MergedIniPath is not null;

    private static readonly JsonSerializerOptions _serializerOptions = new()
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true
    };

    private readonly ILogger<SkinModSettingsManager> _logger;
    private readonly TimeProvider _timeProvider;


    /// <summary>
    /// 为指定模组创建设置管理器。
    /// </summary>
    /// <param name="skinMod">所属模组。</param>
    /// <param name="logger">日志记录器，可选。</param>
    /// <param name="timeProvider">时间提供器，用于测试时替换系统时间。</param>
    internal SkinModSettingsManager(ISkinMod skinMod, ILogger<SkinModSettingsManager>? logger = null,
        TimeProvider? timeProvider = null)
    {
        _skinMod = skinMod;
        _logger = logger ?? NullLogger<SkinModSettingsManager>.Instance;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }


    // 初始化设置：若文件已存在则补齐缺失字段，否则创建新的设置文件。
    // 返回模组 ID。
    internal async Task<Guid> InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (File.Exists(SettingsFilePath))
        {
            var modSettings = await ReadSettingsAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
            var updateSettings = false;

            if (modSettings.Id == Guid.Empty)
            {
                modSettings.Id = Guid.NewGuid();
                updateSettings = true;
            }

            if (modSettings.DateAdded is null)
            {
                modSettings.DateAdded = _timeProvider.GetLocalNow().DateTime;
                updateSettings = true;
            }

            // 预览图文件已丢失时清除记录，并尝试重新检测。
            if (modSettings.ImagePath is not null && !File.Exists(modSettings.ImagePath.LocalPath))
            {
                modSettings.ImagePath = null;
                updateSettings = true;
            }

            if (modSettings.ImagePath is null)
            {
                var images = SkinModHelpers.DetectModPreviewImages(_skinMod.FullPath);
                if (images.Length != 0)
                {
                    modSettings.ImagePath = images.FirstOrDefault();
                    updateSettings = true;
                }
            }


            if (updateSettings)
                await SaveSettingsAsync(modSettings, cancellationToken: cancellationToken).ConfigureAwait(false);

            return modSettings.Id;
        }

        var newId = Guid.NewGuid();

        var image = SkinModHelpers.DetectModPreviewImages(_skinMod.FullPath).FirstOrDefault();

        var settings = new JsonModSettings()
        {
            Id = newId.ToString(),
            ImagePath = image?.LocalPath,
            DateAdded = _timeProvider.GetLocalNow().DateTime.ToString(CultureInfo.CurrentCulture)
        };
        var json = JsonSerializer.Serialize(settings, _serializerOptions);

        await File.WriteAllTextAsync(SettingsFilePath, json, cancellationToken).ConfigureAwait(false);
        await ReadSettingsAsync(cancellationToken: cancellationToken).ConfigureAwait(false);

        return newId;
    }

    // 清空内存中的设置缓存。
    internal void ClearSettings() => _settings = null;


    /// <summary>
    /// 从指定完整路径读取设置文件（不缓存）。
    /// 文件不存在或不是 JSON 文件时抛出异常。
    /// </summary>
    /// <param name="fullPath">设置文件的完整路径。</param>
    public static async Task<ModSettings> ReadSettingsAsync(string fullPath)
    {
        if (!File.Exists(fullPath))
            throw new ModSettingsNotFoundException($"Settings file not found. Path: {fullPath}");
        if (Path.GetExtension(fullPath) != ".json")
            throw new InvalidOperationException($"Settings file is not a json file. Path: {fullPath}");

        var json = await File.ReadAllTextAsync(fullPath).ConfigureAwait(false);

        var settings = InternalReadSettings(null, json);
        return settings;
    }

    /// <summary>
    /// 读取当前模组的设置文件。
    /// </summary>
    /// <param name="useCache">为 <c>true</c> 且已有缓存时直接返回缓存。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <exception cref="ModSettingsNotFoundException">设置文件或目录不存在。</exception>
    public async Task<ModSettings> ReadSettingsAsync(bool useCache = false,
        CancellationToken cancellationToken = default)
    {
        if (useCache && _settings is not null)
            return _settings;

        try
        {
            var stream = File.OpenRead(SettingsFilePath);
            await using (stream.ConfigureAwait(false))
            {
                _settings = await InternalReadSettingsAsync(_skinMod, stream, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (FileNotFoundException e)
        {
            throw new ModSettingsNotFoundException($"Mod Settings file not found. Path: {SettingsFilePath}", e);
        }
        catch (DirectoryNotFoundException e)
        {
            throw new ModSettingsNotFoundException($"Mod Settings file not found. Path: {SettingsFilePath}", e);
        }

        return _settings;
    }

    private static async Task<ModSettings> InternalReadSettingsAsync(ISkinMod? skinMod, Stream json, CancellationToken cancellationToken = default)
    {
        var settings = await JsonSerializer.DeserializeAsync<JsonModSettings>(json, _serializerOptions, cancellationToken).ConfigureAwait(false);

        if (settings is null)
            throw new JsonException("Failed to deserialize settings file. Return value is null");

        var modSettings = ModSettings.FromJsonSkinSettings(skinMod, settings);

        return modSettings;
    }

    private static ModSettings InternalReadSettings(ISkinMod? skinMod, string json)
    {
        var settings = JsonSerializer.Deserialize<JsonModSettings>(json, _serializerOptions);

        if (settings is null)
            throw new JsonException("Failed to deserialize settings file. Return value is null");

        var modSettings = ModSettings.FromJsonSkinSettings(skinMod, settings);

        return modSettings;
    }

    private Task SaveSettingsAsync(JsonModSettings settings, CancellationToken cancellationToken = default)
    {
        var json = JsonSerializer.Serialize(settings, _serializerOptions);
        return File.WriteAllTextAsync(SettingsFilePath, json, cancellationToken);
    }


    /// <summary>
    /// 保存模组设置。
    /// 预览图不在模组目录内时会先复制到模组目录；合并 ini 路径无效时会被清除。
    /// </summary>
    /// <param name="modSettings">要保存的设置。</param>
    /// <param name="options">保存选项，如是否删除旧预览图。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task SaveSettingsAsync(ModSettings modSettings, SaveSettingsOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        if (modSettings.ImagePath is not null && !SkinModHelpers.IsInModFolder(_skinMod, modSettings.ImagePath))
        {
            await CopyAndSetModImage(modSettings, modSettings.ImagePath, options?.DeleteOldImage ?? true,
                    cancellationToken)
                .ConfigureAwait(false);
        }

        if (modSettings.MergedIniPath is not null &&
            (!SkinModHelpers.IsInModFolder(_skinMod, modSettings.MergedIniPath) ||
             !File.Exists(modSettings.MergedIniPath.LocalPath)))
        {
            modSettings.MergedIniPath = null;
        }


        if (modSettings.ImagePath is null)
        {
            var oldSettings = _settings ?? await ReadSettingsAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
            if ((options?.DeleteOldImage ?? true) && IsJasmImageFile(oldSettings.ImagePath))
                DeleteOldImage(oldSettings.ImagePath);
        }


        var jsonSkinSettings = modSettings.ToJsonSkinSettings(_skinMod);
        await SaveSettingsAsync(jsonSkinSettings, cancellationToken).ConfigureAwait(false);
        _settings = modSettings;
    }

    /// <summary>
    /// 获取已缓存的设置；尚未加载时返回未找到错误。
    /// </summary>
    public LegacyModSettingsResult GetSettingsLegacy()
    {
        if (_settings is null)
            return new JasmError.NotFound("Mod settings not loaded");

        return _settings;
    }

    private async Task CopyAndSetModImage(ModSettings modSettings, Uri imagePath, bool deleteOldImage = true,
        CancellationToken cancellationToken = default)
    {
        // TODO: If you're saving a modified cached modSettings after the mod has been toggled enabled/disabled, imagePath.LocalPath won't exist
        var oldModSettings = _settings ?? await ReadSettingsAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        if (!File.Exists(imagePath.LocalPath))
            throw new FileNotFoundException("Image file not found.", imagePath.LocalPath);

        if (deleteOldImage && IsJasmImageFile(oldModSettings.ImagePath))
            DeleteOldImage(oldModSettings.ImagePath);


        var newImageFileName = ImageName + Path.GetExtension(imagePath.LocalPath);
        var newImagePath = Path.Combine(_skinMod.FullPath, newImageFileName);

        File.Copy(imagePath.LocalPath, newImagePath, true);
        modSettings.ImagePath = new Uri(newImagePath);
    }

    private bool IsJasmImageFile(Uri? imagePath)
    {
        if (imagePath is null)
            return false;

        if (!imagePath.IsFile)
            return false;

        var fsPath = imagePath.LocalPath;

        return Path.GetFileName(fsPath).StartsWith(ImageName, StringComparison.OrdinalIgnoreCase)
               && SkinModHelpers.IsInModFolder(_skinMod, imagePath);
    }

    private static void DeleteOldImage(Uri? oldImageUri)
    {
        if (oldImageUri is null || !File.Exists(oldImageUri.LocalPath))
            return;

        File.Delete(oldImageUri.LocalPath);
    }


    /// <summary>
    /// 更新最后一次检查时间并立即保存。
    /// </summary>
    /// <param name="dateTime">检查时间。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task SetLastCheckedTimeAsync(DateTime dateTime, CancellationToken cancellationToken = default)
    {
        var settings = _settings ?? await ReadSettingsAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        settings.LastChecked = dateTime;

        await SaveSettingsAsync(settings, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 尝试获取已缓存的设置，不触发磁盘读取。
    /// </summary>
    /// <param name="modSettings">已缓存的设置；未加载时为 <c>null</c>。</param>
    /// <returns>存在缓存时返回 <c>true</c>。</returns>
    public bool TryGetSettings([NotNullWhen(true)] out ModSettings? modSettings)
    {
        modSettings = _settings;
        return modSettings is not null;
    }

    /// <summary>
    /// <see cref="ReadSettingsAsync(bool, CancellationToken)"/> 的包装方法：失败时返回 <c>null</c> 而不抛出异常。
    /// </summary>
    public async Task<ModSettings?> TryReadSettingsAsync(bool useCache = false,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await ReadSettingsAsync(useCache, cancellationToken).ConfigureAwait(false);
        }
        catch (ModSettingsNotFoundException)
        {
            return null;
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to read mod settings file. Path: {Path}", SettingsFilePath);
        }

        return null;
    }
}

/// <summary>
/// 保存模组设置时的可选行为。
/// </summary>
public class SaveSettingsOptions
{
    /// <summary>
    /// 是否删除旧的 JASM 预览图，默认为 <c>true</c>。
    /// </summary>
    public bool DeleteOldImage { get; set; } = true;
}