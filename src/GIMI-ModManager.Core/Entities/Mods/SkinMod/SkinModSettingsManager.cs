using GIMI_ModManager.Core.Contracts.Entities;
using GIMI_ModManager.Core.Contracts.Results;
using GIMI_ModManager.Core.Entities.Mods.Contract;
using GIMI_ModManager.Core.Entities.Mods.Exceptions;
using GIMI_ModManager.Core.Entities.Mods.FileModels;
using GIMI_ModManager.Core.Entities.Mods.Helpers;
using GIMI_ModManager.Core.Helpers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using JsonSerializer = System.Text.Json.JsonSerializer;

namespace GIMI_ModManager.Core.Entities.Mods.SkinMod;

public class SkinModSettingsManager
{
    private readonly ISkinMod _skinMod;
    private readonly IReadOnlyCollection<string> _supportedImageExtensions = Constants.SupportedImageExtensions;
    private readonly string _configFileName = Constants.ModConfigFileName;
    private const string ImageName = ".JASM_Cover";

    private string SettingsFilePath => Path.Combine(_skinMod.FullPath, _configFileName);

    private ModSettings? _settings;

    public bool HasMergedIni => _settings?.MergedIniPath is not null;

    private static readonly JsonSerializerOptions _serializerOptions = new()
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true
    };

    private readonly ILogger<SkinModSettingsManager> _logger;
    private readonly TimeProvider _timeProvider;


    internal SkinModSettingsManager(ISkinMod skinMod, ILogger<SkinModSettingsManager>? logger = null,
        TimeProvider? timeProvider = null)
    {
        _skinMod = skinMod;
        _logger = logger ?? NullLogger<SkinModSettingsManager>.Instance;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }


    internal async Task<Guid> InitializeAsync()
    {
        // Check if the settings file exists

        if (File.Exists(SettingsFilePath))
        {
            var modSettings = await ReadSettingsAsync().ConfigureAwait(false);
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

            if (modSettings.ImagePath is not null && !File.Exists(modSettings.ImagePath.LocalPath))
            {
                modSettings.ImagePath = null;
                updateSettings = true;
            }

            if (modSettings.ImagePath is null)
            {
                var images = SkinModHelpers.DetectModPreviewImages(_skinMod.FullPath);
                if (images.Any())
                {
                    modSettings.ImagePath = images.FirstOrDefault();
                    updateSettings = true;
                }
            }


            if (updateSettings)
                await SaveSettingsAsync(modSettings).ConfigureAwait(false);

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

        await File.WriteAllTextAsync(SettingsFilePath, json).ConfigureAwait(false);
        await ReadSettingsAsync().ConfigureAwait(false);

        return newId;
    }

    internal void ClearSettings() => _settings = null;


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

    private Task SaveSettingsAsync(JsonModSettings settings)
    {
        var json = JsonSerializer.Serialize(settings, _serializerOptions);
        return File.WriteAllTextAsync(SettingsFilePath, json);
    }


    public async Task SaveSettingsAsync(ModSettings modSettings, SaveSettingsOptions? options = null)
    {
        if (modSettings.ImagePath is not null && !SkinModHelpers.IsInModFolder(_skinMod, modSettings.ImagePath))
        {
            await CopyAndSetModImage(modSettings, modSettings.ImagePath, options?.DeleteOldImage ?? true)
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
            var oldSettings = _settings ?? await ReadSettingsAsync().ConfigureAwait(false);
            if ((options?.DeleteOldImage ?? true) && IsJasmImageFile(oldSettings.ImagePath))
                DeleteOldImage(oldSettings.ImagePath);
        }


        var jsonSkinSettings = modSettings.ToJsonSkinSettings(_skinMod);
        await SaveSettingsAsync(jsonSkinSettings).ConfigureAwait(false);
        _settings = modSettings;
    }

    public LegacyModSettingsResult GetSettingsLegacy()
    {
        if (_settings is null)
            return new JasmError.NotFound("Mod settings not loaded");

        return _settings;
    }

    private async Task CopyAndSetModImage(ModSettings modSettings, Uri imagePath, bool deleteOldImage = true)
    {
        // TODO: If you're saving a modified cached modSettings after the mod has been toggled enabled/disabled, imagePath.LocalPath won't exist
        var oldModSettings = _settings ?? await ReadSettingsAsync().ConfigureAwait(false);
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


    public async Task SetLastCheckedTimeAsync(DateTime dateTime)
    {
        var settings = _settings ?? await ReadSettingsAsync().ConfigureAwait(false);
        settings.LastChecked = dateTime;

        await SaveSettingsAsync(settings).ConfigureAwait(false);
    }

    public bool TryGetSettings([NotNullWhen(true)] out ModSettings? modSettings)
    {
        modSettings = _settings;
        return modSettings is not null;
    }

    /// <summary>
    /// This is helper wrapper function for <see cref="ReadSettingsAsync(bool, CancellationToken)"/> that returns null instead of throwing an exception.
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

public class SaveSettingsOptions
{
    public bool DeleteOldImage { get; set; } = true;
}