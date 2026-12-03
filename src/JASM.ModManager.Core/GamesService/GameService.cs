using FuzzySharp;
using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService.Exceptions;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.GamesService.JsonModels;
using JASM.ModManager.Core.GamesService.Models;
using JASM.ModManager.Core.GamesService.Requests;
using JASM.ModManager.Core.Helpers;
using JASM.ModManager.Core.Services;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using JsonElement = JASM.ModManager.Core.GamesService.JsonModels.JsonElement;
using JsonSerializer = System.Text.Json.JsonSerializer;

namespace JASM.ModManager.Core.GamesService;

/// <summary>
/// 游戏数据服务的默认实现：从资源目录加载 JSON 配置，管理角色、NPC、物件、武器及其用户覆盖。
/// </summary>
public class GameService : IGameService
{
    private readonly ILoggerFactory _loggerFactory;

    private readonly ILogger<GameService> _logger;

    private readonly ILanguageLocalizer _localizer;

    private readonly IAppPathProvider _pathProvider;

    private InitializationOptions _options = null!;
    private DirectoryInfo _assetsDirectory = null!;
    private DirectoryInfo? _languageOverrideDirectory;

    private GameSettingsManager _gameSettingsManager = null!;


    /// <summary>
    /// 当前游戏的元信息。
    /// </summary>
    public GameInfo GameInfo { get; private set; } = null!;

    /// <summary>
    /// 游戏全名。
    /// </summary>
    public string GameName => GameInfo.GameName;

    /// <summary>
    /// 游戏简称。
    /// </summary>
    public string GameShortName => GameInfo.GameShortName;

    /// <summary>
    /// 游戏图标的完整文件路径。
    /// </summary>
    public string GameIcon => GameInfo.GameIcon;

    /// <summary>
    /// 用户覆盖设置文件的完整路径。
    /// </summary>
    public string GameServiceSettingsFilePath => _gameSettingsManager.SettingsFilePath;

    /// <summary>
    /// GameBanana 页面地址。
    /// </summary>
    public Uri GameBananaUrl => GameInfo.GameBananaUrl;

    /// <summary>
    /// 服务完成初始化后触发。
    /// </summary>
    public event EventHandler? Initialized;

    private readonly EnableableList<ICharacter> _characters = new();

    private readonly EnableableList<INpc> _npcs = new();
    private readonly EnableableList<IGameObject> _gameObjects = new();
    private readonly EnableableList<IWeapon> _weapons = new();

    // 记录被自定义对象覆盖掉的原对象，仅用于统计与诊断
    private readonly List<IModdableObject> _duplicateInternalNames = new();

    private readonly List<ICategory> _categories = new();

    private Elements Elements { get; set; } = null!;

    private Classes Classes { get; set; } = null!;

    private Regions Regions { get; set; } = null!;

