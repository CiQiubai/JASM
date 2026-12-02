using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.Core.GamesService.Models;
using GIMI_ModManager.Core.Helpers;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GIMI_ModManager.Core.GamesService;

/// <summary>
/// 管理 GameService.json 用户设置文件，包括角色覆盖、自定义角色与自定义图片目录。
/// </summary>
internal class GameSettingsManager
{
    private readonly ILogger<GameSettingsManager> _logger;

    /// <summary>
    /// 设置文件的完整路径。
    /// </summary>
    internal string SettingsFilePath { get; }

    private readonly DirectoryInfo _settingsDirectory;
    private readonly DirectoryInfo _customImageFolder;

    /// <summary>
    /// 自定义角色图片目录。
    /// </summary>
    internal readonly DirectoryInfo _customCharacterImageFolder;

    /// <summary>
    /// 角色覆盖图片目录。
    /// </summary>
    internal readonly DirectoryInfo _characterOverrideImageFolder;

    private const string GameServiceFileName = "GameService";
    private GameServiceRoot? _settings;

    /// <summary>
    /// 创建设置管理器，并在设置目录下初始化自定义图片子目录。
    /// </summary>
    /// <param name="settingsDirectory">本地设置目录。</param>
    /// <param name="logger">日志记录器。</param>
    internal GameSettingsManager(DirectoryInfo settingsDirectory, ILogger<GameSettingsManager> logger)
    {
        _settingsDirectory = settingsDirectory;
        _logger = logger;
        SettingsFilePath = Path.Combine(settingsDirectory.FullName, GameServiceFileName + ".json");
        _customImageFolder = new DirectoryInfo(Path.Combine(settingsDirectory.FullName, "CustomImages"));
        _customImageFolder.Create();

        _customCharacterImageFolder = new DirectoryInfo(Path.Combine(_customImageFolder.FullName, "CustomModdableObjects"));
        _customCharacterImageFolder.Create();

        _characterOverrideImageFolder = new DirectoryInfo(Path.Combine(_customImageFolder.FullName, "CharacterOverrides"));
        _characterOverrideImageFolder.Create();
    }

