using JASM.ModManager.Core.Contracts.Entities;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.GamesService.Models;
using JASM.ModManager.Core.GamesService.Requests;

namespace JASM.ModManager.Core.GamesService;

/// <summary>
/// 游戏数据服务，负责加载游戏资源、管理可修改对象及其用户覆盖设置。
/// </summary>
public interface IGameService
{
    /// <summary>
    /// 当前游戏的元信息。
    /// </summary>
    public GameInfo GameInfo { get; }

    /// <summary>
    /// 游戏全名。
    /// </summary>
    public string GameName { get; }

    /// <summary>
    /// 游戏简称。
    /// </summary>
    public string GameShortName { get; }

    /// <summary>
    /// 游戏图标的完整文件路径。
    /// </summary>
    public string GameIcon { get; }

    /// <summary>
    /// 用户覆盖设置文件（GameService.json）的完整路径。
    /// </summary>
    public string GameServiceSettingsFilePath { get; }

    /// <summary>
    /// GameBanana 页面地址。
    /// </summary>
    public Uri GameBananaUrl { get; }

    /// <summary>
    /// 读取指定游戏在资源目录中的元信息。
    /// </summary>
    /// <param name="game">要读取的游戏。</param>
    /// <returns>游戏元信息；game.json 不存在时返回 <c>null</c>。</returns>
    public Task<GameInfo?> GetGameInfoAsync(SupportedGames game);

    /// <summary>
    /// 服务完成初始化后触发。
    /// </summary>
    public event EventHandler? Initialized;

    /// <summary>
    /// 在完整初始化之前读取可修改对象的内部名，用于提前枚举模组目录。
    /// </summary>
    /// <param name="assetsDirectory">游戏资源目录。</param>
    /// <returns>各预定义分类 JSON 中声明的内部名集合。</returns>
    public Task<ICollection<InternalName>> PreInitializedReadModObjectsAsync(string assetsDirectory);

    /// <summary>
    /// 使用指定目录初始化游戏服务。
    /// </summary>
    /// <param name="assetsDirectory">游戏资源目录。</param>
    /// <param name="localSettingsDirectory">本地设置目录。</param>
    public Task InitializeAsync(string assetsDirectory, string localSettingsDirectory);

    /// <summary>
    /// 使用完整的初始化选项初始化游戏服务。
    /// </summary>
    /// <param name="options">初始化选项。</param>
    public Task InitializeAsync(InitializationOptions options);

    /// <summary>
    /// 为预定义角色设置用户覆盖值。
    /// </summary>
    /// <param name="character">要修改的角色。</param>
    /// <param name="request">覆盖请求。</param>
    public Task SetCharacterOverrideAsync(ICharacter character, OverrideCharacterRequest request);

    /// <summary>
    /// 禁用预定义角色，使其从可用列表中隐藏。
    /// </summary>
    /// <param name="character">要禁用的角色。</param>
    public Task DisableCharacterAsync(ICharacter character);

    /// <summary>
    /// 重新启用预定义角色。
    /// </summary>
    /// <param name="character">要启用的角色。</param>
    public Task EnableCharacterAsync(ICharacter character);

    /// <summary>
    /// 清除预定义角色的所有用户覆盖，恢复为默认值。
    /// </summary>
    /// <param name="character">要重置的角色。</param>
    public Task ResetOverrideForCharacterAsync(ICharacter character);


    /// <summary>
    /// 创建自定义角色并持久化到设置文件。
    /// </summary>
    /// <param name="characterRequest">创建参数。</param>
    /// <returns>创建的角色。</returns>
    public Task<ICharacter> CreateCharacterAsync(CreateCharacterRequest characterRequest);

    /// <summary>
    /// 生成角色的 JSON 导出内容，不会持久化角色。
    /// </summary>
    /// <param name="characterRequest">创建参数。</param>
    /// <returns>序列化后的 JSON 文本及对应的角色实例。</returns>
    public Task<(string json, ICharacter character)> CreateJsonCharacterExportAsync(CreateCharacterRequest characterRequest);


