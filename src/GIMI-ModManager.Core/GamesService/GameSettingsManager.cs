using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.Core.GamesService.Models;
using GIMI_ModManager.Core.Helpers;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GIMI_ModManager.Core.GamesService;

internal class GameSettingsManager
{
    private static readonly ILogger<GameSettingsManager> _logger =
        AppContext.GetRequiredService<ILogger<GameSettingsManager>>();

    internal string SettingsFilePath { get; }
    private readonly DirectoryInfo _settingsDirectory;
    private readonly DirectoryInfo _customImageFolder;
    internal readonly DirectoryInfo _customCharacterImageFolder;
    internal readonly DirectoryInfo _characterOverrideImageFolder;

    private const string GameServiceFileName = "GameService";
    private GameServiceRoot? _settings;

    internal GameSettingsManager(DirectoryInfo settingsDirectory)
    {
        _settingsDirectory = settingsDirectory;
        SettingsFilePath = Path.Combine(settingsDirectory.FullName, GameServiceFileName + ".json");
        _customImageFolder = new DirectoryInfo(Path.Combine(settingsDirectory.FullName, "CustomImages"));
        _customImageFolder.Create();

        _customCharacterImageFolder = new DirectoryInfo(Path.Combine(_customImageFolder.FullName, "CustomModdableObjects"));
        _customCharacterImageFolder.Create();

        _characterOverrideImageFolder = new DirectoryInfo(Path.Combine(_customImageFolder.FullName, "CharacterOverrides"));
        _characterOverrideImageFolder.Create();
    }

    internal async Task CleanupUnusedImagesAsync()
    {
        await ReadSettingsAsync(useCache: false).ConfigureAwait(false);

        var parsedImageUris = new List<Uri>();

        var overrideImagesPath = _settings.CharacterOverrides.Where(i => i.Value.Image != null).ToList();

        foreach (var (internalName, @override) in overrideImagesPath)
        {
            var image = ParseImagePath(@override.Image);
            if (image is null)
                continue;

            if (!File.Exists(image.LocalPath))
            {
                _logger.LogWarning("Image file for {InternalName} not found at {ImageFilePath}", internalName, image.LocalPath);
                continue;
            }

            parsedImageUris.Add(image);
        }

        var customCharacterImagesPath = _settings.CustomCharacters.Where(i => i.Value.Image != null).ToList();

        foreach (var (internalName, customCharacter) in customCharacterImagesPath)
        {
            var image = ParseImagePath(customCharacter.Image);
            if (image is null)
                continue;
            if (!File.Exists(image.LocalPath))
            {
                _logger.LogWarning("Image file for {InternalName} not found at {ImageFilePath}", internalName, image.LocalPath);
                continue;
            }

            parsedImageUris.Add(image);
        }


        var foundImageFiles = _customCharacterImageFolder.GetFiles().Concat(_characterOverrideImageFolder.GetFiles()).Select(p => new Uri(p.FullName));

        var unusedImages = foundImageFiles.Except(parsedImageUris).ToList();

        if (unusedImages.Count == 0)
            return;

        _logger.LogInformation("Found {UnusedImagesCount} unused images that will be deleted in AppData folder", unusedImages.Count);

        foreach (var unusedImage in unusedImages)
        {
            try
            {
                if (File.Exists(unusedImage.LocalPath))
                {
                    _logger.LogDebug("Deleting unused image file {UnusedImage}", unusedImage.LocalPath);
                    File.Delete(unusedImage.LocalPath);
                    _logger.LogInformation("Deleted unused image file {UnusedImage}", unusedImage.LocalPath);
                }
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Failed to delete unused image file {UnusedImage}", unusedImage.LocalPath);
            }
        }
    }

