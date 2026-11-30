namespace JASM.Tests;

/// <summary>
/// Enforces the WinUI rules documented in docs/architecture.md §1.5 (R6): application services must not
/// reach up into <c>Views</c> / <c>ViewModels</c>, and <c>Models</c> must not reach into <c>Services</c>.
/// The WinUI project is not referenced by this test project (it targets WinUI and cannot be loaded here),
/// so the rules are checked against source text.
/// </summary>
public class WinUiLayeringTests
{
    /// <summary>
    /// The only <c>Services</c> files allowed to import <c>Views</c> / <c>ViewModels</c>. Each entry is
    /// "file name = reason"; adding to this list is an architectural decision, not a quick fix.
    /// </summary>
    private static readonly Dictionary<string, string> AcceptedExceptions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["PageService.cs"] = "页面注册表，本质上就是 页面类型 → ViewModel 的映射",
        ["NavigationService.cs"] = "导航目标本身是页面/ViewModel 类型",
        ["NavigationViewService.cs"] = "导航项由 ViewModel 类型推导",
        ["ActivationService.cs"] = "启动后需要拿到 ShellPage 实例"
    };

    [Fact]
    public void ModHandlingServices_MustNot_DependOn_Views_Or_ViewModels()
    {
        var modHandling = Path.Combine(WinUiServicesDirectory, "ModHandling");
        Assert.True(Directory.Exists(modHandling), $"未找到目录 {modHandling}，R6 断言会退化成恒真。");

        var offenders = EnumerateSourceFiles(modHandling)
            .Where(file => ReadUiUsings(file).Any())
            .Select(file => Path.GetFileName(file))
            .ToArray();

        Assert.True(offenders.Length == 0,
            "违反 R6：ModHandling 下的服务不得依赖 Views / ViewModels（见 docs/architecture.md 第 1.5 节）。" +
            $"违规文件：{string.Join(", ", offenders)}");
    }

    [Fact]
    public void Services_MustNot_DependOn_Views_Or_ViewModels_OutsideDocumentedExceptions()
    {
        var offenders = EnumerateSourceFiles(WinUiServicesDirectory)
            .Where(file => ReadUiUsings(file).Any())
            .Select(Path.GetFileName)
            .Where(name => name is not null && !AcceptedExceptions.ContainsKey(name))
            .ToArray();

        Assert.True(offenders.Length == 0,
            "违反 R6：Services 下的新文件不得依赖 Views / ViewModels。" +
            "若确有必要，请在 docs/architecture.md 第 1.5 节说明理由并加入 WinUiLayeringTests.AcceptedExceptions。" +
            $"违规文件：{string.Join(", ", offenders)}");
    }

    /// <summary>
    /// <c>Models</c> may only depend on <c>Services.Notifications</c>, because <c>ModNotification</c>,
    /// <c>AttentionType</c> and <c>NotificationType</c> are serialized settings payloads that models own.
    /// Every other <c>Services</c> namespace is off limits.
    /// </summary>
    private const string ModelsAllowedServicesNamespace = "GIMI_ModManager.WinUI.Services.Notifications";

    [Fact]
    public void Models_MustNot_DependOn_Services_OutsideNotifications()
    {
        var models = Path.Combine(RepositoryRoot, "src", "GIMI-ModManager.WinUI", "Models");
        Assert.True(Directory.Exists(models), $"未找到目录 {models}，该断言会退化成恒真。");

        var offenders = EnumerateSourceFiles(models)
            .Where(file => ReadServiceUsings(file).Any())
            .Select(file => Path.GetFileName(file))
            .ToArray();

        Assert.True(offenders.Length == 0,
            "违反 R6：Models 下的文件不得依赖 Services（Services.Notifications 除外，它是模型自身的序列化负载）。" +
            "占位图请使用 Models.PlaceholderImage.Uri，不要引用 ImageHandlerService。" +
            $"违规文件：{string.Join(", ", offenders)}");
    }

    private static IEnumerable<string> ReadUiUsings(string file) =>
        File.ReadLines(file).Where(line =>
            line.StartsWith("using GIMI_ModManager.WinUI.Views", StringComparison.Ordinal) ||
            line.StartsWith("using GIMI_ModManager.WinUI.ViewModels", StringComparison.Ordinal));

    private static IEnumerable<string> ReadServiceUsings(string file) =>
        File.ReadLines(file).Where(line =>
            line.StartsWith("using GIMI_ModManager.WinUI.Services", StringComparison.Ordinal) &&
            !line.StartsWith($"using {ModelsAllowedServicesNamespace}", StringComparison.Ordinal));

    private static IEnumerable<string> EnumerateSourceFiles(string directory) =>
        Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));

    private static string WinUiServicesDirectory => Path.Combine(RepositoryRoot, "src", "GIMI-ModManager.WinUI", "Services");

    private static string RepositoryRoot { get; } = FindRepositoryRoot();

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Directory.Packages.props")) &&
                Directory.Exists(Path.Combine(directory.FullName, "src", "GIMI-ModManager.WinUI")))
                return directory.FullName;

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException(
            $"从 {AppContext.BaseDirectory} 向上未找到仓库根（含 Directory.Packages.props 与 src/GIMI-ModManager.WinUI）。");
    }
}
