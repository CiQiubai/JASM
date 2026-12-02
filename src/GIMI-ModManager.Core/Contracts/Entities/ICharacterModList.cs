using GIMI_ModManager.Core.Entities;

namespace GIMI_ModManager.Core.Contracts.Entities;

/// <summary>
/// 某个角色（可修改对象）的模组列表：跟踪该角色文件夹下的模组，并提供启用/禁用、重命名、删除及文件夹变更监听。
/// </summary>
public interface ICharacterModList : IDisposable
{
    /// <summary>
    /// 该角色模组文件夹的绝对路径。
    /// </summary>
    public string AbsModsFolderPath { get; }

    /// <summary>
    /// 禁用模组时添加到文件夹名前的字符串。
    /// </summary>
    public string DisabledPrefix { get; }

    /// <summary>
    /// 已加入该模组列表的所有模组。
    /// </summary>
    public IReadOnlyCollection<CharacterSkinEntry> Mods { get; }

    /// <summary>
    /// 该模组列表所属的角色。
    /// </summary>
    public IModdableObject Character { get; }

    /// <summary>
    /// 将模组加入列表并开始跟踪它。
    /// </summary>
    /// <param name="mod">要跟踪的模组。</param>
    internal void TrackMod(ISkinMod mod);

    /// <summary>
    /// 将模组从列表中移除并停止跟踪它。
    /// </summary>
    /// <param name="mod">要停止跟踪的模组。</param>
    internal void UnTrackMod(ISkinMod mod);

    /// <summary>
    /// 启用指定模组（移除文件夹名的禁用前缀）。
    /// </summary>
    /// <param name="modId">模组 ID。</param>
    public void EnableMod(Guid modId);

    /// <summary>
    /// 禁用指定模组（给文件夹名添加禁用前缀）。
    /// </summary>
    /// <param name="modId">模组 ID。</param>
    public void DisableMod(Guid modId);

    /// <summary>
    /// 切换模组的启用状态：已禁用则启用，已启用则禁用。
    /// </summary>
    /// <param name="modId">模组 ID。</param>
    /// <returns>切换后已启用返回 <c>true</c>，已禁用返回 <c>false</c>。</returns>
    public bool ToggleMod(Guid modId);

    /// <summary>
    /// 判断指定模组当前是否已启用。
    /// </summary>
    /// <param name="mod">要检查的模组。</param>
    public bool IsModEnabled(ISkinMod mod);

    /// <summary>
    /// 重命名模组（同时重命名其文件夹，并保留启用/禁用状态）。
    /// </summary>
    /// <param name="mod">要重命名的模组。</param>
    /// <param name="newName">新名称。</param>
    public void RenameMod(ISkinMod mod, string newName);

    /// <summary>
    /// 判断该角色文件夹下是否启用了多个模组。
    /// </summary>
    /// <param name="perSkin">按皮肤统计；当前实现未使用该参数。</param>
    /// <returns>启用的模组多于一个时返回 <c>true</c>。</returns>
    public bool IsMultipleModsActive(bool perSkin = false);


    /// <summary>
    /// 模组文件夹中新增、删除或重命名文件夹时触发。
    /// </summary>
    public event EventHandler<ModFolderChangedArgs>? ModsChanged;

    /// <summary>
    /// 返回一个可释放对象，在释放前暂停该模组列表的文件监视器。
    /// </summary>
    /// <returns>用于恢复监视的可释放对象。</returns>
    public DisableWatcher DisableWatcher();

    /// <summary>
    /// 检查模组文件夹中是否已存在同名文件夹（忽略禁用前缀）。
    /// </summary>
    /// <param name="folderName">要检查的文件夹名。</param>
    /// <returns>已存在同名文件夹时返回 <c>true</c>。</returns>
    public bool FolderAlreadyExists(string folderName);

    /// <summary>
    /// 删除指定皮肤条目对应的整个模组文件夹。
    /// </summary>
    /// <param name="skinEntryId">皮肤条目 ID。</param>
    /// <param name="moveToRecycleBin">为 <c>true</c> 时移入回收站，否则直接删除。</param>
    public void DeleteModBySkinEntryId(Guid skinEntryId, bool moveToRecycleBin = true);

    /// <summary>
    /// 判断该角色的模组文件夹是否已创建。
    /// </summary>
    /// <returns>文件夹已存在时返回 <c>true</c>。</returns>
    public bool IsCharacterFolderCreated();

    /// <summary>
    /// 创建该角色的模组文件夹（已存在时不会重复创建）。
    /// </summary>
    public void InstantiateCharacterFolder();
}