    [MemberNotNull(nameof(_settings))]
    internal async Task<GameServiceRoot> ReadSettingsAsync(bool useCache = true)
    {
        if (useCache && _settings != null)
            return _settings;

        // Assign before the first await so the [MemberNotNull] postcondition holds on every exit path
        _settings ??= new GameServiceRoot();

        if (!File.Exists(SettingsFilePath))
        {
            await SaveSettingsAsync().ConfigureAwait(false);
            return _settings;
        }

        try
        {
            var rootSettings =
                JsonSerializer.Deserialize<GameServiceRootUntyped>(await File.ReadAllTextAsync(SettingsFilePath)
                    .ConfigureAwait(false), Json.Options) ??
                new GameServiceRootUntyped();

            var characterOverrides = await ParseUntypedJsonAsync<JsonCharacterOverride>(rootSettings.CharacterOverrides).ConfigureAwait(false);

            var characterCategory = Category.CreateForCharacter();
            var customCharacters = await ParseUntypedJsonAsync<JsonCustomCharacter>(rootSettings.CustomModObjects[characterCategory.InternalName])
                .ConfigureAwait(false);

            var illegalCharacterNames = new List<KeyValuePair<string, JsonCustomCharacter>>();

            foreach (var customCharacterKeyValue in customCharacters)
            {
                var key = customCharacterKeyValue.Key;
                var value = customCharacterKeyValue.Value;
                if (key.IsNullOrEmpty())
                {
                    illegalCharacterNames.Add(customCharacterKeyValue);
                    continue;
                }

                var illegalCharacterKeys = Path.GetInvalidFileNameChars();

                if (key.Any(c => illegalCharacterKeys.Contains(c)))
                {
                    illegalCharacterNames.Add(customCharacterKeyValue);
                    continue;
                }
            }

            foreach (var illegalCharacterName in illegalCharacterNames)
            {
                customCharacters.Remove(illegalCharacterName.Key);
                _logger.LogWarning("Illegal character name found in settings file: {Key} | Object: {Object}", illegalCharacterName.Key,
                    JsonSerializer.Serialize(illegalCharacterName.Value, Json.Options));
            }

            _settings = new GameServiceRoot
            {
                CharacterOverrides = characterOverrides,
                CustomCharacters = customCharacters
            };
        }
        catch (Exception e)
        {
            var invalidFilePath = SettingsFilePath;
            var newInvalidFilePath = Path.Combine(_settingsDirectory.FullName, GameServiceFileName + ".json.invalid");
            _logger.LogError(e, "Failed to read settings file, renaming invalid file {InvalidFilePath} to {NewInvalidFilePath}", invalidFilePath,
                newInvalidFilePath);
            _settings = new GameServiceRoot();

            if (File.Exists(invalidFilePath))
            {
                try
                {
                    if (File.Exists(newInvalidFilePath))
                        File.Delete(newInvalidFilePath);
                    File.Move(invalidFilePath, newInvalidFilePath);
                }
                catch (Exception exception)
                {
                    _logger.LogError(exception, "Failed to rename invalid settings file {InvalidFilePath} to {NewInvalidFilePath}", invalidFilePath,
                        newInvalidFilePath);
                }
            }
        }


        return _settings;

        Task<Dictionary<string, T>> ParseUntypedJsonAsync<T>(Dictionary<string, object>? unTypedDictionary)
        {
            if (unTypedDictionary == null)
                return Task.FromResult(new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase));

            var characterOverrides = new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase);
            foreach (var (key, value) in unTypedDictionary)
            {
                if (key.IsNullOrEmpty())
                {
                    _logger.LogWarning("Empty key found in settings file");
                    continue;
                }

                try
                {
                    if (value is not JsonElement json || json.ValueKind != JsonValueKind.Object)
                    {
                        Debugger.Break();
                        _logger.LogError("Failed to parse character override for {Key}", key);
                        continue;
                    }

                    var typedJson = json.Deserialize<T>(Json.Options);

                    if (typedJson == null)
                        continue;
                    characterOverrides.Add(key, typedJson);
                }
                catch (Exception e)
                {
                    _logger.LogError(e, "Failed to parse character override for {Key}", key);
                }
            }