    /// <summary>
    /// 编辑已存在的自定义角色。
    /// </summary>
    /// <param name="internalName">目标角色的内部名。</param>
    /// <param name="characterRequest">编辑参数。</param>
    /// <returns>编辑后的角色。</returns>
    public Task<ICharacter> EditCustomCharacterAsync(InternalName internalName, EditCustomCharacterRequest characterRequest);

    /// <summary>
    /// 删除自定义角色及其图片。
    /// </summary>
    /// <param name="internalName">目标角色的内部名。</param>
    /// <returns>被删除的角色。</returns>
    public Task<ICharacter> DeleteCustomCharacterAsync(InternalName internalName);


    /// <summary>
    /// 模糊搜索单个最匹配的角色。
    /// </summary>
    /// <param name="keywords">搜索关键字。</param>
    /// <param name="restrictToCharacters">可选的角色限定范围。</param>
    /// <param name="minScore">最低匹配分数。</param>
    /// <returns>得分最高的角色；无匹配时返回 <c>null</c>。</returns>
    public ICharacter? QueryCharacter(string keywords,
        IEnumerable<ICharacter>? restrictToCharacters = null, int minScore = 100);

    /// <summary>
    /// 按内部名获取角色。
    /// </summary>
    /// <param name="internalName">角色内部名。</param>
    /// <param name="includeDisabledCharacters">是否包含已禁用的角色。</param>
    /// <returns>匹配的角色；未找到时返回 <c>null</c>。</returns>
    public ICharacter? GetCharacterByIdentifier(string internalName, bool includeDisabledCharacters = false);


    /// <summary>
    /// 模糊搜索角色，返回每个匹配角色的得分。
    /// </summary>
    /// <param name="searchQuery">搜索关键字。</param>
    /// <param name="restrictToCharacters">可选的角色限定范围。</param>
    /// <param name="minScore">最低匹配分数。</param>
    /// <param name="includeDisabledCharacters">是否包含已禁用的角色。</param>
    /// <returns>角色与其匹配得分的映射。</returns>
    public Dictionary<ICharacter, int> QueryCharacters(string searchQuery,
        IEnumerable<ICharacter>? restrictToCharacters = null, int minScore = 100,
        bool includeDisabledCharacters = false);

    /// <summary>
    /// 模糊搜索可修改对象，返回每个对象的得分。
    /// </summary>
    /// <param name="searchQuery">搜索关键字。</param>
    /// <param name="category">可选的分类限定范围。</param>
    /// <param name="minScore">最低匹配分数。</param>
    /// <returns>可修改对象与其匹配得分的映射。</returns>
    public Dictionary<IModdableObject, int> QueryModdableObjects(string searchQuery,
        ICategory? category = null, int minScore = 100);

    /// <summary>
    /// 获取所有属性元素。
    /// </summary>
    public List<IGameElement> GetElements();

    /// <summary>
    /// 获取所有游戏职业。
    /// </summary>
    public List<IGameClass> GetClasses();

    /// <summary>
    /// 获取所有地区。
    /// </summary>
    public List<IRegion> GetRegions();

    /// <summary>
    /// 获取角色列表。
    /// </summary>
    /// <param name="includeDisabled">是否包含已禁用的角色。</param>
    public List<ICharacter> GetCharacters(bool includeDisabled = false);

    /// <summary>
    /// 获取已禁用的角色列表。
    /// </summary>
    public List<ICharacter> GetDisabledCharacters();

    /// <summary>
    /// 获取所有可修改对象分类。
    /// </summary>
    public List<ICategory> GetCategories();

    /// <summary>
    /// 获取指定分类下的可修改对象。
    /// </summary>
    /// <param name="category">目标分类。</param>
    /// <param name="getOnlyStatus">按启用/禁用状态过滤。</param>
    public List<IModdableObject> GetModdableObjects(ICategory category, GetOnly getOnlyStatus = GetOnly.Enabled);

    /// <summary>
    /// 获取所有分类下的可修改对象。
    /// </summary>
    /// <param name="getOnlyStatus">按启用/禁用状态过滤。</param>
    public List<IModdableObject> GetAllModdableObjects(GetOnly getOnlyStatus = GetOnly.Enabled);