    /// <summary>
    /// 删除自定义图片目录中未被设置文件引用的图片文件。
    /// </summary>
    internal async Task CleanupUnusedImagesAsync()
    {
        await ReadSettingsAsync(useCache: false).ConfigureAwait(false);

        var parsedImageUris = new List<Uri>();

        // 收集所有仍被角色覆盖引用的图片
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


        // 目录中存在但未被引用的图片即为可删除的冗余文件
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

    /// <summary>
    /// 读取设置文件。文件不存在时创建默认设置；内容无法解析时重命名为 .json.invalid 并回退为默认设置。
    /// </summary>
    /// <param name="useCache">为 <c>true</c> 时优先返回已缓存的设置。</param>
    /// <returns>已解析的设置根对象。</returns>
    [MemberNotNull(nameof(_settings))]
    internal async Task<GameServiceRoot> ReadSettingsAsync(bool useCache = true)
    {
        if (useCache && _settings != null)
            return _settings;

        // 在第一个 await 之前赋值，以确保 [MemberNotNull] 后置条件在所有退出路径上都成立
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

            // 内部名为空或包含非法文件名字符的条目无法安全地映射到文件路径，需要剔除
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
            // 设置文件损坏时保留原文件为 .invalid 以便排查，并回退到默认设置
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
            // 字典使用不区分大小写的比较器，与内部名的匹配规则保持一致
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

    /// <summary>
    /// 将当前内存中的设置序列化写回设置文件。
    /// </summary>
    private async Task SaveSettingsAsync()
    {
        if (_settings is null)
            return;

        await File.WriteAllTextAsync(SettingsFilePath, JsonSerializer.Serialize(_settings.ToJson(), Json.Options)).ConfigureAwait(false);
    }

    /// <summary>
    /// 对指定角色的覆盖设置应用修改并保存。
    /// </summary>
    /// <param name="id">角色内部名。</param>
    /// <param name="setterAction">对覆盖对象的修改操作。</param>
    internal async Task SetCharacterOverrideAsync(InternalName id, Action<JsonCharacterOverride> setterAction)
    {
        var settings = await ReadSettingsAsync().ConfigureAwait(false);

        var @override = settings.CharacterOverrides.GetOrAdd(id);

        setterAction(@override);

        await SaveSettingsAsync().ConfigureAwait(false);
    }


    /// <summary>
    /// 获取角色覆盖图片的路径。
    /// </summary>
    /// <param name="id">角色内部名。</param>
    /// <returns>图片 URI；未设置或文件路径无效时返回 <c>null</c>。</returns>
    internal async Task<Uri?> GetCharacterImageOverrideAsync(InternalName id)
    {
        await ReadSettingsAsync().ConfigureAwait(false);

        return GetCharacterOverrideImagePath(id);
    }

    // TODO: 对当前实现不满意，应考虑重做自定义角色与覆盖机制
    /// <summary>
    /// 设置或清除角色覆盖图片。图片会被复制到角色覆盖图片目录。
    /// </summary>
    /// <param name="id">角色内部名。</param>
    /// <param name="image">源图片路径；为 <c>null</c> 时清除已有图片。</param>
    /// <returns>复制后的图片 URI；已清除时返回 <c>null</c>。</returns>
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

    /// <summary>
    /// 设置角色的禁用状态，仅在覆盖记录不存在时新建。
    /// </summary>
    /// <param name="id">角色内部名。</param>
    /// <param name="isDisabled">是否禁用。</param>
    internal async Task SetIsDisabledOverride(InternalName id, bool isDisabled)
    {
        var settings = await ReadSettingsAsync().ConfigureAwait(false);
        if (settings.CharacterOverrides.TryGetValue(id.Id, out var @override))
            @override.IsDisabled = isDisabled;

        else
            settings.CharacterOverrides.Add(id.Id, new JsonCharacterOverride() { IsDisabled = isDisabled });

        await SaveSettingsAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// 移除角色的覆盖设置并删除其覆盖图片，但保留禁用状态。
    /// </summary>
    /// <param name="id">角色内部名。</param>
    internal async Task RemoveOverride(InternalName id)
    {
        var settings = await ReadSettingsAsync().ConfigureAwait(false);

        var characterOverride = settings.CharacterOverrides.FirstOrDefault(kv => id.Equals(kv.Key)).Value;


        if (File.Exists(characterOverride?.Image))
            File.Delete(characterOverride.Image);


        settings.CharacterOverrides.Remove(id.Id);

        // 禁用状态不属于可重置的覆盖项，需要保留
        if (characterOverride?.IsDisabled is not null)
            settings.CharacterOverrides.Add(id.Id,
                new JsonCharacterOverride() { IsDisabled = characterOverride.IsDisabled });

        await SaveSettingsAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// 获取自定义角色图片的路径。
    /// </summary>
    /// <param name="internalName">角色内部名。</param>
    /// <returns>图片 URI；未设置或路径无效时返回 <c>null</c>。</returns>
    internal Uri? GetCustomCharacterImagePath(InternalName internalName)
    {
        if (_settings is null)
            return null;

        if (!_settings.CustomCharacters.TryGetValue(internalName.Id, out var @override))
            return null;

        return ParseImagePath(@override.Image);
    }


    /// <summary>
    /// 为自定义角色构造图片存放路径（文件不一定存在）。
    /// </summary>
    /// <param name="internalName">角色内部名。</param>
    /// <param name="fileExtension">图片扩展名（包含点号）。</param>
    internal Uri CreateCustomCharacterImagePath(InternalName internalName, string fileExtension)
        => new(Path.Combine(_customCharacterImageFolder.FullName, $"{internalName.Id}{fileExtension}"));

    /// <summary>
    /// 为角色覆盖图片构造存放路径（文件不一定存在）。
    /// </summary>
    /// <param name="internalName">角色内部名。</param>
    /// <param name="fileExtension">图片扩展名（包含点号）。</param>
    internal Uri CreateCharacterOverrideImagePath(InternalName internalName, string fileExtension)
        => new(Path.Combine(_characterOverrideImageFolder.FullName, $"{internalName.Id}{fileExtension}"));

    /// <summary>
    /// 获取角色覆盖图片的路径（同步版本，要求设置已加载）。
    /// </summary>
    /// <param name="internalName">角色内部名。</param>
    /// <returns>图片 URI；未设置或路径无效时返回 <c>null</c>。</returns>
    internal Uri? GetCharacterOverrideImagePath(InternalName internalName)
    {
        if (_settings is null)
            return null;

        if (!_settings.CharacterOverrides.TryGetValue(internalName.Id, out var @override))
            return null;

        return ParseImagePath(@override.Image);
    }

    /// <summary>
    /// 将字符串解析为本地文件 URI，非文件路径时返回 <c>null</c>。
    /// </summary>
    private Uri? ParseImagePath(string? path)
    {
        if (path.IsNullOrEmpty())
            return null;

        return Uri.TryCreate(path, UriKind.Absolute, out var uri) && uri.IsFile ? uri : null;
    }

    /// <summary>
    /// 将自定义角色写入设置文件（已存在时覆盖）。
    /// </summary>
    /// <param name="customCharacter">要保存的自定义角色。</param>
    internal async Task AddCustomCharacterAsync(ICharacter customCharacter)
    {
        await ReadSettingsAsync().ConfigureAwait(false);

        var jsonCustomCharacter = JsonCustomCharacter.FromCharacter(customCharacter);

        _settings.CustomCharacters[customCharacter.InternalName.Id] = jsonCustomCharacter;

        await SaveSettingsAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// 替换已存在的自定义角色设置。
    /// </summary>
    /// <param name="customCharacter">修改后的角色。</param>
    /// <exception cref="InvalidOperationException">设置文件中不存在该角色时抛出。</exception>
    internal async Task ReplaceCustomCharacterAsync(ICharacter customCharacter)
    {
        await ReadSettingsAsync().ConfigureAwait(false);

        if (!_settings.CustomCharacters.TryGetValue(customCharacter.InternalName.Id, out _))
            throw new InvalidOperationException("Character to edit not found. Try restarting JASM");


        var newJsonCustomCharacter = JsonCustomCharacter.FromCharacter(customCharacter);

        _settings.CustomCharacters[customCharacter.InternalName.Id] = newJsonCustomCharacter;

        await SaveSettingsAsync().ConfigureAwait(false);
    }

    // TODO: 对当前实现不满意，应考虑重做自定义角色与覆盖机制
    /// <summary>
    /// 设置或清除自定义角色的图片，图片会被复制到自定义角色图片目录。
    /// </summary>
    /// <param name="customCharacter">目标自定义角色。</param>
    /// <param name="newImage">新图片路径；为 <c>null</c> 时仅删除旧图片。</param>
    internal async Task SetCustomCharacterImageAsync(ICharacter customCharacter, Uri? newImage)
    {
        await ReadSettingsAsync().ConfigureAwait(false);

        if (!_settings.CustomCharacters.TryGetValue(customCharacter.InternalName, out var jsonCustomCharacter))
            throw new InvalidOperationException("Character to edit not found. Try restarting JASM");


        if (customCharacter.ImageUri is null && newImage is null)
            return;

        // 先删除旧图片，避免扩展名变化后残留冗余文件
        // 先移除已存在的图片
        {
            var existingImagePath = GetCustomCharacterImagePath(customCharacter.InternalName);

            if (existingImagePath is not null && File.Exists(existingImagePath.LocalPath))
                File.Delete(existingImagePath.LocalPath);

            jsonCustomCharacter.Image = null;
        }

        // 仅删除已存在的图片
        if (newImage == null)
        {
            customCharacter.ImageUri = null;
            await SaveSettingsAsync().ConfigureAwait(false);
            return;
        }

        // 添加新图片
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

    /// <summary>
    /// 从设置文件中删除自定义角色，并删除其图片文件。
    /// </summary>
    /// <param name="internalName">要删除的角色内部名。</param>
    /// <exception cref="InvalidOperationException">设置文件中不存在该角色时抛出。</exception>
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

/// <summary>
/// 设置文件的反序列化目标，包含角色覆盖与自定义角色。
/// </summary>
internal class GameServiceRoot
{
    /// <summary>
    /// 按内部名索引的角色覆盖设置。
    /// </summary>
    public Dictionary<string, JsonCharacterOverride> CharacterOverrides { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 按内部名索引的自定义角色设置。
    /// </summary>
    public Dictionary<string, JsonCustomCharacter> CustomCharacters { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 转换为可直接序列化为 JSON 的无类型结构（自定义角色按分类分组存放）。
    /// </summary>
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

/// <summary>
/// 设置文件的中间序列化结构，自定义角色按“分类内部名 -> 对象”的嵌套字典存放。
/// </summary>
internal class GameServiceRootUntyped
{
    /// <summary>
    /// 角色覆盖设置（值为待反序列化的原始 JSON 对象）。
    /// </summary>
    public Dictionary<string, object> CharacterOverrides { get; set; } = new();

    /// <summary>
    /// 按分类分组的自定义可修改对象。
    /// </summary>
    public Dictionary<string, Dictionary<string, object>> CustomModObjects { get; set; } = new();
}

/// <summary>
/// 单个预定义角色的用户覆盖设置，值为 <c>null</c> 的属性不会写入文件。
/// </summary>
internal class JsonCharacterOverride
{
    /// <summary>
    /// 覆盖后的显示名。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DisplayName { get; set; }

    /// <summary>
    /// 是否禁用该角色。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? IsDisabled { get; set; }

    /// <summary>
    /// 覆盖后的搜索关键字。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? Keys { get; set; }

    /// <summary>
    /// 图片的完整路径。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Image { get; set; }

    /// <summary>
    /// 是否覆盖为多模组合集。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? IsMultiMod { get; set; }
}

/// <summary>
/// 自定义角色的持久化设置，值为 <c>null</c> 的属性不会写入文件。
/// </summary>
internal class JsonCustomCharacter
{
    /// <summary>
    /// 用户可见的显示名。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DisplayName { get; set; }

    /// <summary>
    /// 用于搜索匹配的额外关键字。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? Keys { get; set; }

    /// <summary>
    /// 上线日期（ISO 8601 字符串）。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ReleaseDate { get; set; }

    /// <summary>
    /// 图片的完整路径。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Image { get; set; }

    /// <summary>
    /// 稀有度。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Rarity { get; set; }

    /// <summary>
    /// 属性元素的内部名。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Element { get; set; }

    /// <summary>
    /// 游戏职业的内部名。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Class { get; set; }

    /// <summary>
    /// 所属地区内部名集合。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? Region { get; set; }

    /// <summary>
    /// 用于匹配模组文件夹的名称。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ModFilesName { get; set; }

    /// <summary>
    /// 是否为多模组合集。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? IsMultiMod { get; set; }


    /// <summary>
    /// 从角色实例生成持久化设置，默认值（空集合、None 职业等）会被转换为 <c>null</c> 以精简文件。
    /// </summary>
    /// <param name="customCharacter">源角色。</param>
    /// <returns>对应的持久化设置。</returns>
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