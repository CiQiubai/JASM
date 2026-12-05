namespace JASM.ModManager.Core.Contracts.Services;

/// <summary>
/// 只读注册表访问抽象，使探测来源可以在不触碰真实注册表的情况下测试。
/// </summary>
public interface IRegistryReader
{
    /// <summary>
    /// 读取指定键下的字符串值。
    /// </summary>
    /// <param name="root">注册表根。</param>
    /// <param name="keyPath">键路径。</param>
    /// <param name="valueName">值名；<c>null</c> 或空字符串表示默认值。</param>
    /// <param name="view">注册表视图，默认使用当前进程视图。</param>
    /// <returns>值内容；键或值不存在、无权限或读取失败时返回 <c>null</c>。</returns>
    string? GetValue(RegistryRoot root, string keyPath, string? valueName,
        RegistryViewKind view = RegistryViewKind.Default);

    /// <summary>
    /// 枚举指定键下的子键名称。
    /// </summary>
    /// <param name="root">注册表根。</param>
    /// <param name="keyPath">键路径。</param>
    /// <param name="view">注册表视图，默认使用当前进程视图。</param>
    /// <returns>子键名称；键不存在、无权限或读取失败时返回空集合。</returns>
    IReadOnlyList<string> EnumerateSubKeyNames(RegistryRoot root, string keyPath,
        RegistryViewKind view = RegistryViewKind.Default);
}

/// <summary>
/// 注册表根。
/// </summary>
public enum RegistryRoot
{
    /// <summary>HKEY_CURRENT_USER</summary>
    CurrentUser,

    /// <summary>HKEY_LOCAL_MACHINE</summary>
    LocalMachine
}

/// <summary>
/// 注册表视图。卸载项等键可能只存在于 32 位视图中，因此需要显式指定。
/// </summary>
public enum RegistryViewKind
{
    /// <summary>当前进程视图。</summary>
    Default,

    /// <summary>32 位视图。</summary>
    Registry32,

    /// <summary>64 位视图。</summary>
    Registry64
}