    /// <summary>
    /// 获取所有分类下的可修改对象，并转换为指定接口类型。
    /// </summary>
    /// <typeparam name="T">目标接口类型（角色、NPC、物件或武器）。</typeparam>
    /// <param name="getOnlyStatus">按启用/禁用状态过滤。</param>
    public List<T> GetAllModdableObjectsAsCategory<T>(GetOnly getOnlyStatus = GetOnly.Enabled)
        where T : IModdableObject;

    /// <summary>
    /// 按内部名在所有分类中查找可修改对象。
    /// </summary>
    /// <param name="internalName">对象内部名。</param>
    /// <param name="getOnlyStatus">按启用/禁用状态过滤。</param>
    /// <returns>匹配的对象；未找到时返回 <c>null</c>。</returns>
    public IModdableObject? GetModdableObjectByIdentifier(InternalName? internalName,
        GetOnly getOnlyStatus = GetOnly.Enabled);

    /// <summary>
    /// 判断对象是否为多模组合集，包含对旧版预定义合集名称的兼容。
    /// </summary>
    /// <param name="moddableObject">要判断的对象。</param>
    public bool IsMultiMod(IModdableObject moddableObject);

    /// <summary>
    /// 内置 "Others" 合集的内部名。
    /// </summary>
    public string OtherCharacterInternalName { get; }

    /// <summary>
    /// 内置 "Gliders" 合集的内部名。
    /// </summary>
    public string GlidersCharacterInternalName { get; }

    /// <summary>
    /// 内置 "Weapons" 合集的内部名。
    /// </summary>
    public string WeaponsCharacterInternalName { get; }
}

/// <summary>
/// 游戏服务的初始化选项。
/// </summary>
public class InitializationOptions
{
    /// <summary>
    /// 游戏资源目录。
    /// </summary>
    public required string AssetsDirectory { get; set; }

    /// <summary>
    /// 本地设置目录。
    /// </summary>
    public required string LocalSettingsDirectory { get; set; }

    /// <summary>
    /// 需要禁用的角色内部名集合。
    /// </summary>
    public ICollection<string>? DisabledCharacters { get; set; }

    /// <summary>
    /// 是否将角色的额外皮肤也作为独立角色加载。
    /// </summary>
    public bool CharacterSkinsAsCharacters { get; set; }
}

/// <summary>
/// 部分可修改对象可由用户禁用，此枚举用于过滤禁用状态。
/// </summary>
public enum GetOnly
{
    /// <summary>仅启用</summary>
    Enabled,

    /// <summary>仅禁用</summary>
    Disabled,

    /// <summary>包含两者</summary>
    Both
}

// Genshin => weapon
// Honkai => Path
/// <summary>
/// 游戏职业/武器类型（原神为武器类型，崩坏星穹铁道为命途）。
/// </summary>
public interface IGameClass : IImageSupport, INameable, IEquatable<IGameClass>
{
}

// Genshin => Element
// Honkai => Element
/// <summary>
/// 属性元素。
/// </summary>
public interface IGameElement : IImageSupport, INameable, IEquatable<IGameElement>
{
}

// Genshin => Mondstadt
// Honkai => Belobog
/// <summary>
/// 地区（原神为蒙德等，崩坏星穹铁道为贝洛伯格等）。
/// </summary>
public interface IRegion : INameable
{
}

/// <summary>
/// 带稀有度的对象。
/// </summary>
public interface IRarity
{
    /// <summary>
    /// 稀有度。
    /// </summary>
    public int Rarity { get; }
}

/// <summary>
/// 带上线日期的对象。
/// </summary>
public interface IDateSupport
{
    /// <summary>
    /// 上线日期。
    /// </summary>
    public DateTime? ReleaseDate { get; internal set; }
}

/// <summary>
/// 武器。
/// </summary>
public interface IWeapon : IModdableObject, IRarity
{
    /// <summary>
    /// 武器所属职业（武器类型）。
    /// </summary>
    public IGameClass GameClass { get; }
}