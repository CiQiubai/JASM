using JASM.ModManager.Core.Contracts.Entities;
using JASM.ModManager.Core.Contracts.Results;
using JASM.ModManager.Core.Entities;

namespace JASM.ModManager.Core.Contracts.Services;

/// <summary>
/// 模组管理器核心服务，负责模组文件夹的初始化、跟踪、启用/禁用、转移与导出。
/// </summary>
public interface ISkinManagerService : IDisposable
{
    /// <summary>
    /// 已卸载（禁用）模组所在文件夹的路径。
    /// </summary>
    public string UnloadedModsFolderPath { get; }

    /// <summary>
    /// 已启用模组所在文件夹的路径。
    /// </summary>
    public string ActiveModsFolderPath { get; }

    /// <summary>
    /// 3DMigoto 根目录。
    /// </summary>
    public string ThreeMigotoRootfolder { get; }

    /// <summary>
    /// 所有对象的模组列表。
    /// </summary>
    public IReadOnlyCollection<ICharacterModList> CharacterModLists { get; }

    /// <summary>
    /// 服务是否已完成初始化。
    /// </summary>
    bool IsInitialized { get; }

    /// <summary>
    /// 获取指定分类对应的文件夹。
    /// </summary>
    public DirectoryInfo GetCategoryFolderPath(InternalName categoryInternalName);

    /// <summary>
    /// 根据内部名称获取模组列表；不存在时抛出异常。
    /// </summary>
    public ICharacterModList GetCharacterModList(string internalName);

    /// <summary>
    /// 获取指定对象的模组列表。
    /// </summary>
    public ICharacterModList GetCharacterModList(IModdableObject character);

    /// <summary>
    /// 根据内部名称获取模组列表；不存在时返回 <c>null</c>。
    /// </summary>
    public ICharacterModList? GetCharacterModListOrDefault(string internalName);

    /// <summary>
    /// 初始化服务并加载模组文件夹。
    /// </summary>
    /// <param name="activeModsFolderPath">已启用模组文件夹路径。</param>
    /// <param name="unloadedModsFolderPath">已禁用模组文件夹路径；为 <c>null</c> 时使用默认布局。</param>
    /// <param name="threeMigotoRootfolder">3DMigoto 根目录，可选。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public Task InitializeAsync(string activeModsFolderPath, string? unloadedModsFolderPath,
        string? threeMigotoRootfolder = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// 重新整理模组文件夹：把不在对象模组文件夹内的模组移动到正确位置。
    /// </summary>
    /// <param name="characterFolderToReorganize">仅整理指定对象；为 <c>null</c> 时整理所有对象模组文件夹之外的模组。</param>
    /// <param name="disableMods">为 <c>true</c> 时同时禁用被移动的模组。</param>
    /// <returns>移动的模组数量。</returns>
    public Task<int> ReorganizeModsAsync(InternalName? characterFolderToReorganize = null,
        bool disableMods = false);

    /// <summary>
    /// 扫描对象模组文件夹中尚未被管理器跟踪的模组，并将其加入跟踪列表。
    /// </summary>
    /// <param name="refreshForCharacter">仅刷新指定对象；为 <c>null</c> 时刷新全部。</param>
    /// <param name="ct">取消令牌。</param>
    public Task<RefreshResult> RefreshModsAsync(string? refreshForCharacter = null, CancellationToken ct = default);

    /// <summary>
    /// 在源与目标模组列表之间转移（复制或移动）模组。
    /// </summary>
    /// <param name="source">源模组列表。</param>
    /// <param name="destination">目标模组列表。</param>
    /// <param name="modsEntryIds">待转移的模组条目 ID。</param>
    public Task<TransferModsResult> TransferMods(ICharacterModList source, ICharacterModList destination,
        IEnumerable<Guid> modsEntryIds);

    /// <summary>
    /// 获取指定模组条目当前使用的按键切换变体名称。
    /// </summary>
    public Task<string> GetCurrentSwapVariationAsync(Guid characterSkinEntryId);

    /// <summary>
    /// 将模组导出到用户指定的文件夹。
    /// </summary>
    /// <param name="characterModLists">需要导出的模组所属的对象模组列表。</param>
    /// <param name="exportPath">导出目标文件夹。</param>
    /// <param name="removeLocalJasmSettings">为 <c>true</c> 时从导出结果中移除 JASM 本地设置文件。</param>
    /// <param name="zip">为 <c>true</c> 时打包为压缩包，否则直接输出文件夹。</param>
    /// <param name="keepCharacterFolderStructure">为 <c>true</c> 时保留对象文件夹层级。</param>
    /// <param name="setModStatus">导出后应用的模组启用状态。</param>
    public void ExportMods(ICollection<ICharacterModList> characterModLists, string exportPath,
        bool removeLocalJasmSettings = true, bool zip = true, bool keepCharacterFolderStructure = false,
        SetModStatus setModStatus = SetModStatus.KeepCurrent);

    /// <summary>
    /// 模组导出进度变化时触发。
    /// </summary>
    public event EventHandler<ExportProgress>? ModExportProgress;

    /// <summary>
    /// 根据 ID 获取模组；不存在时返回 <c>null</c>。
    /// </summary>
    public ISkinMod? GetModById(Guid id);

    /// <summary>
    /// 根据 ID 获取模组条目；不存在时返回 <c>null</c>。
    /// </summary>
    public CharacterSkinEntry? GetModEntryById(Guid id);

    /// <summary>
    /// 启用指定对象的整个模组列表。
    /// </summary>
    public Task EnableModListAsync(IModdableObject moddableObject);

    /// <summary>
    /// 禁用指定对象的整个模组列表。
    /// </summary>
    /// <param name="deleteFolder">为 <c>true</c> 时同时删除该对象的模组文件夹。</param>
    public Task DisableModListAsync(IModdableObject moddableObject, bool deleteFolder = false);

    /// <summary>
    /// <para>
    /// 将模组复制或移动到目标模组列表。若模组已在目标列表中或存在重名，则抛出异常。
    /// </para>
    /// <para>
    /// 注意：复制时返回模组的新实例；移动时返回同一实例。两种情况下，目标模组列表中的条目均指向同一模组。
    /// </para>
    /// </summary>
    /// <param name="mod">要复制/移动的模组。</param>
    /// <param name="modList">目标模组列表。</param>
    /// <param name="move">为 <c>true</c> 时移动而非复制。</param>
    public ISkinMod AddMod(ISkinMod mod, ICharacterModList modList, bool move = false);

    /// <summary>
    /// 清理对象模组文件夹，移除多余或无效的目录。
    /// </summary>
    /// <returns>被清理的目录。</returns>
    public ICollection<DirectoryInfo> CleanCharacterFolders();

    /// <summary>
    /// 获取全部模组条目，可按启用状态过滤。
    /// </summary>
    public IList<CharacterSkinEntry> GetAllMods(GetOptions getOptions = GetOptions.All);
}