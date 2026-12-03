using JASM.ModManager.Core.Entities.Mods.SkinMod;

namespace JASM.ModManager.Core.Contracts.Entities;

/// <summary>
/// 皮肤模组（Skin Mod）的接口，在普通模组基础上提供设置、按键切换与预览图能力。
/// </summary>
public interface ISkinMod : IMod, IEqualityComparer<ISkinMod>, IEquatable<ISkinMod>
{
    /// <summary>
    /// 模组的唯一标识。
    /// </summary>
    Guid Id { get; }

    /// <summary>
    /// 获取展示给用户的名称：优先使用设置中的自定义名称，否则使用去掉禁用前缀的文件夹名。
    /// </summary>
    public string GetDisplayName();

    /// <summary>
    /// 清空已缓存的设置与按键切换配置。
    /// </summary>
    public void ClearCache();

    /// <summary>
    /// 该模组的设置管理器。
    /// </summary>
    public SkinModSettingsManager Settings { get; }

    /// <summary>
    /// 按键切换管理器；模组没有可用的合并 ini 时为 <c>null</c>。
    /// </summary>
    public SkinModKeySwapManager? KeySwaps { get; }

    /// <summary>
    /// 将模组复制到指定文件夹，并返回新的皮肤模组实例。
    /// </summary>
    public new ISkinMod CopyTo(string absPath);

    /// <summary>
    /// 判断模组文件夹中是否只包含 JASM 自身生成的隐藏文件（即以 <c>.JASM_</c> 开头）。
    /// </summary>
    public bool ContainsOnlyJasmFiles();

    /// <summary>
    /// 获取模组使用的合并 ini 文件路径；不存在时返回 <c>null</c>。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    public Task<string?> GetModIniPathAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取去掉禁用前缀后的文件夹名。
    /// </summary>
    public string GetNameWithoutDisabledPrefix();
}