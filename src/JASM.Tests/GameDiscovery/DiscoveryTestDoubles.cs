using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.GamesService.Models;

namespace JASM.Tests;

/// <summary>
/// 测试用临时目录树，释放时尽力递归删除。
/// </summary>
public sealed class TempDirectory : IDisposable
{
    /// <summary>
    /// 在系统临时目录下创建一个唯一的空目录。
    /// </summary>
    public TempDirectory()
    {
        Root = Path.Combine(Path.GetTempPath(), "JASM_DiscoveryTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
    }

    /// <summary>
    /// 临时目录的完整路径。
    /// </summary>
    public string Root { get; }

    /// <summary>
    /// 在临时目录下创建子目录并返回其完整路径。
    /// </summary>
    /// <param name="segments">相对于临时目录的路径片段。</param>
    public string CreateDirectory(params string[] segments)
    {
        var path = Path.Combine([Root, .. segments]);
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>
    /// 在临时目录下创建文件（自动创建父目录）并返回其完整路径。
    /// </summary>
    /// <param name="relativePath">相对于临时目录的路径。</param>
    /// <param name="content">文件内容；为 <c>null</c> 时创建空文件。</param>
    public string CreateFile(string relativePath, string? content = null)
    {
        var path = Path.Combine(Root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        if (content is null)
            File.WriteAllBytes(path, []);
        else
            File.WriteAllText(path, content);

        return path;
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Root))
                Directory.Delete(Root, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 清理失败不影响测试结果
        }
    }
}

/// <summary>
/// 可编程的注册表读取器，用内存字典替代真实注册表。
/// </summary>
public sealed class FakeRegistryReader : IRegistryReader
{
    private readonly Dictionary<string, Dictionary<string, string>> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<string>> _subKeys = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 记录一次值读取，用于断言探测来源查询了哪些键。
    /// </summary>
    public List<string> RequestedValues { get; } = [];

    /// <summary>
    /// 声明一个存在的子键。
    /// </summary>
    public FakeRegistryReader WithSubKey(RegistryRoot root, string keyPath, RegistryViewKind view,
        string subKeyName)
    {
        var key = GetKey(root, keyPath, view);

        if (!_subKeys.TryGetValue(key, out var names))
            _subKeys[key] = names = [];

        names.Add(subKeyName);
        return this;
    }

    /// <summary>
    /// 声明一个字符串值。
    /// </summary>
    public FakeRegistryReader WithValue(RegistryRoot root, string keyPath, RegistryViewKind view, string valueName,
        string value)
    {
        var key = GetKey(root, keyPath, view);

        if (!_values.TryGetValue(key, out var values))
            _values[key] = values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        values[valueName] = value;
        return this;
    }

    public string? GetValue(RegistryRoot root, string keyPath, string? valueName,
        RegistryViewKind view = RegistryViewKind.Default)
    {
        RequestedValues.Add($"{root}|{keyPath}|{valueName}|{view}");

        return _values.TryGetValue(GetKey(root, keyPath, view), out var values) &&
               !string.IsNullOrEmpty(valueName) &&
               values.TryGetValue(valueName, out var value)
            ? value
            : null;
    }

    public IReadOnlyList<string> EnumerateSubKeyNames(RegistryRoot root, string keyPath,
        RegistryViewKind view = RegistryViewKind.Default) =>
        _subKeys.TryGetValue(GetKey(root, keyPath, view), out var names) ? names : [];

    private static string GetKey(RegistryRoot root, string keyPath, RegistryViewKind view) =>
        $"{root}|{keyPath}|{view}";
}

/// <summary>
/// 可编程的系统目录布局，避免依赖测试机器上真实存在的盘符与目录。
/// </summary>
public sealed class FakeGameDiscoveryEnvironment : IGameDiscoveryEnvironment
{
    public IReadOnlyList<string> ProgramFilesDirectories { get; set; } = [];

    public IReadOnlyList<string> DriveRoots { get; set; } = [];

    public string LocalAppDataDirectory { get; set; } = string.Empty;

    public string RoamingAppDataDirectory { get; set; } = string.Empty;

    public string ProgramDataDirectory { get; set; } = string.Empty;
}

/// <summary>
/// 按委托产出候选的探测来源，用于测试编排逻辑而不触碰文件系统。
/// </summary>
public sealed class FakeInstallationSource(
    string name,
    Func<GameDiscoveryOptions, IReadOnlyList<GameInstallationCandidate>> factory) : IGameInstallationSource
{
    /// <summary>
    /// 记录被调用时传入的游戏，用于断言来源隔离。
    /// </summary>
    public int CallCount { get; private set; }

    public string Name => name;

    public IReadOnlyList<GameInstallationCandidate> GetCandidates(GameDiscoveryOptions options)
    {
        CallCount++;
        return factory(options);
    }

    /// <summary>
    /// 创建一个总是抛出异常的来源。
    /// </summary>
    public static FakeInstallationSource Throwing(string name = "Throwing") =>
        new(name, _ => throw new InvalidOperationException($"'{name}' failed"));
}