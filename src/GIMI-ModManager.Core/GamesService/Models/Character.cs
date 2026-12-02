using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.Core.GamesService.JsonModels;
using GIMI_ModManager.Core.Helpers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Diagnostics;

namespace GIMI_ModManager.Core.GamesService.Models;

/// <summary>
/// 角色的具体实现，包含职业、元素、地区、关键字与皮肤信息。
/// </summary>
[DebuggerDisplay("{" + nameof(DisplayName) + "}")]
public class Character : ICharacter, IEquatable<Character>
{
    private Uri? _imageUri;

    /// <summary>
    /// 所属分类，固定为角色分类。
    /// </summary>
    public ICategory ModCategory { get; } = Category.CreateForCharacter();

    /// <summary>
    /// 角色的唯一内部名。
    /// </summary>
    public InternalName InternalName { get; init; } = null!;

    /// <summary>
    /// 用于匹配模组文件夹的名称。
    /// </summary>
    public string ModFilesName { get; set; } = string.Empty;

    /// <summary>
    /// 是否为多模组合集。
    /// </summary>
    public bool IsMultiMod { get; set; }

    /// <summary>
    /// 用户可见的显示名。
    /// </summary>
    public string DisplayName { get; set; } = null!;

    /// <summary>
    /// 角色稀有度，-1 表示未设置。
    /// </summary>
    public int Rarity { get; internal set; }

    /// <summary>
    /// 是否为用户创建的自定义角色。
    /// </summary>
    public bool IsCustomModObject { get; private init; }

    /// <summary>
    /// 角色图片的 URI。设置时会同步更新默认皮肤的图片。
    /// </summary>
    public Uri? ImageUri
    {
        get => _imageUri;
        set
        {
            _imageUri = value;
            if (Skins.Count == 0)
                return;
            // 默认皮肤（首个皮肤）与角色共享同一张图片
            Skins.First(sk => sk.IsDefault).ImageUri = value;
        }
    }

    /// <summary>
    /// 角色的未修改版本。
    /// </summary>
    public ICharacter DefaultCharacter { get; internal set; } = null!;

    /// <summary>
    /// 角色所属游戏职业。
    /// </summary>
    public IGameClass Class { get; internal set; } = null!;

    /// <summary>
    /// 角色属性元素。
    /// </summary>
    public IGameElement Element { get; internal set; } = null!;

    /// <summary>
    /// 用于搜索匹配的额外关键字。
    /// </summary>
    public ICollection<string> Keys { get; set; } = Array.Empty<string>();

    /// <summary>
    /// 角色上线日期。
    /// </summary>
    public DateTime? ReleaseDate { get; set; }

    /// <summary>
    /// 角色所属地区集合。
    /// </summary>
    public ICollection<IRegion> Regions { get; internal set; } = Array.Empty<IRegion>();

    /// <summary>
    /// 角色皮肤集合，首个元素为默认皮肤。
    /// </summary>
    public ICollection<ICharacterSkin> Skins { get; internal set; } = new List<ICharacterSkin>();

    /// <summary>
    /// 返回显示名与内部名的可读描述。
    /// </summary>
    public override string ToString()
    {
        return $"{DisplayName} ({InternalName})";
    }