    private readonly JsonSerializerOptions _jsonSerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true
    };

    /// <summary>
    /// 创建游戏服务实例。
    /// </summary>
    /// <param name="localizer">语言本地化器，用于监听语言切换。</param>
    /// <param name="loggerFactory">日志工厂。</param>
    /// <param name="pathProvider">应用路径提供器，未指定时使用默认实现。</param>
    public GameService(ILanguageLocalizer localizer, ILoggerFactory loggerFactory,
        IAppPathProvider? pathProvider = null)
    {
        _localizer = localizer;
        _loggerFactory = loggerFactory;
        _pathProvider = pathProvider ?? AppPathProvider.Default;
        _logger = loggerFactory.CreateLogger<GameService>();
        _localizer.LanguageChanged += LanguageChangedHandler;
    }

    private bool _initialized;

    /// <summary>
    /// 使用资源目录与设置目录初始化游戏服务。
    /// </summary>
    /// <param name="assetsDirectory">游戏资源目录。</param>
    /// <param name="localSettingsDirectory">本地设置目录。</param>
    public Task InitializeAsync(string assetsDirectory, string localSettingsDirectory)
    {
        var options = new InitializationOptions
        {
            AssetsDirectory = assetsDirectory,
            LocalSettingsDirectory = localSettingsDirectory
        };

        return InitializeAsync(options);
    }


    /// <summary>
    /// 使用完整的初始化选项初始化游戏服务，依次加载游戏信息、地区、元素、职业、各类对象与自定义角色。
    /// </summary>
    /// <param name="options">初始化选项。</param>
    /// <exception cref="InvalidOperationException">重复初始化时抛出。</exception>
    /// <exception cref="DirectoryNotFoundException">资源目录不存在时抛出。</exception>
    public async Task InitializeAsync(InitializationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options, nameof(options));
        _options = options;

        if (_initialized)
            throw new InvalidOperationException("GameService is already initialized");

        _assetsDirectory = new DirectoryInfo(options.AssetsDirectory);
        if (!_assetsDirectory.Exists)
            throw new DirectoryNotFoundException($"Directory not found at path: {_assetsDirectory.FullName}");

        var settingsDirectory = new DirectoryInfo(options.LocalSettingsDirectory);
        settingsDirectory.Create();

        _gameSettingsManager =
            new GameSettingsManager(settingsDirectory, _loggerFactory.CreateLogger<GameSettingsManager>());

        await InitializeGameInfoAsync().ConfigureAwait(false);

        // 地区、元素、职业三者互不依赖：各自只写自己的属性，并且只读资源目录，
        // 串行执行时总耗时约为三次文件读取之和，并行后可显著缩短启动时间。
        // 注意：角色初始化依赖这三者，NPC / 物件 / 武器会写共享的 _categories，因此必须串行跟在后面。
        await Task.WhenAll(
            InitializeRegionsAsync(),
            InitializeElementsAsync(),
            InitializeClassesAsync()).ConfigureAwait(false);

        await InitializeCharactersAsync().ConfigureAwait(false);

        await InitializeNpcsAsync().ConfigureAwait(false);

        await InitializeObjectsAsync().ConfigureAwait(false);

        await InitializeWeaponsAsync().ConfigureAwait(false);

        await MapCategoriesLanguageOverrideAsync().ConfigureAwait(false);

        await InitializeCustomCharactersAsync().ConfigureAwait(false);

        CheckIfDuplicateInternalNameExists();

        _initialized = true;
        Initialized?.Invoke(this, EventArgs.Empty);
    }


    /// <summary>
    /// 读取指定游戏在应用路径中的资源目录并解析其 game.json。
    /// </summary>
    /// <param name="game">要读取的游戏。</param>
    /// <returns>游戏元信息；game.json 不存在时返回 <c>null</c>。</returns>
    public async Task<GameInfo?> GetGameInfoAsync(SupportedGames game)
    {
        var gameAssetDir = _pathProvider.GetGameAssetsDirectory(game.ToString());

        var gameFilePath = Path.Combine(gameAssetDir, "game.json");

        if (!File.Exists(gameFilePath))
            return null;

        var jsonGameInfo =
            JsonSerializer.Deserialize<JsonGame>(await File.ReadAllTextAsync(gameFilePath).ConfigureAwait(false));

        if (jsonGameInfo is null)
            throw new InvalidOperationException($"{gameFilePath} file is empty");

        return new GameInfo(jsonGameInfo, new DirectoryInfo(gameAssetDir));
    }

    /// <summary>
    /// 在完整初始化之前读取各预定义分类 JSON 中声明的可修改对象内部名。
    /// 单个文件读取失败仅记录警告并继续。
    /// </summary>
    /// <param name="assetsDirectory">游戏资源目录。</param>
    /// <returns>去重后的内部名集合。</returns>
    public async Task<ICollection<InternalName>> PreInitializedReadModObjectsAsync(string assetsDirectory)
    {
        if (_initialized)
        {
            _logger.LogWarning("GameService is already initialized");
            return GetAllModdableObjects(GetOnly.Both).Select(x => x.InternalName).ToList();
        }

        _assetsDirectory = new DirectoryInfo(assetsDirectory);
        if (!_assetsDirectory.Exists)
            throw new DirectoryNotFoundException($"Directory not found at path: {_assetsDirectory.FullName}");

        var modDirectories = new List<InternalName>();

        foreach (var predefinedCategory in Category.GetAllPredefinedCategories())
        {
            var jsonFilePath = Path.Combine(_assetsDirectory.FullName, predefinedCategory.InternalName.Id + ".json");
            if (!File.Exists(jsonFilePath))
                continue;
            try
            {
                var json = await File.ReadAllTextAsync(jsonFilePath).ConfigureAwait(false);
                var jsonBaseNameables = JsonSerializer.Deserialize<IEnumerable<JsonBaseNameable>>(json,
                    _jsonSerializerOptions);

                jsonBaseNameables ??= Array.Empty<JsonBaseNameable>();

                foreach (var jsonBaseNameable in jsonBaseNameables)
                {
                    if (jsonBaseNameable.InternalName.IsNullOrEmpty())
                        continue;

                    var internalName = new InternalName(jsonBaseNameable.InternalName);
                    if (modDirectories.Contains(internalName))
                        continue;
                    modDirectories.Add(internalName);
                }
            }
            catch (Exception)
            {
                _logger.LogWarning("Error while reading {JsonFile} during PreInitializedReadModObjectsAsync",
                    jsonFilePath);
            }
        }

        return modDirectories;
    }

    // TODO: 对当前实现不满意，应考虑重做自定义角色与覆盖机制
    /// <summary>
    /// 为预定义角色应用用户覆盖（显示名、多模组标记、关键字与图片），并持久化到设置文件。
    /// </summary>
    /// <param name="character">要修改的角色。</param>
    /// <param name="request">覆盖请求，仅处理已设置值的字段。</param>
    /// <exception cref="InvalidOperationException">目标为自定义角色时抛出。</exception>
    /// <exception cref="ArgumentException">请求中没有任何已设置值时抛出。</exception>
    public async Task SetCharacterOverrideAsync(ICharacter character, OverrideCharacterRequest request)
    {
        if (character.IsCustomModObject)
            throw new InvalidOperationException($"Use {nameof(EditCustomCharacterAsync)} to modify a custom character");

        if (!request.AnyValuesSet)
            throw new ArgumentException("No values were set for editing character");

        await _gameSettingsManager.SetCharacterOverrideAsync(character.InternalName, (@override) =>
        {
            if (request.DisplayName.IsSet)
                @override.DisplayName = request.DisplayName;

            if (request.IsMultiMod.IsSet)
                @override.IsMultiMod = request.IsMultiMod;

            if (request.Keys.IsSet)
                @override.Keys = request.Keys;
        }).ConfigureAwait(false);

        if (request.DisplayName.IsSet)
            character.DisplayName = request.DisplayName.ValueToSet;

        if (request.IsMultiMod.IsSet)
            character.IsMultiMod = request.IsMultiMod.ValueToSet;

        if (request.Keys.IsSet)
            character.Keys = request.Keys.ValueToSet;


        if (request.Image.IsSet)
        {
            var image = await _gameSettingsManager.SetCharacterImageOverrideAsync(character.InternalName, request.Image).ConfigureAwait(false);
            if (image != null)
                character.ImageUri = image;
            else
            {
                // 图片被清除时回退到默认角色的图片
                if (File.Exists(character.DefaultCharacter.ImageUri?.LocalPath))
                    character.ImageUri = character.DefaultCharacter.ImageUri;
            }
        }
    }

    /// <summary>
    /// 禁用预定义角色：写入禁用标记并更新内存中的启用状态。
    /// </summary>
    /// <param name="character">要禁用的角色。</param>
    /// <exception cref="InvalidOperationException">目标为自定义角色，或角色不在内部列表中时抛出。</exception>
    public async Task DisableCharacterAsync(ICharacter character)
    {
        if (character.IsCustomModObject)
            throw new InvalidOperationException($"Use {nameof(EditCustomCharacterAsync)} to modify a custom character");

        await _gameSettingsManager.SetIsDisabledOverride(character.InternalName, true).ConfigureAwait(false);
        var internalCharacter =
            _characters.FirstOrDefault(x => x.ModdableObject.InternalName == character.InternalName);

        if (internalCharacter is not null)
            internalCharacter.IsEnabled = false;
        else
            throw new InvalidOperationException($"Character with internal name {character?.InternalName} not found");
    }

    /// <summary>
    /// 重新启用预定义角色：清除禁用标记并更新内存中的启用状态。
    /// </summary>
    /// <param name="character">要启用的角色。</param>
    /// <exception cref="InvalidOperationException">目标为自定义角色，或角色不在内部列表中时抛出。</exception>
    public async Task EnableCharacterAsync(ICharacter character)
    {
        if (character.IsCustomModObject)
            throw new InvalidOperationException($"Use {nameof(EditCustomCharacterAsync)} to modify a custom character");

        await _gameSettingsManager.SetIsDisabledOverride(character.InternalName, false).ConfigureAwait(false);
        var internalCharacter =
            _characters.FirstOrDefault(x => x.ModdableObject.InternalName == character.InternalName);

        if (internalCharacter is not null)
            internalCharacter.IsEnabled = true;
        else
            throw new InvalidOperationException($"Character with internal name {character?.InternalName} not found");
    }

    /// <summary>
    /// 清除预定义角色的所有覆盖，并把内存中的角色字段恢复为默认值。
    /// </summary>
    /// <param name="character">要重置的角色。</param>
    /// <exception cref="InvalidOperationException">目标为自定义角色时抛出。</exception>
    public async Task ResetOverrideForCharacterAsync(ICharacter character)
    {
        if (character.IsCustomModObject)
            throw new InvalidOperationException($"Use {nameof(EditCustomCharacterAsync)} to modify a custom character");

        await _gameSettingsManager.RemoveOverride(character.InternalName).ConfigureAwait(false);
        character.DisplayName = character.DefaultCharacter.DisplayName;
        character.ImageUri = character.DefaultCharacter.ImageUri;
        character.Keys = character.DefaultCharacter.Keys;
        character.IsMultiMod = character.DefaultCharacter.IsMultiMod;
    }

    /// <summary>
    /// 获取指定分类下的可修改对象。
    /// </summary>
    /// <param name="category">目标分类。</param>
    /// <param name="getOnlyStatus">按启用/禁用状态过滤。</param>
    /// <returns>该分类下的对象列表。</returns>
    /// <exception cref="ArgumentException">分类不受支持时抛出。</exception>
    public List<IModdableObject> GetModdableObjects(ICategory category, GetOnly getOnlyStatus = GetOnly.Enabled)
    {
        if (category.ModCategory == ModCategory.Character)
            return _characters.GetOfType(getOnlyStatus).Cast<IModdableObject>().ToList();

        if (category.ModCategory == ModCategory.NPC)
            return _npcs.GetOfType(getOnlyStatus).Cast<IModdableObject>().ToList();

        if (category.ModCategory == ModCategory.Object)
            return _gameObjects.GetOfType(getOnlyStatus).Cast<IModdableObject>().ToList();

        if (category.ModCategory == ModCategory.Weapons)
            return _weapons.GetOfType(getOnlyStatus).Cast<IModdableObject>().ToList();

        throw new ArgumentException($"Category {category.InternalName} is not supported");
    }


    /// <summary>
    /// 获取所有分类下的可修改对象。
    /// </summary>
    /// <param name="getOnlyStatus">按启用/禁用状态过滤。</param>
    /// <returns>角色、NPC、物件与武器的合并列表。</returns>
    public List<IModdableObject> GetAllModdableObjects(GetOnly getOnlyStatus = GetOnly.Enabled)
    {
        var moddableObjects = new List<IModdableObject>();

        moddableObjects.AddRange(_characters.GetOfType(getOnlyStatus));
        moddableObjects.AddRange(_npcs.GetOfType(getOnlyStatus));
        moddableObjects.AddRange(_gameObjects.GetOfType(getOnlyStatus));
        moddableObjects.AddRange(_weapons.GetOfType(getOnlyStatus));

        return moddableObjects;
    }

    /// <summary>
    /// 获取所有分类下的可修改对象，并转换为指定接口类型。
    /// </summary>
    /// <typeparam name="T">目标接口类型（<see cref="ICharacter"/>、<see cref="INpc"/>、<see cref="IGameObject"/> 或 <see cref="IWeapon"/>）。</typeparam>
    /// <param name="getOnlyStatus">按启用/禁用状态过滤。</param>
    /// <returns>指定类型的对象列表。</returns>
    /// <exception cref="ArgumentException">类型不受支持时抛出。</exception>
    public List<T> GetAllModdableObjectsAsCategory<T>(GetOnly getOnlyStatus = GetOnly.Enabled) where T : IModdableObject
    {
        if (typeof(T) == typeof(ICharacter))
            return _characters.GetOfType(getOnlyStatus).Cast<T>().ToList();

        if (typeof(T) == typeof(INpc))
            return _npcs.GetOfType(getOnlyStatus).Cast<T>().ToList();

        if (typeof(T) == typeof(IGameObject))
            return _gameObjects.GetOfType(getOnlyStatus).Cast<T>().ToList();

        if (typeof(T) == typeof(IWeapon))
            return _weapons.GetOfType(getOnlyStatus).Cast<T>().ToList();


        throw new ArgumentException($"Type {typeof(T)} is not supported");
    }

    // TODO: 对当前实现不满意，应考虑重做自定义角色与覆盖机制
    /// <summary>
    /// 创建自定义角色：校验参数与图片、构建角色、复制图片并持久化到设置文件。
    /// </summary>
    /// <param name="characterRequest">创建参数。</param>
    /// <returns>创建的角色。</returns>
    /// <exception cref="InvalidModdableObjectException">内部名为空、重名或图片无效时抛出。</exception>
    public async Task<ICharacter> CreateCharacterAsync(CreateCharacterRequest characterRequest)
    {
        if (characterRequest.InternalName?.Id == null || characterRequest.InternalName.Id.IsNullOrEmpty())
            throw new InvalidModdableObjectException("InternalName must not be null or empty");

        if (GetAllModdableObjects(GetOnly.Both).Any(m => m.InternalNameEquals(characterRequest.InternalName)))
            throw new InvalidModdableObjectException("A moddable object with the same internal name already exists. InternalName must be unique");


        var internalCreateRequest = new JsonCustomCharacter()
        {
            DisplayName = characterRequest.DisplayName,
            Keys = characterRequest.Keys?.ToArray(),
            Class = characterRequest.Class,
            Element = characterRequest.Element,
            Image = characterRequest.Image?.LocalPath,
            IsMultiMod = characterRequest.IsMultiMod,
            Region = characterRequest.Region?.ToArray(),
            ModFilesName = characterRequest.ModFilesName,
            Rarity = characterRequest.Rarity,
            ReleaseDate = characterRequest.ReleaseDate?.ToString("O")
        };

        FileInfo? sourceImage = null;
        if (characterRequest.Image is not null)
        {
            // 图片必须是存在的本地文件，且扩展名在受支持列表中
            if (!characterRequest.Image.IsFile || !File.Exists(characterRequest.Image.LocalPath))
                throw new InvalidModdableObjectException("Image must be a valid existing filesystem file");

            var imageExtension = Path.GetExtension(characterRequest.Image.LocalPath);

            if (imageExtension.IsNullOrEmpty())
                throw new InvalidModdableObjectException("Image must have an extension");

            if (Constants.SupportedImageExtensions.All(x => x != imageExtension))
                throw new InvalidModdableObjectException("Image must have a supported extension. Supported extensions are: " +
                                                         string.Join(", ", Constants.SupportedImageExtensions));

            sourceImage = new FileInfo(characterRequest.Image.LocalPath);
        }


        Character character;
        try
        {
            character = Character
                .FromJson(characterRequest.InternalName, internalCreateRequest)
                .SetRegion(Regions.AllRegions)
                .SetElement(Elements.AllElements)
                .SetClass(Classes.AllClasses)
                .CreateCharacter();
        }
        catch (Exception e)
        {
            throw new InvalidModdableObjectException($"Failed to create character: {e.Message}", e);
        }


        // 如果角色已成功创建，现在可以在图片存在时将其复制到正确的文件夹

        if (sourceImage is not null)
        {
            try
            {
                var destinationImagePath = _gameSettingsManager.CreateCustomCharacterImagePath(character.InternalName, sourceImage.Extension);
                sourceImage.CopyTo(destinationImagePath.LocalPath, true);

                if (File.Exists(destinationImagePath.LocalPath))
                    character.ImageUri = destinationImagePath;
            }
            catch (Exception e)
            {
                throw new InvalidModdableObjectException($"Failed to copy custom image: {e.Message}", e);
            }
        }

        character.DefaultCharacter = character.Clone();

        try
        {
            await _gameSettingsManager.AddCustomCharacterAsync(character).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            throw new InvalidModdableObjectException($"Failed to save custom character: {e.Message}", e);
        }


        _characters.Add(character);

        return character;
    }

    private static readonly JsonSerializerOptions _jsonCharacterExportOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>
    /// 生成角色的 JSON 导出内容，不会持久化角色，也不复制图片。
    /// </summary>
    /// <param name="characterRequest">创建参数。</param>
    /// <returns>序列化后的 JSON 文本及对应的角色实例。</returns>
    /// <exception cref="InvalidModdableObjectException">图片无效或角色构建失败时抛出。</exception>
    public async Task<(string json, ICharacter character)> CreateJsonCharacterExportAsync(CreateCharacterRequest characterRequest)
    {
        var internalCreateRequest = new JsonCustomCharacter()
        {
            DisplayName = characterRequest.DisplayName,
            Keys = characterRequest.Keys?.ToArray(),
            Class = characterRequest.Class,
            Element = characterRequest.Element,
            Image = characterRequest.Image?.LocalPath,
            IsMultiMod = characterRequest.IsMultiMod,
            Region = characterRequest.Region?.ToArray(),
            ModFilesName = characterRequest.ModFilesName,
            Rarity = characterRequest.Rarity,
            ReleaseDate = characterRequest.ReleaseDate?.ToString("O")
        };

        if (characterRequest.Image is not null)
        {
            if (!characterRequest.Image.IsFile || !File.Exists(characterRequest.Image.LocalPath))
                throw new InvalidModdableObjectException("Image must be a valid existing filesystem file");

            var imageExtension = Path.GetExtension(characterRequest.Image.LocalPath);

            if (imageExtension.IsNullOrEmpty())
                throw new InvalidModdableObjectException("Image must have an extension");

            if (Constants.SupportedImageExtensions.All(x => x != imageExtension))
                throw new InvalidModdableObjectException("Image must have a supported extension. Supported extensions are: " +
                                                         string.Join(", ", Constants.SupportedImageExtensions));
        }


        Character character;
        try
        {
            character = Character
                .FromJson(characterRequest.InternalName, internalCreateRequest)
                .SetRegion(Regions.AllRegions)
                .SetElement(Elements.AllElements)
                .SetClass(Classes.AllClasses)
                .CreateCharacter();
        }
        catch (Exception e)
        {
            throw new InvalidModdableObjectException($"Failed to create character: {e.Message}", e);
        }

        var isValidImage = characterRequest.Image is not null && characterRequest.Image.IsFile && File.Exists(characterRequest.Image.LocalPath);


        // 导出时省略与默认值相同的字段，保持 JSON 精简
        var jsonCharacter = new JsonCharacter()
        {
            InternalName = character.InternalName.Id,
            DisplayName = character.DisplayName.IsNullOrEmpty() ? null : character.DisplayName,
            Keys = character.Keys.Count == 0 ? null : character.Keys.ToArray(),
            Class = Class.NoneClass().Equals(character.Class) ? null : character.Class.InternalName.Id,
            Element = Element.NoneElement().Equals(character.Element) ? null : character.Element.InternalName.Id,
            Region = character.Regions.Count == 0 ? null : character.Regions.Select(x => x.InternalName.Id).ToArray(),
            Image = isValidImage
                ? character.InternalName + Path.GetExtension(characterRequest.Image!.LocalPath)
                : null,
            IsMultiMod = character.IsMultiMod ? true : null,
            ModFilesName = character.ModFilesName.IsNullOrEmpty() ? null : character.ModFilesName,
            Rarity = character.Rarity,
            ReleaseDate = character.ReleaseDate?.ToString("O").Split('.').ElementAtOrDefault(0),
            InGameSkins = null
        };

        if (isValidImage)
            character.ImageUri = character.ImageUri = characterRequest.Image;

        var json = JsonSerializer.Serialize(jsonCharacter, _jsonCharacterExportOptions);

        return (json, character);
    }

    // TODO: 对当前实现不满意，应考虑重做自定义角色与覆盖机制
    /// <summary>
    /// 编辑已存在的自定义角色。属性修改失败时会回滚；图片更新失败只记录错误，不回滚已保存的属性。
    /// </summary>
    /// <param name="internalName">目标角色的内部名。</param>
    /// <param name="characterRequest">编辑参数，仅处理已设置值的字段。</param>
    /// <returns>编辑后的角色。</returns>
    /// <exception cref="ModObjectNotFoundException">未找到自定义角色时抛出。</exception>
    /// <exception cref="InvalidModdableObjectException">目标不是角色类型时抛出。</exception>
    public async Task<ICharacter> EditCustomCharacterAsync(InternalName internalName, EditCustomCharacterRequest characterRequest)
    {
        var character = GetAllModdableObjectsAsCategory<ICharacter>(GetOnly.Both)
            .Where(c => c.IsCustomModObject)
            .FirstOrDefault(c => c.InternalNameEquals(internalName));

        if (character is null)
            throw new ModObjectNotFoundException($"Character with internal name {internalName} not found");


        if (character is not Character customCharacter)
            throw new InvalidModdableObjectException("Currently only characters are supported");

        if (!characterRequest.AnyValuesSet)
        {
            _logger.LogWarning("No values were set for editing character {InternalName}", internalName);
            return customCharacter;
        }

        var revertsIfError = new List<Action>();

        if (characterRequest.DisplayName.IsSet)
        {
            revertsIfError.Add(() => character.DisplayName = character.DefaultCharacter.DisplayName);
            character.DisplayName = characterRequest.DisplayName;
        }

        if (characterRequest.IsMultiMod.IsSet)
        {
            revertsIfError.Add(() => character.IsMultiMod = character.DefaultCharacter.IsMultiMod);
            character.IsMultiMod = characterRequest.IsMultiMod;
        }

        if (characterRequest.Keys.IsSet)
        {
            revertsIfError.Add(() => character.Keys = character.DefaultCharacter.Keys);
            character.Keys = characterRequest.Keys.ValueToSet;
        }


        try
        {
            await _gameSettingsManager.ReplaceCustomCharacterAsync(character).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to edit custom character {InternalName}", internalName);
            revertsIfError.ForEach(revert => revert());
            throw;
        }

        // 此后的错误将不再回滚
        if (characterRequest.Image.IsSet)
        {
            try
            {
                await _gameSettingsManager.SetCustomCharacterImageAsync(character, characterRequest.Image).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Failed to update image for custom character {InternalName}", internalName);
            }
        }

        customCharacter.DefaultCharacter = customCharacter.Clone();
        return customCharacter;
    }

    /// <summary>
    /// 删除自定义角色及其图片，并从内部列表中移除。
    /// </summary>
    /// <param name="internalName">目标角色的内部名。</param>
    /// <returns>被删除的角色。</returns>
    /// <exception cref="ModObjectNotFoundException">未找到自定义角色时抛出。</exception>
    public async Task<ICharacter> DeleteCustomCharacterAsync(InternalName internalName)
    {
        var character = GetAllModdableObjectsAsCategory<ICharacter>(GetOnly.Both)
            .Where(c => c.IsCustomModObject)
            .FirstOrDefault(c => c.InternalNameEquals(internalName));

        if (character is null)
            throw new ModObjectNotFoundException($"Character with internal name {internalName} not found");


        await _gameSettingsManager.DeleteCustomCharacterAsync(character.InternalName).ConfigureAwait(false);

        var result = _characters.Remove(character);

        if (!result)
            _logger.LogWarning("Failed to remove character {InternalName} from internal GameService list", internalName);

        return character;
    }

    /// <summary>
    /// 模糊搜索单个最匹配的角色。
    /// </summary>
    /// <param name="keywords">搜索关键字。</param>
    /// <param name="restrictToCharacters">可选的角色限定范围。</param>
    /// <param name="minScore">最低匹配分数。</param>
    /// <returns>得分最高的角色；无匹配时返回 <c>null</c>。</returns>
    public ICharacter? QueryCharacter(string keywords, IEnumerable<ICharacter>? restrictToCharacters = null,
        int minScore = 100)
    {
        var searchResult = QueryCharacters(keywords, restrictToCharacters, minScore);

        return searchResult.Any(kv => kv.Value >= minScore) ? searchResult.MaxBy(x => x.Value).Key : null;
    }

    /// <summary>
    /// 按内部名获取角色。
    /// </summary>
    /// <param name="internalName">角色内部名。</param>
    /// <param name="includeDisabledCharacters">是否包含已禁用的角色。</param>
    /// <returns>匹配的角色；未找到时返回 <c>null</c>。</returns>
    public ICharacter? GetCharacterByIdentifier(string internalName, bool includeDisabledCharacters = false)
    {
        var characters =
            GetAllModdableObjectsAsCategory<ICharacter>(includeDisabledCharacters ? GetOnly.Both : GetOnly.Enabled);

        return characters.FirstOrDefault(x => x.InternalNameEquals(internalName));
    }

    /// <summary>
    /// 按内部名在所有分类中查找可修改对象。
    /// </summary>
    /// <param name="internalName">对象内部名，为 <c>null</c> 时直接返回 <c>null</c>。</param>
    /// <param name="getOnlyStatus">按启用/禁用状态过滤。</param>
    /// <returns>匹配的对象；未找到时返回 <c>null</c>。</returns>
    public IModdableObject? GetModdableObjectByIdentifier(InternalName? internalName,
        GetOnly getOnlyStatus = GetOnly.Enabled)
    {
        if (internalName is null)
            return null;

        return GetAllModdableObjects(getOnlyStatus).FirstOrDefault(x => x.InternalNameEquals(internalName));
    }


    /// <summary>
    /// 模糊搜索角色，返回每个匹配角色的得分。
    /// </summary>
    /// <param name="searchQuery">搜索关键字（会先转小写并去除首尾空白）。</param>
    /// <param name="restrictToCharacters">可选的角色限定范围。</param>
    /// <param name="minScore">最低匹配分数。</param>
    /// <param name="includeDisabledCharacters">是否包含已禁用的角色。</param>
    /// <returns>角色与其匹配得分的映射。</returns>
    public Dictionary<ICharacter, int> QueryCharacters(string searchQuery,
        IEnumerable<ICharacter>? restrictToCharacters = null, int minScore = 100,
        bool includeDisabledCharacters = false)
    {
        var searchResult = new Dictionary<ICharacter, int>();
        searchQuery = searchQuery.ToLower().Trim();

        var charactersToSearch = restrictToCharacters ?? (includeDisabledCharacters
            ? GetAllModdableObjectsAsCategory<ICharacter>(GetOnly.Both)
            : GetAllModdableObjectsAsCategory<ICharacter>());

        foreach (var character in charactersToSearch)
        {
            var result = GetBaseSearchResult(searchQuery, character);

            // 一个角色可能有多个关键字，因此取匹配最好的一个。关键字仅用于辅助搜索
            if (character.Keys.Count > 0)
            {
                var bestKeyMatch = character.Keys.Max(key => Fuzz.Ratio(key, searchQuery));
                result += bestKeyMatch;
            }

            if (character.Keys.Any(key => key.Equals(searchQuery, StringComparison.CurrentCultureIgnoreCase)))
                result += 100;

            if (result < minScore)
                continue;

            searchResult.Add(character, result);
        }

        return searchResult;
    }


    /// <summary>
    /// 模糊搜索可修改对象，返回每个对象的得分。角色分类复用角色的搜索逻辑。
    /// </summary>
    /// <param name="searchQuery">搜索关键字（会先转小写并去除首尾空白）。</param>
    /// <param name="category">可选的分类限定范围。</param>
    /// <param name="minScore">最低匹配分数。</param>
    /// <returns>可修改对象与其匹配得分的映射。</returns>
    public Dictionary<IModdableObject, int> QueryModdableObjects(string searchQuery, ICategory? category = null,
        int minScore = 100)
    {
        var searchResult = new Dictionary<IModdableObject, int>();
        searchQuery = searchQuery.ToLower().Trim();


        if (category?.ModCategory == ModCategory.Character)
            return QueryCharacters(searchQuery, GetAllModdableObjectsAsCategory<ICharacter>(), minScore)
                .ToDictionary(x => x.Key as IModdableObject, x => x.Value);


        var charactersToSearch = category is null
            ? GetAllModdableObjects()
            : GetModdableObjects(category);


        foreach (var moddableObject in charactersToSearch)
        {
            var result = GetBaseSearchResult(searchQuery, moddableObject);

            if (result < minScore)
                continue;

            searchResult.Add(moddableObject, result);
        }

        return searchResult;
    }

    /// <summary>
    /// 计算显示名与搜索关键字的相似度得分，包含整词匹配、相同起始字符与部分模糊比率三部分。
    /// </summary>
    /// <param name="searchQuery">已归一化的搜索关键字。</param>
    /// <param name="character">要评分的可命名对象。</param>
    /// <returns>累加后的得分。</returns>
    private static int GetBaseSearchResult(string searchQuery, INameable character)
    {
        var loweredDisplayName = character.DisplayName.ToLower();

        var result = 0;

        // 如果搜索词包含显示名，则给予较高的分数
        var sameChars = loweredDisplayName.Split().Count(searchQuery.Contains);
        result += sameChars * 60;

        var splitNames = loweredDisplayName.Split();
        var sameStartChars = 0;
        var bestResultOfNames = 0;
        // 此循环会为每个与搜索词开头相同的名称加分
        foreach (var name in splitNames)
        {
            sameStartChars = 0;
            foreach (var @char in searchQuery)
            {
                if (name.ElementAtOrDefault(sameStartChars) == default(char))
                    continue;

                if (name[sameStartChars] != @char)
                    continue;

                sameStartChars++;
                if (sameStartChars > bestResultOfNames)
                    bestResultOfNames = sameStartChars;
            }
        }

        result += sameStartChars * 11; // 开头相同的字符给予更多分数

        result += loweredDisplayName.Split(' ', options: StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Max(name => Fuzz.PartialRatio(name, searchQuery)); // 对每个名称计算部分相似度
        return result;
    }


    /// <summary>
    /// 获取所有属性元素。
    /// </summary>
    public List<IGameElement> GetElements() => Elements.AllElements.ToList();

    /// <summary>
    /// 获取所有游戏职业。
    /// </summary>
    public List<IGameClass> GetClasses() => Classes.AllClasses.ToList();

    /// <summary>
    /// 获取所有地区。
    /// </summary>
    public List<IRegion> GetRegions() => Regions.AllRegions.ToList();

    /// <summary>
    /// 获取角色列表。
    /// </summary>
    /// <param name="includeDisabled">是否包含已禁用的角色。</param>
    public List<ICharacter> GetCharacters(bool includeDisabled = false) =>
        includeDisabled ? _characters.GetOfType(GetOnly.Both).ToList() : _characters.WhereEnabled().ToList();

    /// <summary>
    /// 获取已禁用的角色列表。
    /// </summary>
    public List<ICharacter> GetDisabledCharacters() => _characters.WhereDisabled().ToList();

    /// <summary>
    /// 获取所有可修改对象分类。
    /// </summary>
    public List<ICategory> GetCategories() => new(_categories);


    /// <summary>
    /// 判断对象是否为多模组合集，包含对旧版预定义合集名称的兼容。
    /// </summary>
    /// <param name="moddableObject">要判断的对象。</param>
    /// <returns>对象自身标记为多模组，或内部名属于旧版合集时为 <c>true</c>。</returns>
    public bool IsMultiMod(IModdableObject moddableObject) =>
        moddableObject.IsMultiMod || IsMultiMod(moddableObject.InternalName);

    /// <summary>
    /// 判断内部名是否属于旧版硬编码的多模组合集名称。
    /// </summary>
    private static bool IsMultiMod(string modInternalName)
    {
        var legacyPredefinedMultiMod = new List<string> { "gliders", "weapons", "others" };

        return legacyPredefinedMultiMod.Any(name => name.Equals(modInternalName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 从 game.json 加载游戏元信息。
    /// </summary>
    private async Task InitializeGameInfoAsync()
    {
        const string gameFileName = "game.json";
        var gameFilePath = Path.Combine(_assetsDirectory.FullName, gameFileName);
        if (!File.Exists(gameFilePath))
            throw new FileNotFoundException($"{gameFileName} File not found at path: {gameFilePath}");

        var jsonGameInfo =
            JsonSerializer.Deserialize<JsonGame>(await File.ReadAllTextAsync(gameFilePath).ConfigureAwait(false));

        if (jsonGameInfo is null)
            throw new InvalidOperationException($"{gameFilePath} file is empty");

        GameInfo = new GameInfo(jsonGameInfo, _assetsDirectory);
    }

    /// <summary>
    /// 从 regions.json 加载地区，并应用当前语言的显示名覆盖。
    /// </summary>
    private async Task InitializeRegionsAsync()
    {
        var regionFileName = "regions.json";
        var regionsFilePath = Path.Combine(_assetsDirectory.FullName, regionFileName);

        if (!File.Exists(regionsFilePath))
            throw new FileNotFoundException($"{regionFileName} File not found at path: {regionsFilePath}");

        var regions =
            JsonSerializer.Deserialize<IEnumerable<JsonRegion>>(
                await File.ReadAllTextAsync(regionsFilePath).ConfigureAwait(false),
                _jsonSerializerOptions) ?? throw new InvalidOperationException("Regions file is empty");

        Regions = Regions.InitializeRegions(regions, _loggerFactory.CreateLogger<Regions>());

        if (LanguageOverrideAvailable())
            await MapDisplayNames(regionFileName, Regions.AllRegions).ConfigureAwait(false);
    }

    /// <summary>
    /// 从 characters.json 加载角色，构建内置合集角色并应用用户覆盖与禁用状态。
    /// </summary>
    private async Task InitializeCharactersAsync()
    {
        const string characterFileName = "characters.json";
        var imageFolderName = Path.Combine(_assetsDirectory.FullName, "Images", "Characters");
        var characterSkinPath = Path.Combine(_assetsDirectory.FullName, "Images", "AltCharacterSkins");

        var jsonCharacters = await SerializeAsync<JsonCharacter>(characterFileName).ConfigureAwait(false);
        var customSettings = await _gameSettingsManager.ReadSettingsAsync().ConfigureAwait(false);

        foreach (var jsonCharacter in jsonCharacters)
        {
            var character = Character
                .FromJson(jsonCharacter)
                .SetRegion(Regions.AllRegions)
                .SetElement(Elements.AllElements)
                .SetClass(Classes.AllClasses)
                .CreateCharacter(imageFolder: imageFolderName, characterSkinImageFolder: characterSkinPath);

            _characters.Add(character);

            // 可选：将每个额外皮肤也展开为独立角色，以便单独应用模组
            if (!_options.CharacterSkinsAsCharacters)
                continue;

            foreach (var skin in character.ClearAndReturnSkins())
            {
                var newCharacter = character.FromCharacterSkin(skin);
                _characters.Add(newCharacter);
            }
        }


        // 内置合集角色固定插入到列表首尾位置
        _characters.Insert(0, getOthersCharacter());
        _characters.Add(getGlidersCharacter());
        _characters.Add(getWeaponsCharacter());

        if (LanguageOverrideAvailable())
            await MapDisplayNames(characterFileName, _characters.ToEnumerable()).ConfigureAwait(false);

        foreach (var enableableCharacter in _characters)
        {
            var character = enableableCharacter.ModdableObject;
            var characterOverride = customSettings.CharacterOverrides.FirstOrDefault(x =>
                x.Key.Equals(character.InternalName.Id, StringComparison.OrdinalIgnoreCase)).Value;

            if (characterOverride is null)
                continue;

            await MapCustomOverrides(character, characterOverride).ConfigureAwait(false);

            if (characterOverride?.IsDisabled is not null && characterOverride.IsDisabled.Value)
            {
                enableableCharacter.IsEnabled = false;
            }
        }

        _categories.Add(Category.CreateForCharacter());
    }

    /// <summary>
    /// 从 npcs.json 加载 NPC，并应用当前语言的显示名覆盖。
    /// </summary>
    private async Task InitializeNpcsAsync()
    {
        var npcFileName = "npcs.json";
        var imageFolderName = Path.Combine(_assetsDirectory.FullName, "Images", "Npcs");

        var jsonNpcs = await SerializeAsync<JsonNpc>(npcFileName).ConfigureAwait(false);

        foreach (var jsonNpc in jsonNpcs)
        {
            var npc = Npc.FromJson(jsonNpc, imageFolderName);

            _npcs.Add(npc);
        }

        if (LanguageOverrideAvailable())
            await MapDisplayNames(npcFileName, _npcs.ToEnumerable()).ConfigureAwait(false);

        if (_npcs.Count != 0)
            _categories.Add(Category.CreateForNpc());
    }

    /// <summary>
    /// 从 objects.json 加载游戏物件。
    /// </summary>
    private async Task InitializeObjectsAsync()
    {
        var objectFileName = "objects.json";
        var imageFolderName = Path.Combine(_assetsDirectory.FullName, "Images",
            Path.GetFileNameWithoutExtension(objectFileName));

        var objects = await BaseModdableObjectMapper(objectFileName, imageFolderName, Category.CreateForObjects())
            .ConfigureAwait(false);

        if (LanguageOverrideAvailable())
            await MapDisplayNames(objectFileName, objects).ConfigureAwait(false);

        if (objects.Length != 0)
        {
            _categories.Add(Category.CreateForObjects());
            foreach (var moddableObject in objects)
                _gameObjects.Add(new GameObject(moddableObject));
        }
        else
            _logger.LogDebug("No gameObjects found in {ObjectFileName}", objectFileName);
    }

    //private async Task InitializeGlidersAsync()
    /// <summary>
    /// 从 weapons.json 加载武器，需要职业数据已初始化。
    /// </summary>
    private async Task InitializeWeaponsAsync()
    {
        if (Classes.AllClasses.Count == 0)
            throw new InvalidOperationException("Classes must be initialized before weapons");

        const string weaponFileName = "weapons.json";
        var imageFolderName = Path.Combine(_assetsDirectory.FullName, "Images", "Weapons");
        var jsonWeapons = await SerializeAsync<JsonWeapon>(weaponFileName).ConfigureAwait(false);

        foreach (var jsonWeapon in jsonWeapons)
        {
            var weapon = Weapon.FromJson(jsonWeapon, imageFolderName, jsonWeapon.Rarity, Classes.AllClasses);

            _weapons.Add(new Enableable<IWeapon>(weapon));
        }

        if (LanguageOverrideAvailable())
            await MapDisplayNames(weaponFileName, _weapons.ToEnumerable()).ConfigureAwait(false);

        if (_weapons.Count != 0)
            _categories.Add(Category.CreateForWeapons());
    }
    //private async Task InitializeCustomAsync()


    /// <summary>
    /// 从 weaponClasses.json 加载游戏职业（武器类型/命途）。
    /// </summary>
    private async Task InitializeClassesAsync()
    {
        const string classFileName = "weaponClasses.json";

        var classes = await SerializeAsync<JsonClasses>(classFileName).ConfigureAwait(false);

        Classes = new Classes("Classes", _loggerFactory.CreateLogger<Classes>());

        Classes.Initialize(classes, _assetsDirectory.FullName);

        if (LanguageOverrideAvailable())
            await MapDisplayNames(classFileName, Classes.AllClasses).ConfigureAwait(false);
    }

    /// <summary>
    /// 从 elements.json 加载属性元素。
    /// </summary>
    private async Task InitializeElementsAsync()
    {
        const string elementsFileName = "elements.json";

        var elements = await SerializeAsync<JsonElement>(elementsFileName).ConfigureAwait(false);

        Elements = new Elements("Elements", _loggerFactory.CreateLogger<Elements>());

        Elements.Initialize(elements, _assetsDirectory.FullName);

        if (LanguageOverrideAvailable())
            await MapDisplayNames(elementsFileName, Elements.AllElements).ConfigureAwait(false);
    }

    /// <summary>
    /// 从 categories.json 应用分类显示名的语言覆盖。
    /// </summary>
    private async Task MapCategoriesLanguageOverrideAsync()
    {
        const string categoriesFileName = "categories.json";

        if (LanguageOverrideAvailable())
            await MapDisplayNames(categoriesFileName, GetCategories()).ConfigureAwait(false);
    }

    /// <summary>
    /// 从设置文件加载用户创建的自定义角色，并解决与预定义对象的内部名冲突。
    /// 冲突时自定义角色优先，被覆盖的原对象会被移除。
    /// </summary>
    private async Task InitializeCustomCharactersAsync()
    {
        var allCharacters = GetAllModdableObjectsAsCategory<ICharacter>(GetOnly.Both).ToList();
        var otherModdableObjects = GetAllModdableObjects(GetOnly.Both).Except(allCharacters).ToList();

        var customSettings = await _gameSettingsManager.ReadSettingsAsync().ConfigureAwait(false);

        var customCharacters = customSettings.CustomCharacters;

        foreach (var (internalName, jsonCustomCharacter) in customCharacters)
        {
            // 与旧版预定义多模组进行比对
            if (getOthersCharacter().InternalName.Equals(internalName) ||
                getGlidersCharacter().InternalName.Equals(internalName) ||
                getWeaponsCharacter().InternalName.Equals(internalName))
            {
                _logger.LogError("Internal name {InternalName} is reserved for predefined multi mods. However, a custom character was found using it.",
                    internalName);
                continue;
            }

            var otherModConflict = otherModdableObjects.FirstOrDefault(x => x.InternalNameEquals(internalName));

            // 同一内部名被其他类型占用时，移除原对象以保证内部名唯一
            if (otherModConflict is not null)
            {
                _logger.LogWarning(
                    "Internal name {InternalName} is used by another moddable object type. However, a custom character was found using it. JASM will prioritize custom character",
                    internalName);
                _duplicateInternalNames.Add(otherModConflict);

                switch (otherModConflict)
                {
                    case INpc npc:
                        _npcs.Remove(npc);
                        break;
                    case IGameObject gameObject:
                        _gameObjects.Remove(gameObject);
                        break;
                    case IWeapon weapon:
                        _weapons.Remove(weapon);
                        break;
#if DEBUG
                    default:
                        throw new InvalidOperationException(
                            $"Unknown moddable object type {otherModConflict.GetType()} for internal name {internalName}");
#endif
                }
            }

            var existingCharacter = allCharacters.FirstOrDefault(x => x.InternalNameEquals(internalName));

            // 对于角色分类，自定义角色会覆盖已有角色
            if (existingCharacter is not null)
            {
                _duplicateInternalNames.Add(existingCharacter);
                _characters.Remove(existingCharacter);

                _logger.LogWarning(
                    "Custom character found with internal name {InternalName}. However a predefined character also exists. JASM will prioritize custom character",
                    internalName);
            }


            var character = Character
                .FromJson(internalName, jsonCustomCharacter)
                .SetRegion(Regions.AllRegions)
                .SetElement(Elements.AllElements)
                .SetClass(Classes.AllClasses)
                .CreateCharacter(imageFolder: _gameSettingsManager._customCharacterImageFolder.FullName);


            _characters.Add(character);
        }

        try
        {
            await _gameSettingsManager.CleanupUnusedImagesAsync().ConfigureAwait(false);
        }
        catch (Exception e)
        {
            // 图片清理失败不影响服务初始化，仅记录错误
            Debugger.Break();
            _logger.LogError(e, "Failed to cleanup unused images");
        }
    }

    /// <summary>
    /// 判断当前语言是否存在资源目录下的翻译文件。英语（en-us）始终视为无覆盖。
    /// </summary>
    /// <returns>存在可用翻译文件时为 <c>true</c>，此时 <c>_languageOverrideDirectory</c> 必定非空。</returns>
    [MemberNotNullWhen(true, nameof(_languageOverrideDirectory))]
    private bool LanguageOverrideAvailable()
    {
        var currentLanguage = _localizer.CurrentLanguage;

        _languageOverrideDirectory =
            new DirectoryInfo(Path.Combine(_assetsDirectory.FullName, "Languages", currentLanguage.LanguageCode));

        if (currentLanguage.LanguageCode == "en-us")
            return false;


        return _languageOverrideDirectory.Exists && _languageOverrideDirectory.GetFiles().Length != 0;
    }


    /// <summary>
    /// 读取资源目录下的指定 JSON 文件并反序列化为对象集合。
    /// </summary>
    /// <param name="fileName">相对于资源目录的文件名。</param>
    /// <param name="throwIfNotFound">文件不存在时是否抛出异常；否则返回空集合。</param>
    private Task<IEnumerable<T>> SerializeAsync<T>(string fileName, bool throwIfNotFound = true)
    {
        var objFilePath = Path.Combine(_assetsDirectory.FullName, fileName);

        return SerializeFileAsync<T>(filePath: objFilePath, throwIfNotFound: throwIfNotFound);
    }

    /// <summary>
    /// 读取指定路径的 JSON 文件并反序列化为对象集合。
    /// </summary>
    /// <param name="filePath">文件的完整路径。</param>
    /// <param name="throwIfNotFound">文件不存在时是否抛出异常；否则返回空集合。</param>
    private async Task<IEnumerable<T>> SerializeFileAsync<T>(string filePath, bool throwIfNotFound = true)
    {
        if (!File.Exists(filePath))
        {
            if (throwIfNotFound)
                throw new FileNotFoundException($"File not found at path: {filePath}");
            else
                return Array.Empty<T>();
        }

        return JsonSerializer.Deserialize<IEnumerable<T>>(
            await File.ReadAllTextAsync(filePath).ConfigureAwait(false),
            _jsonSerializerOptions) ?? throw new InvalidOperationException($"{filePath} is empty");
    }

    /// <summary>
    /// 内置 "Others" 合集的内部名。
    /// </summary>
    public string OtherCharacterInternalName => "Others";

    /// <summary>
    /// 创建内置的 "Others" 合集角色（用于存放无法归类的模组）。
    /// </summary>
    private Character getOthersCharacter()
    {
        var character = new Character
        {
            //Id = _otherCharacterId,
            InternalName = new InternalName(OtherCharacterInternalName),
            DisplayName = OtherCharacterInternalName,
            ReleaseDate = DateTime.MinValue,
            Rarity = -1,
            Regions = new List<IRegion>(),
            Keys = new[] { "others", "unknown" },
            ImageUri = new Uri(Path.Combine(_assetsDirectory.FullName, "Images", "Characters", "Others.png")),
            Element = Elements.AllElements[0],
            Class = Classes.AllClasses[0],
            IsMultiMod = true
        };
        AddDefaultSkin(character);
        return character;
    }

    /// <summary>
    /// 内置 "Gliders" 合集的内部名。
    /// </summary>
    public string GlidersCharacterInternalName => "Gliders";

    /// <summary>
    /// 创建内置的 "Gliders" 合集角色（风之翼类模组）。
    /// </summary>
    private Character getGlidersCharacter()
    {
        var character = new Character
        {
            //Id = _glidersCharacterId,
            InternalName = new InternalName(GlidersCharacterInternalName),
            DisplayName = GlidersCharacterInternalName,
            ReleaseDate = DateTime.MinValue,
            Rarity = -1,
            Regions = new List<IRegion>(),
            Keys = new[] { "gliders", "glider", "wings" },
            ImageUri = new Uri(Path.Combine(_assetsDirectory.FullName, "Images", "Characters",
                "Gliders.webp")),
            Element = Elements.AllElements[0],
            Class = Classes.AllClasses[0],
            IsMultiMod = true
        };
        AddDefaultSkin(character);
        return character;
    }

    /// <summary>
    /// 内置 "Weapons" 合集的内部名。
    /// </summary>
    public string WeaponsCharacterInternalName => "Weapons";

    /// <summary>
    /// 创建内置的 "Weapons" 合集角色（武器类模组）。
    /// </summary>
    private Character getWeaponsCharacter()
    {
        var character = new Character
        {
            //Id = _weaponsCharacterId,
            InternalName = new InternalName(WeaponsCharacterInternalName),
            DisplayName = WeaponsCharacterInternalName,
            ReleaseDate = DateTime.MinValue,
            Rarity = -1,
            Regions = new List<IRegion>(),
            Keys = new[] { "weapon", "claymore", "sword", "polearm", "catalyst", "bow" },
            ImageUri = new Uri(Path.Combine(_assetsDirectory.FullName, "Images", "Characters",
                "Weapons.webp")),
            Element = Elements.AllElements[0],
            Class = Classes.AllClasses[0],
            IsMultiMod = true
        };

        AddDefaultSkin(character);
        return character;
    }

    /// <summary>
    /// 为角色添加默认皮肤（内部名为 <c>Default_{角色内部名}</c>）。
    /// </summary>
    private void AddDefaultSkin(ICharacter character)
    {
        character.Skins.Add(new CharacterSkin(character)
        {
            InternalName = new InternalName("Default_" + character.InternalName),
            ModFilesName = "",
            DisplayName = "Default",
            Rarity = character.Rarity,
            ReleaseDate = character.ReleaseDate,
            Character = character,
            IsDefault = true
        });
    }


    /// <summary>
    /// 从语言目录读取覆盖文件，替换可命名对象的显示名（包含分类复数名与角色皮肤名）。
    /// 图片覆盖尚未实现，仅记录警告。
    /// </summary>
    /// <param name="fileName">语言目录下的 JSON 文件名。</param>
    /// <param name="nameables">要应用覆盖的对象集合。</param>
    private async Task MapDisplayNames(string fileName, IEnumerable<INameable> nameables)
    {
        var filePath = Path.Combine(_languageOverrideDirectory!.FullName, fileName);

        if (!File.Exists(filePath))
        {
            _logger.LogDebug("File {FileName} not found at path: {FilePath}, no translation available", fileName, filePath);
            return;
        }

        var json = JsonSerializer.Deserialize<ICollection<JsonOverride>>(
            await File.ReadAllTextAsync(filePath).ConfigureAwait(false),
            _jsonSerializerOptions);

        if (json is null)
            return;

        foreach (var nameable in nameables)
        {
            var jsonOverride = json.FirstOrDefault(x => nameable.InternalNameEquals(x.InternalName));
            if (jsonOverride is null)
            {
                _logger.LogDebug("Nameable {NameableName} not found in {FilePath}", nameable.InternalName, filePath);
                continue;
            }

            if (!jsonOverride.DisplayName.IsNullOrEmpty())
            {
                nameable.DisplayName = jsonOverride.DisplayName;
            }


            if (nameable is IImageSupport imageSupportedValue && !jsonOverride.Image.IsNullOrEmpty())
                _logger.LogWarning("Image override is not implemented");

            if (nameable is ICategory category && !jsonOverride.DisplayNamePlural.IsNullOrEmpty())
            {
                category.DisplayNamePlural = jsonOverride.DisplayNamePlural;
            }

            if (nameable is not ICharacter character)
                continue;

            character.Skins.ForEach(skin =>
            {
                var skinOverride =
                    jsonOverride?.InGameSkins?.FirstOrDefault(x =>
                        x.InternalName is not null &&
                        skin.InternalNameEquals(x.InternalName));

                if (skinOverride is null)
                {
                    _logger.LogDebug("Skin {SkinName} not found in {FilePath}", skin.InternalName, filePath);
                    return;
                }

                if (skinOverride.DisplayName.IsNullOrEmpty())
                    return;

                skin.DisplayName = skinOverride.DisplayName;

                if (skinOverride.Image.IsNullOrEmpty())
                    return;
                _logger.LogWarning("Image override is not implemented for character skins");
            });

            if (jsonOverride.RemoveExistingKeys is not null && jsonOverride.Keys is not null &&
                jsonOverride.Keys.Count != 0)
            {
                if (jsonOverride.RemoveExistingKeys.Value)
                {
                    character.Keys.Clear();
                }

                foreach (var jsonOverrideKey in jsonOverride.Keys)
                {
                    if (character.Keys.Contains(jsonOverrideKey))
                        continue;
                    character.Keys.Add(jsonOverrideKey);
                }
            }
        }
    }

    /// <summary>
    /// 将用户覆盖（显示名、多模组标记、关键字与图片）应用到角色实例。
    /// </summary>
    /// <param name="character">要修改的角色。</param>
    /// <param name="@override">已持久化的覆盖设置。</param>
    private async Task MapCustomOverrides(ICharacter character, JsonCharacterOverride @override)
    {
        if (!@override.DisplayName.IsNullOrEmpty())
            character.DisplayName = @override.DisplayName;

        if (@override.IsMultiMod is not null)
            character.IsMultiMod = @override.IsMultiMod.Value;

        if (@override.Keys is not null)
            character.Keys = @override.Keys.ToList();

        if (!@override.Image.IsNullOrEmpty())
        {
            // 以前保存的是完整图片路径，现在只保存文件名，因此需要同时兼容两种情况

            var uri = Uri.TryCreate(@override.Image, UriKind.Absolute, out var urii) ? urii : null;

            if (uri is not null)
            {
                character.ImageUri = uri;
            }
            else
            {
                var imagePath = await _gameSettingsManager.GetCharacterImageOverrideAsync(character.InternalName).ConfigureAwait(false);
                character.ImageUri = imagePath;
            }
        }
    }

    /// <summary>
    /// 语言切换事件处理器，重新应用所有对象的显示名覆盖。
    /// 注意：这是 <c>async void</c> 事件处理器，异常不会被调用方捕获。
    /// </summary>
    private async void LanguageChangedHandler(object? sender, EventArgs args)
    {
        if (!_initialized)
            return;

        // async void 事件处理器的异常会直接抛到同步上下文（WinUI 下等于未处理异常，可能导致进程退出），
        // 因此必须在此处全量捕获。
        try
        {
            _logger.LogDebug("Language changed to {Language}", _localizer.CurrentLanguage.LanguageCode);

            _languageOverrideDirectory =
                new DirectoryInfo(Path.Combine(_assetsDirectory.FullName, "Languages",
                    _localizer.CurrentLanguage.LanguageCode));

            if (_localizer.CurrentLanguage.LanguageCode == "en-us")
            {
                _languageOverrideDirectory = new DirectoryInfo(Path.Combine(_assetsDirectory.FullName));
            }

            // 五个文件各自对应不同的对象集合，互不干扰，可并行应用显示名覆盖。
            await Task.WhenAll(
                MapDisplayNames("characters.json", _characters.ToEnumerable()),
                MapDisplayNames("npcs.json", _npcs.ToEnumerable()),
                MapDisplayNames("elements.json", Elements.AllElements),
                MapDisplayNames("weaponClasses.json", Classes.AllClasses),
                MapDisplayNames("regions.json", Regions.AllRegions)).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to re-apply display name overrides after language change");
        }
    }

    /// <summary>
    /// 将 JSON 中声明的可修改对象映射为指定分类下的对象集合。
    /// </summary>
    /// <param name="jsonFileName">相对于资源目录的 JSON 文件名。</param>
    /// <param name="imageFolder">图片所在目录。</param>
    /// <param name="category">对象所属分类。</param>
    /// <returns>映射后的对象数组。</returns>
    private async Task<IModdableObject[]> BaseModdableObjectMapper(string jsonFileName, string imageFolder,
        ICategory category)
    {
        var jsonBaseModdableObjects = await SerializeAsync<JsonBaseModdableObject>(jsonFileName).ConfigureAwait(false);

        var list = new List<IModdableObject>();

        foreach (var jsonBaseModdableObject in jsonBaseModdableObjects)
        {
            var moddableObject = BaseModdableObject
                .FromJson(jsonBaseModdableObject, category, imageFolder);

            list.Add(moddableObject);
        }

        return list.ToArray();
    }

    /// <summary>
    /// 校验所有可修改对象的内部名是否唯一，存在重复时抛出异常。
    /// </summary>
    /// <exception cref="InvalidOperationException">存在重复内部名时抛出。</exception>
    private void CheckIfDuplicateInternalNameExists()
    {
        var allNameables = GetAllModdableObjects(GetOnly.Both);

        var duplicates = allNameables
            .GroupBy(x => x.InternalName)
            .Where(g => g.Count() > 1)
            .Select(y => y.Key)
            .ToList();

        if (duplicates.Count != 0)
            throw new InvalidOperationException(
                $"Duplicate internal names found: {string.Join(", ", duplicates)}");
    }
}

/// <summary>
/// 地区集合，负责从 JSON 初始化并应用语言覆盖。
/// </summary>
public class Regions
{
    private readonly List<Region> _regions;

    /// <summary>
    /// 所有地区。
    /// </summary>
    public IReadOnlyCollection<IRegion> AllRegions => _regions;

    private readonly ILogger<Regions> _logger;

    private Regions(List<Region> regions, ILogger<Regions> logger)
    {
        _regions = regions;
        _logger = logger;
    }

    /// <summary>
    /// 从 JSON 配置初始化地区集合。
    /// </summary>
    /// <param name="regions">地区 JSON 配置。</param>
    /// <param name="logger">日志记录器。</param>
    /// <returns>初始化后的地区集合。</returns>
    /// <exception cref="InvalidOperationException">内部名或显示名为空时抛出。</exception>
    internal static Regions InitializeRegions(IEnumerable<JsonRegion> regions, ILogger<Regions> logger)
    {
        var regionsList = new List<Region>();
        foreach (var region in regions)
        {
            if (string.IsNullOrWhiteSpace(region.InternalName) ||
                string.IsNullOrWhiteSpace(region.DisplayName))
                throw new InvalidOperationException("Region has invalid data");

            regionsList.Add(new Region(region.InternalName, region.DisplayName));
        }

        return new Regions(regionsList, logger);
    }

    /// <summary>
    /// 应用语言覆盖文件中的地区显示名。
    /// </summary>
    /// <param name="regions">包含覆盖显示名的地区配置。</param>
    internal void InitializeLanguageOverrides(IEnumerable<JsonRegion> regions)
    {
        foreach (var region in regions)
        {
            var regionToOverride = _regions.FirstOrDefault(x => x.InternalName == region.InternalName);
            if (regionToOverride == null)
            {
                _logger.LogDebug("Region {RegionName} not found in regions list", region.InternalName);
                continue;
            }

            if (string.IsNullOrWhiteSpace(region.DisplayName))
            {
                _logger.LogWarning("Region {RegionName} has invalid display name", region.InternalName);
                continue;
            }

            regionToOverride.DisplayName = region.DisplayName;
        }
    }
}

/// <summary>
/// 游戏职业集合，初始化时自动包含 "None" 占位项。
/// </summary>
internal class Classes : BaseMapper<Class>
{
    /// <summary>
    /// 所有游戏职业。
    /// </summary>
    public IReadOnlyList<IGameClass> AllClasses => _values;

    /// <summary>
    /// 初始化职业集合，并预置内置的 "None" 职业。
    /// </summary>
    /// <param name="name">集合名称（同时作为图片子目录名）。</param>
    /// <param name="logger">日志记录器。</param>
    public Classes(string name, ILogger logger) : base(name, logger)
    {
        _values.Add(new Class()
        {
            DisplayName = "None",
            InternalName = new InternalName("None")
        });
    }
}

/// <summary>
/// 属性元素集合，初始化时自动包含 "None" 占位项。
/// </summary>
internal class Elements : BaseMapper<Element>
{
    /// <summary>
    /// 所有属性元素。
    /// </summary>
    public IReadOnlyList<IGameElement> AllElements => _values;

    /// <summary>
    /// 初始化元素集合，并预置内置的 "None" 元素。
    /// </summary>
    /// <param name="name">集合名称（同时作为图片子目录名）。</param>
    /// <param name="logger">日志记录器。</param>
    public Elements(string name, ILogger logger) : base(name, logger)
    {
        _values.Add(new Element()
        {
            DisplayName = "None",
            InternalName = new InternalName("None")
        });
    }
}

/// <summary>
/// 可命名对象集合的通用基类，负责初始化、图片解析与语言覆盖。
/// </summary>
/// <typeparam name="T">集合元素类型。</typeparam>
internal abstract class BaseMapper<T> where T : class, INameable, new()
{
    /// <summary>
    /// 集合名称，同时作为图片子目录名。
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// 映射结果集合。
    /// </summary>
    protected readonly List<T> _values;

    private readonly ILogger _logger;

    /// <summary>
    /// 初始化映射器。
    /// </summary>
    /// <param name="name">集合名称（同时作为图片子目录名）。</param>
    /// <param name="logger">日志记录器。</param>
    protected BaseMapper(string name, ILogger logger)
    {
        _values = new List<T>();
        Name = name;
        _logger = logger;
    }

    /// <summary>
    /// 根据 JSON 配置填充集合，并尝试为支持图片的元素解析图标。
    /// </summary>
    /// <param name="newValues">JSON 配置集合。</param>
    /// <param name="assetsDirectory">游戏资源目录。</param>
    /// <exception cref="InvalidOperationException">内部名或显示名为空时抛出。</exception>
    internal void Initialize(IEnumerable<JsonBaseNameable> newValues, string assetsDirectory)
    {
        foreach (var value in newValues)
        {
            if (string.IsNullOrWhiteSpace(value.InternalName) ||
                string.IsNullOrWhiteSpace(value.DisplayName))
                throw new InvalidOperationException($"{Name} has invalid data");

            var newValue = new T()
            {
                DisplayName = value.DisplayName,
                InternalName = new InternalName(value.InternalName)
            };

            // 检查 T 是否为 IImageSupport 类型
            if (newValue is IImageSupport imageSupport && value is JsonElement element &&
                !element.Image.IsNullOrEmpty())
            {
                var imageFolder = Path.Combine(assetsDirectory, "Images", Name);

                var imageUri = Uri.TryCreate(Path.Combine(imageFolder, element.Image), UriKind.Absolute,
                    out var uri)
                    ? uri
                    : null;

                if (imageUri is null)
                    _logger.LogWarning("Image {Image} for {Name} {ElementName} is invalid", element.Image, Name,
                        newValue.DisplayName);

                if (!File.Exists(imageUri?.LocalPath ?? string.Empty))
                {
                    _logger.LogDebug("Image {Image} for {Name} {ElementName} does not exist", element.Image, Name,
                        newValue.DisplayName);
                    // 注意：此处提前返回会跳过当前元素之后的剩余元素
                    return;
                }

                imageSupport.ImageUri = imageUri;
            }

            _values.Add(newValue);
        }
    }

    /// <summary>
    /// 应用语言覆盖文件中的显示名。
    /// </summary>
    /// <param name="overrideValues">包含覆盖显示名的配置集合。</param>
    internal void InitializeLanguageOverrides(IEnumerable<JsonBaseNameable> overrideValues)
    {
        foreach (var value in overrideValues)
        {
            var regionToOverride = _values.FirstOrDefault(x => x.InternalName == value.InternalName);
            if (regionToOverride == null)
            {
                _logger.LogDebug("Region {Name} not found in regions list", Name);
                continue;
            }

            if (string.IsNullOrWhiteSpace(value.DisplayName))
            {
                _logger.LogWarning("Region {Name} has invalid display name", Name);
                continue;
            }

            regionToOverride.DisplayName = value.DisplayName;
        }
    }
}

/// <summary>
/// 包装可修改对象并附加启用状态。
/// </summary>
/// <typeparam name="T">可修改对象类型。</typeparam>
internal sealed class Enableable<T> where T : IModdableObject
{
    /// <summary>
    /// 创建包装实例。
    /// </summary>
    /// <param name="moddableObject">被包装的对象。</param>
    /// <param name="isEnabled">初始启用状态。</param>
    public Enableable(T moddableObject, bool isEnabled = true)
    {
        ModdableObject = moddableObject;
        IsEnabled = isEnabled;
    }

    /// <summary>
    /// 对象是否启用。
    /// </summary>
    public bool IsEnabled { get; internal set; }

    /// <summary>
    /// 被包装的对象。
    /// </summary>
    public T ModdableObject { get; init; }

    /// <summary>
    /// 隐式转换为被包装的对象。
    /// </summary>
    public static implicit operator T(Enableable<T> enableable) => enableable.ModdableObject;

    /// <summary>
    /// 隐式将对象包装为启用状态。
    /// </summary>
    public static implicit operator Enableable<T>(T moddableObject) => new(moddableObject);

    /// <summary>
    /// 返回启用状态与对象内部名的可读描述。
    /// </summary>
    public override string ToString() => $"Enabled: {IsEnabled} | {ModdableObject.InternalName}";
}

/// <summary>
/// 带启用状态的包装对象列表，提供按启用状态过滤与移除的能力。
/// </summary>
/// <typeparam name="T">可修改对象类型。</typeparam>
internal sealed class EnableableList<T> : List<Enableable<T>> where T : IModdableObject
{
    /// <summary>
    /// 使用已有的启用状态包装集合初始化列表。
    /// </summary>
    /// <param name="enableables">初始元素。</param>
    public EnableableList(IEnumerable<Enableable<T>> enableables) : base(enableables)
    {
    }

    /// <summary>
    /// 初始化空列表。
    /// </summary>
    public EnableableList()
    {
    }

    /// <summary>
    /// 隐式转换为对象列表（忽略启用状态）。
    /// </summary>
    public static implicit operator List<T>(EnableableList<T> enableableList) =>
        enableableList.Select(x => x.ModdableObject).ToList();

    /// <summary>
    /// 隐式将对象列表包装为默认启用状态。
    /// </summary>
    public static implicit operator EnableableList<T>(List<T> moddableObjects) =>
        new(moddableObjects.Select(x => new Enableable<T>(x)));

    /// <summary>
    /// 取出所有被包装的对象（忽略启用状态）。
    /// </summary>
    public IEnumerable<T> ToEnumerable() => this.Select(x => x.ModdableObject);

    /// <summary>
    /// 取出所有已启用的对象。
    /// </summary>
    public IEnumerable<T> WhereEnabled() => this.Where(x => x.IsEnabled).Select(x => x.ModdableObject);

    /// <summary>
    /// 取出所有已禁用的对象。
    /// </summary>
    public IEnumerable<T> WhereDisabled() => this.Where(x => !x.IsEnabled).Select(x => x.ModdableObject);

    /// <summary>
    /// 按启用状态过滤对象。
    /// </summary>
    /// <param name="type">过滤条件。</param>
    public IEnumerable<T> GetOfType(GetOnly type) => type switch
    {
        GetOnly.Enabled => WhereEnabled(),
        GetOnly.Disabled => WhereDisabled(),
        _ => ToEnumerable()
    };


    /// <inheritdoc cref="List{T}.Remove"/>
    public bool Remove(T moddableObject)
    {
        var enabledWrapper = this.FirstOrDefault(e => moddableObject.Equals(e.ModdableObject));

        if (enabledWrapper is null)
            return false;

        return base.Remove(enabledWrapper);
    }
}