            return Task.FromResult(characterOverrides);
        }
    }

    private async Task SaveSettingsAsync()
    {
        if (_settings is null)
            return;

        await File.WriteAllTextAsync(SettingsFilePath, JsonSerializer.Serialize(_settings.ToJson(), Json.Options)).ConfigureAwait(false);
    }

    internal async Task SetCharacterOverrideAsync(InternalName id, Action<JsonCharacterOverride> setterAction)
    {
        var settings = await ReadSettingsAsync().ConfigureAwait(false);

        var @override = settings.CharacterOverrides.GetOrAdd(id);

        setterAction(@override);

        await SaveSettingsAsync().ConfigureAwait(false);
    }


    internal async Task<Uri?> GetCharacterImageOverrideAsync(InternalName id)
    {
        await ReadSettingsAsync().ConfigureAwait(false);

        return GetCharacterOverrideImagePath(id);
    }

    // TODO: Not happy with this, should consider reworking custom characters and overrides
    internal async Task<Uri?> SetCharacterImageOverrideAsync(InternalName id, Uri? image)
    {
        var settings = await ReadSettingsAsync().ConfigureAwait(false);

        var characterOverride = settings.CharacterOverrides.GetOrAdd(id);

        var existingImage = GetCharacterOverrideImagePath(id);

        if (image == null)
        {
            characterOverride.Image = null;
            await SaveSettingsAsync().ConfigureAwait(false);

            if (File.Exists(existingImage?.LocalPath))
                File.Delete(existingImage.LocalPath);

            return null;
        }


        var imageToCopy = new FileInfo(image.LocalPath);
        if (!imageToCopy.Exists)
            throw new InvalidOperationException("Image file does not exist");

        var destinationPath = CreateCharacterOverrideImagePath(id, imageToCopy.Extension);

        imageToCopy.CopyTo(destinationPath.LocalPath, true);


        characterOverride.Image = destinationPath.LocalPath;
        await SaveSettingsAsync().ConfigureAwait(false);

        return destinationPath;
    }

    internal async Task SetIsDisabledOverride(InternalName id, bool isDisabled)
    {
        var settings = await ReadSettingsAsync().ConfigureAwait(false);
        if (settings.CharacterOverrides.TryGetValue(id.Id, out var @override))
            @override.IsDisabled = isDisabled;

        else
            settings.CharacterOverrides.Add(id.Id, new JsonCharacterOverride() { IsDisabled = isDisabled });

        await SaveSettingsAsync().ConfigureAwait(false);
    }

    internal async Task RemoveOverride(InternalName id)
    {
        var settings = await ReadSettingsAsync().ConfigureAwait(false);

        var characterOverride = settings.CharacterOverrides.FirstOrDefault(kv => id.Equals(kv.Key)).Value;


        if (File.Exists(characterOverride?.Image))
            File.Delete(characterOverride.Image);


        settings.CharacterOverrides.Remove(id.Id);

        if (characterOverride?.IsDisabled is not null)
            settings.CharacterOverrides.Add(id.Id,
                new JsonCharacterOverride() { IsDisabled = characterOverride.IsDisabled });

        await SaveSettingsAsync().ConfigureAwait(false);
    }

    internal Uri? GetCustomCharacterImagePath(InternalName internalName)
    {
        if (_settings is null)
            return null;

        if (!_settings.CustomCharacters.TryGetValue(internalName.Id, out var @override))
            return null;

        return ParseImagePath(@override.Image);
    }


    internal Uri CreateCustomCharacterImagePath(InternalName internalName, string fileExtension)
        => new(Path.Combine(_customCharacterImageFolder.FullName, $"{internalName.Id}{fileExtension}"));

    internal Uri CreateCharacterOverrideImagePath(InternalName internalName, string fileExtension)
        => new(Path.Combine(_characterOverrideImageFolder.FullName, $"{internalName.Id}{fileExtension}"));

    internal Uri? GetCharacterOverrideImagePath(InternalName internalName)
    {
        if (_settings is null)
            return null;

        if (!_settings.CharacterOverrides.TryGetValue(internalName.Id, out var @override))
            return null;

        return ParseImagePath(@override.Image);
    }

    private Uri? ParseImagePath(string? path)
    {
        if (path.IsNullOrEmpty())
            return null;

        return Uri.TryCreate(path, UriKind.Absolute, out var uri) && uri.IsFile ? uri : null;
    }

    internal async Task AddCustomCharacterAsync(ICharacter customCharacter)
    {
        await ReadSettingsAsync().ConfigureAwait(false);

        var jsonCustomCharacter = JsonCustomCharacter.FromCharacter(customCharacter);

        _settings.CustomCharacters[customCharacter.InternalName.Id] = jsonCustomCharacter;

        await SaveSettingsAsync().ConfigureAwait(false);
    }

    internal async Task ReplaceCustomCharacterAsync(ICharacter customCharacter)
    {
        await ReadSettingsAsync().ConfigureAwait(false);

        if (!_settings.CustomCharacters.TryGetValue(customCharacter.InternalName.Id, out _))
            throw new InvalidOperationException("Character to edit not found. Try restarting JASM");


        var newJsonCustomCharacter = JsonCustomCharacter.FromCharacter(customCharacter);

        _settings.CustomCharacters[customCharacter.InternalName.Id] = newJsonCustomCharacter;

        await SaveSettingsAsync().ConfigureAwait(false);
    }

    // TODO: Not happy with this, should consider reworking custom characters and overrides
    internal async Task SetCustomCharacterImageAsync(ICharacter customCharacter, Uri? newImage)
    {
        await ReadSettingsAsync().ConfigureAwait(false);

        if (!_settings.CustomCharacters.TryGetValue(customCharacter.InternalName, out var jsonCustomCharacter))
            throw new InvalidOperationException("Character to edit not found. Try restarting JASM");


        if (customCharacter.ImageUri is null && newImage is null)
            return;

        // Remove existing image first
        {
            var existingImagePath = GetCustomCharacterImagePath(customCharacter.InternalName);

            if (existingImagePath is not null && File.Exists(existingImagePath.LocalPath))
                File.Delete(existingImagePath.LocalPath);

            jsonCustomCharacter.Image = null;
        }

        // Only delete existing image
        if (newImage == null)
        {
            customCharacter.ImageUri = null;
            await SaveSettingsAsync().ConfigureAwait(false);
            return;
        }

        // Add new image
        var newImageFile = new FileInfo(newImage.LocalPath);
        if (!newImageFile.Exists)
            throw new InvalidOperationException("Image file does not exist");

        var fileExtension = newImageFile.Extension;

        var copiedImagePath = CreateCustomCharacterImagePath(customCharacter.InternalName, fileExtension);


        var copiedFile = newImageFile.CopyTo(copiedImagePath.LocalPath, true);

        jsonCustomCharacter.Image = copiedFile.FullName;
        await SaveSettingsAsync().ConfigureAwait(false);
        customCharacter.ImageUri = copiedImagePath;
    }

    internal async Task DeleteCustomCharacterAsync(InternalName internalName)
    {
        await ReadSettingsAsync(useCache: false).ConfigureAwait(false);

        if (!_settings.CustomCharacters.Remove(internalName, out var customCharacter))
            throw new InvalidOperationException("Character to delete not found. Try restarting JASM");

        if (!customCharacter.Image.IsNullOrEmpty())
        {
            var imageFilePath = customCharacter.Image;

            if (File.Exists(imageFilePath))
                File.Delete(imageFilePath);
            else
                _logger.LogWarning("Image file for {InternalName} not found at {ImageFilePath}", internalName, imageFilePath);
        }


        await SaveSettingsAsync().ConfigureAwait(false);
    }
}