    /// <summary>
    /// 从角色 JSON 配置创建角色构建器，并添加默认皮肤与额外皮肤。
    /// </summary>
    /// <param name="jsonCharacter">角色 JSON 配置。</param>
    /// <param name="isCustomObject">是否标记为用户自定义角色。</param>
    /// <returns>用于后续设置地区/元素/职业的构建器。</returns>
    /// <exception cref="InvalidJsonConfigException">JSON 中缺少内部名时抛出。</exception>
    internal static CharacterBuilder FromJson(JsonCharacter jsonCharacter, bool isCustomObject = false)
    {
        var internalName = jsonCharacter.InternalName ??
                           throw new InvalidJsonConfigException("InternalName can never be missing or null");

        var character = new Character
        {
            InternalName = new InternalName(jsonCharacter.InternalName),
            ModFilesName = jsonCharacter.ModFilesName ?? string.Empty,
            DisplayName = jsonCharacter.DisplayName ?? internalName,
            IsMultiMod = jsonCharacter.IsMultiMod ?? false,
            Keys = jsonCharacter.Keys ?? Array.Empty<string>(),
            Rarity = jsonCharacter.Rarity is >= 0 and <= 10 ? jsonCharacter.Rarity.Value : -1,
            ReleaseDate = DateTime.TryParse(jsonCharacter.ReleaseDate, out var date) ? date : DateTime.MaxValue,
            Skins = new List<ICharacterSkin>(),
            IsCustomModObject = isCustomObject
        };

        // 添加默认皮肤
        character.Skins.Add(CreateDefaultSkin(character));


        if (jsonCharacter.InGameSkins == null)
            return new CharacterBuilder(character, jsonCharacter);

        // 添加额外的皮肤
        foreach (var jsonCharacterInGameSkin in jsonCharacter.InGameSkins)
        {
            var skin = CharacterSkin.FromJson(character, jsonCharacterInGameSkin);
            character.Skins.Add(skin);
        }

        return new CharacterBuilder(character, jsonCharacter);
    }


    //internal static CharacterBuilder FromCustomCharacter(InternalCreateCharacterRequest createCharacterRequest)
    //{
    //    if (string.IsNullOrWhiteSpace(createCharacterRequest.InternalName))
    //        throw new InvalidModdableObjectException("InternalName cannot be null or empty");

    //    var character = new Character
    //    {
    //        InternalName = createCharacterRequest.InternalName,
    //        ModFilesName = createCharacterRequest.ModFilesName ?? string.Empty,
    //        DisplayName = createCharacterRequest.DisplayName ?? createCharacterRequest.InternalName,
    //        IsMultiMod = createCharacterRequest.IsMultiMod,
    //        Keys = createCharacterRequest.Keys?.ToArray() ?? [],
    //        Rarity = createCharacterRequest.Rarity is >= 0 and <= 5 ? createCharacterRequest.Rarity : -1,
    //        ReleaseDate = createCharacterRequest.ReleaseDate ?? DateTime.MaxValue,
    //        Skins = new List<ICharacterSkin>()
    //    };

    //    // Add default skin
    //    character.Skins.Add(CreateDefaultSkin(character));

    //    return new CharacterBuilder(character, createCharacterRequest);
    //}

    /// <summary>
    /// 将自定义角色的持久化设置转换为角色 JSON 配置，并构建角色。
    /// </summary>
    /// <param name="internalName">角色内部名。</param>
    /// <param name="jsonCustomCharacter">自定义角色设置。</param>
    /// <returns>用于后续设置地区/元素/职业的构建器。</returns>
    internal static CharacterBuilder FromJson(string internalName, JsonCustomCharacter jsonCustomCharacter)
    {
        var jsonCharacter = new JsonCharacter()
        {
            InternalName = internalName,
            DisplayName = jsonCustomCharacter.DisplayName,
            Keys = jsonCustomCharacter.Keys,
            Image = jsonCustomCharacter.Image,
            Rarity = jsonCustomCharacter.Rarity,
            Element = jsonCustomCharacter.Element,
            Class = jsonCustomCharacter.Class,
            Region = jsonCustomCharacter.Region,
            ReleaseDate = jsonCustomCharacter.ReleaseDate,
            ModFilesName = jsonCustomCharacter.ModFilesName,
            IsMultiMod = jsonCustomCharacter.IsMultiMod
        };

        return FromJson(jsonCharacter, isCustomObject: true);
    }


    /// <summary>
    /// 移除除默认皮肤外的所有皮肤并返回它们，同时把当前角色快照为默认角色。
    /// </summary>
    /// <returns>被移除的额外皮肤。</returns>
    internal IEnumerable<ICharacterSkin> ClearAndReturnSkins()
    {
        var skins = Skins.Where(s => !s.IsDefault).ToArray();

        var defaultSkin = Skins.First(s => s.IsDefault);

        Skins.Clear();

        Skins.Add(defaultSkin);

        DefaultCharacter = Clone();

        return skins;
    }