internal class GameServiceRoot
{
    public Dictionary<string, JsonCharacterOverride> CharacterOverrides { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, JsonCustomCharacter> CustomCharacters { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    internal GameServiceRootUntyped ToJson()
    {
        var characterOverrides = CharacterOverrides.ToDictionary(kv => kv.Key, kv => (object)kv.Value, comparer: StringComparer.OrdinalIgnoreCase);

        var customModObjects = new Dictionary<string, Dictionary<string, object>>
        {
            {
                Category.CreateForCharacter().InternalName,
                CustomCharacters.ToDictionary(kv => kv.Key, kv => (object)kv.Value, comparer: StringComparer.OrdinalIgnoreCase)
            }
        };


        return new GameServiceRootUntyped
        {
            CharacterOverrides = characterOverrides,
            CustomModObjects = customModObjects
        };
    }
}

internal class GameServiceRootUntyped
{
    public Dictionary<string, object> CharacterOverrides { get; set; } = new();
    public Dictionary<string, Dictionary<string, object>> CustomModObjects { get; set; } = new();
}

internal class JsonCharacterOverride
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DisplayName { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? IsDisabled { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? Keys { get; set; }

    /// <summary>
    /// Full image path
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Image { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? IsMultiMod { get; set; }
}

internal class JsonCustomCharacter
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DisplayName { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? Keys { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ReleaseDate { get; set; }

    /// <summary>
    /// Full image path
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Image { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Rarity { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Element { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Class { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? Region { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ModFilesName { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? IsMultiMod { get; set; }


    public static JsonCustomCharacter FromCharacter(ICharacter customCharacter)
    {
        var jsonCustomCharacter = new JsonCustomCharacter
        {
            DisplayName = customCharacter.DisplayName,
            Keys = customCharacter.Keys.ToArray(),
            ReleaseDate = customCharacter.ReleaseDate == null || customCharacter.ReleaseDate == DateTime.MinValue ||
                          customCharacter.ReleaseDate == DateTime.MaxValue
                ? null
                : customCharacter.ReleaseDate.Value.ToString("O"),
            Image = customCharacter.ImageUri != null ? customCharacter.ImageUri.LocalPath : null,
            Rarity = customCharacter.Rarity,
            Element = customCharacter.Element.Equals(Models.Element.NoneElement()) ? null : customCharacter.Element.InternalName.ToString(),
            Class = customCharacter.Class.Equals(Models.Class.NoneClass()) ? null : customCharacter.Class.InternalName.ToString(),
            Region = customCharacter.Regions.Count == 0 ? null : customCharacter.Regions.Select(r => r.InternalName.ToString()).ToArray(),
            ModFilesName = customCharacter.ModFilesName == "" ? null : customCharacter.ModFilesName,
            IsMultiMod = customCharacter.IsMultiMod == false ? null : customCharacter.IsMultiMod
        };

        return jsonCustomCharacter;
    }


    //[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    //public JsonCustomCharacterSkin[]? InGameSkins { get; set; }
}

//internal class JsonCustomCharacterSkin : JsonBaseNameable
//{
//    public string? ModFilesName { get; set; }

//    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
//    public string? Image { get; set; }

//    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
//    public string? ReleaseDate { get; set; }

//    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
//    public int? Rarity { get; set; }
//}