    /// <summary>
    /// 以指定皮肤为基础创建独立角色，用于将皮肤作为独立模组目标。
    /// </summary>
    /// <param name="characterSkin">源皮肤，不能是默认皮肤。</param>
    /// <returns>新的角色实例。</returns>
    /// <exception cref="InvalidOperationException">传入默认皮肤时抛出。</exception>
    internal Character FromCharacterSkin(ICharacterSkin characterSkin)
    {
        if (characterSkin.IsDefault)
            throw new InvalidOperationException("Cannot create character from default skin");

        var character = Clone(characterSkin.InternalName);

        character.ModFilesName = characterSkin.ModFilesName;
        character.DisplayName = DisplayName + " " + characterSkin.DisplayName;
        character.Keys = new List<string>() { DisplayName, InternalName };
        character.Rarity = characterSkin.Rarity is > 0 and <= 5 ? characterSkin.Rarity : character.Rarity;
        character.ReleaseDate = characterSkin.ReleaseDate == DateTime.MaxValue ? ReleaseDate : character.ReleaseDate;
        character.ImageUri = characterSkin.ImageUri;

        character.Skins = new List<ICharacterSkin>() { CreateDefaultSkin(character) };
        character.DefaultCharacter = character.Clone();

        return character;
    }

    /// <summary>
    /// 创建当前角色的副本（皮肤也会被复制）。
    /// </summary>
    /// <param name="internalName">可选的新内部名，未指定时沿用原内部名。</param>
    /// <returns>新的角色实例。</returns>
    internal Character Clone(InternalName? internalName = null)
    {
        return new Character
        {
            InternalName = internalName ?? InternalName,
            ModFilesName = ModFilesName,
            DisplayName = DisplayName,
            IsMultiMod = IsMultiMod,
            Keys = Keys.ToArray(),
            Rarity = Rarity,
            ReleaseDate = ReleaseDate,
            Skins = Skins.Select(skin => skin.Clone()).ToArray(),
            Class = Class,
            Element = Element,
            Regions = Regions.ToArray(),
            ImageUri = ImageUri,
            IsCustomModObject = IsCustomModObject
        };
    }

    /// <summary>
    /// 创建与角色关联的默认皮肤。
    /// </summary>
    /// <summary>
    /// 创建与角色关联的默认皮肤。
    /// </summary>
    private static ICharacterSkin CreateDefaultSkin(Character character) =>
        new CharacterSkin(character)
        {
            InternalName = new InternalName("Default_" + character.InternalName),
            ModFilesName = character.ModFilesName,
            ImageUri = character.ImageUri,
            DisplayName = "Default",
            Rarity = character.Rarity,
            ReleaseDate = character.ReleaseDate,
            Character = character,
            IsDefault = true
        };

    /// <summary>
    /// 供 JSON 反序列化使用的无参构造函数。
    /// </summary>
    internal Character()
    {
    }

    /// <summary>
    /// 使用内部名与显示名创建角色，并将职业与元素初始化为占位值。
    /// </summary>
    /// <param name="internalName">角色内部名。</param>
    /// <param name="displayName">角色显示名。</param>
    public Character(string internalName, string displayName)
    {
        InternalName = new InternalName(internalName);
        DisplayName = displayName;
        Class = Models.Class.NoneClass();
        Element = Models.Element.NoneElement();
    }


    /// <summary>
    /// 角色 JSON 配置无效时引发的异常。
    /// </summary>
    public class InvalidJsonConfigException : Exception
    {
        /// <summary>
        /// 使用指定错误信息初始化异常。
        /// </summary>
        /// <param name="message">错误信息。</param>
        public InvalidJsonConfigException(string message) : base(message)
        {
        }
    }

    /// <summary>
    /// 按内部名（不区分大小写）判断两个角色是否相等。
    /// </summary>
    /// <param name="other">要比较的角色。</param>
    /// <returns>内部名相等时返回 <c>true</c>。</returns>
    public bool Equals(Character? other)
    {
        if (ReferenceEquals(null, other))
            return false;
        if (ReferenceEquals(this, other))
            return true;
        return string.Equals(InternalName, other.InternalName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 按内部名（不区分大小写）判断与角色接口实例是否相等。
    /// </summary>
    /// <param name="other">要比较的角色。</param>
    /// <returns>内部名相等时返回 <c>true</c>。</returns>
    public bool Equals(ICharacter? other)
    {
        if (ReferenceEquals(null, other))
            return false;
        if (ReferenceEquals(this, other))
            return true;
        return string.Equals(InternalName, other.InternalName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 按内部名（不区分大小写）判断与可修改对象是否相等。
    /// </summary>
    /// <param name="other">要比较的对象。</param>
    /// <returns>内部名相等时返回 <c>true</c>。</returns>
    public bool Equals(IModdableObject? other)
    {
        if (ReferenceEquals(null, other))
            return false;
        if (ReferenceEquals(this, other))
            return true;
        return string.Equals(InternalName, other.InternalName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 按内部名判断与可命名对象是否相等。
    /// </summary>
    /// <param name="other">要比较的对象。</param>
    /// <returns>内部名相等时返回 <c>true</c>。</returns>
    public bool Equals(INameable? other)
    {
        return InternalName.DefaultEquatable(this, other);
    }

    /// <summary>
    /// 比较当前对象与指定对象是否相等。
    /// </summary>
    /// <param name="obj">要比较的对象。</param>
    /// <returns>为同一实例或同为 <see cref="Character"/> 且内部名相等时返回 <c>true</c>。</returns>
    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj) || obj is Character other && Equals(other);
    }

    /// <summary>
    /// 获取基于内部名（忽略大小写）的哈希码。
    /// </summary>
    /// <returns>内部名忽略大小写时的哈希码。</returns>
    public override int GetHashCode()
    {
        // ReSharper disable once NonReadonlyMemberInGetHashCode
        return StringComparer.OrdinalIgnoreCase.GetHashCode(InternalName);
    }

    /// <summary>
    /// 比较两个角色是否相等。
    /// </summary>
    public static bool operator ==(Character? left, Character? right)
    {
        return Equals(left, right);
    }

    /// <summary>
    /// 比较两个角色是否不相等。
    /// </summary>
    public static bool operator !=(Character? left, Character? right)
    {
        return !Equals(left, right);
    }
}

/// <summary>
/// 角色构建器：将 JSON 中的地区/职业/元素名称解析为实际对象，并完成图片映射。
/// 必须在调用 <see cref="CreateCharacter"/> 之前设置地区、职业与元素。
/// </summary>
internal sealed class CharacterBuilder
{
    private readonly Character _character;
    private readonly string[]? _regions;
    private readonly string? _class;
    private readonly string? _element;
    private readonly string? _image;
    private readonly JsonCharacterSkin[]? _jsonCharacterSkins;

    private readonly ILogger<CharacterBuilder> _logger;

    private bool _regionSet;
    private bool _classSet;
    private bool _elementSet;

    /// <summary>
    /// 创建构建器。
    /// </summary>
    /// <param name="character">要构建的角色实例。</param>
    /// <param name="jsonCharacter">角色 JSON 配置。</param>
    /// <param name="logger">可选日志记录器。</param>
    public CharacterBuilder(Character character, JsonCharacter jsonCharacter,
        ILogger<CharacterBuilder>? logger = null)
    {
        _character = character;
        _regions = jsonCharacter.Region;
        _class = jsonCharacter.Class;
        _element = jsonCharacter.Element;
        _image = jsonCharacter.Image;
        _jsonCharacterSkins = jsonCharacter.InGameSkins;
        _logger = logger ?? NullLogger<CharacterBuilder>.Instance;
    }

    /// <summary>
    /// 将 JSON 中的地区内部名映射为地区对象，未匹配的地区仅记录调试日志。
    /// </summary>
    /// <param name="regions">可用的地区列表。</param>
    /// <returns>当前构建器，便于链式调用。</returns>
    /// <exception cref="InvalidOperationException">重复设置地区或地区名为空时抛出。</exception>
    public CharacterBuilder SetRegion(IReadOnlyCollection<IRegion> regions)
    {
        if (_regionSet)
            throw new InvalidOperationException("Region already set");

        var connectedRegions = new List<IRegion>();

        foreach (var internalRegionName in _regions ?? Array.Empty<string>())
        {
            if (string.IsNullOrWhiteSpace(internalRegionName))
                throw new InvalidOperationException("Region cannot be null or empty");

            var region = regions.FirstOrDefault(region =>
                region.InternalName.Equals(internalRegionName));

            if (region is not null)
            {
                connectedRegions.Add(region);
            }
            else
                _logger.LogDebug("Region {Region} not found in regions list", internalRegionName);
        }

        _character.Regions = connectedRegions;

        if (connectedRegions.Count == 0)
            _logger.LogDebug("No regions found for character {Character}", _character.DisplayName);

        _regionSet = true;
        return this;
    }

    /// <summary>
    /// 将 JSON 中的职业内部名映射为职业对象，未匹配时使用占位职业。
    /// </summary>
    /// <param name="gameClasses">可用的职业列表。</param>
    /// <returns>当前构建器，便于链式调用。</returns>
    /// <exception cref="InvalidOperationException">重复设置职业时抛出。</exception>
    public CharacterBuilder SetClass(IReadOnlyCollection<IGameClass> gameClasses)
    {
        if (_classSet)
            throw new InvalidOperationException("Class already set");

        _character.Class = gameClasses.FirstOrDefault(gameClass =>
                               gameClass.InternalNameEquals(_class))
                           ?? Class.NoneClass();

        _classSet = true;
        return this;
    }

    /// <summary>
    /// 将 JSON 中的元素内部名映射为元素对象，未匹配时使用占位元素。
    /// </summary>
    /// <param name="elements">可用的元素列表。</param>
    /// <returns>当前构建器，便于链式调用。</returns>
    /// <exception cref="InvalidOperationException">重复设置元素时抛出。</exception>
    public CharacterBuilder SetElement(IReadOnlyCollection<IGameElement> elements)
    {
        if (_elementSet)
            throw new InvalidOperationException("Element already set");

        _character.Element = elements.FirstOrDefault(element =>
                                 element.InternalNameEquals(_element))
                             ?? Element.NoneElement();


        _elementSet = true;
        return this;
    }


    /// <summary>
    /// 根据目录与文件名解析图片 URI，文件不存在时返回 <c>null</c>。
    /// </summary>
    private Uri? GetImage(string imageFolder, string? image)
    {
        if (image.IsNullOrEmpty())
            return null;

        var imagePath = Path.Combine(imageFolder, image);
        if (File.Exists(imagePath))
            return new Uri(imagePath);

        _logger.LogDebug("Image {Image} for {Name} {CharacterName} is invalid", image, _character.DisplayName,
            _character.InternalName);
        return null;
    }

    /// <summary>
    /// 完成角色构建：校验必需项、设置角色与皮肤图片，并将当前角色快照为默认角色。
    /// </summary>
    /// <param name="imageFolder">角色图片目录，为 <c>null</c> 时不设置角色图片。</param>
    /// <param name="characterSkinImageFolder">皮肤图片目录，为 <c>null</c> 时不设置皮肤图片。</param>
    /// <returns>构建完成的角色。</returns>
    /// <exception cref="InvalidOperationException">地区、职业或元素未设置时抛出。</exception>
    public Character CreateCharacter(string? imageFolder = null, string? characterSkinImageFolder = null)
    {
        if (!_regionSet)
            throw new InvalidOperationException("Region not set");

        if (!_classSet)
            throw new InvalidOperationException("Class not set");

        if (!_elementSet)
            throw new InvalidOperationException("Element not set");

        if (!_image.IsNullOrEmpty() && !imageFolder.IsNullOrEmpty())
        {
            // 设置图片
            _character.ImageUri = GetImage(imageFolder, _image);

            _character.Skins.First().ImageUri = _character.ImageUri;
        }


        foreach (var characterSkin in _character.Skins)
        {
            var jsonCharacterSkin = _jsonCharacterSkins?.FirstOrDefault(skin => skin.InternalName is not null &&
                                                                                skin.InternalName.Equals(characterSkin.InternalName,
                                                                                    StringComparison.OrdinalIgnoreCase));

            if (jsonCharacterSkin is null || characterSkinImageFolder.IsNullOrEmpty())
                continue;

            characterSkin.ImageUri = GetImage(characterSkinImageFolder, jsonCharacterSkin.Image);
        }


        _character.DefaultCharacter = _character.Clone();

        return _character;
    }
}