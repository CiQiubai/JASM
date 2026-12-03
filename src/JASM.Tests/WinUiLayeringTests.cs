namespace JASM.Tests;

/// <summary>
/// 强制执行 docs/architecture.md §1.5 中记录的 WinUI 规则（R6）：应用服务不得反向依赖
/// <c>Views</c> / <c>ViewModels</c>，且 <c>Models</c> 不得依赖 <c>Services</c>。
/// 本测试项目无法引用 WinUI 项目（其目标为 WinUI，无法在此加载），因此改为检查源码文本。
/// </summary>
public class WinUiLayeringTests
{
    /// <summary>
    /// 允许导入 <c>Views</c> / <c>ViewModels</c> 的少数 <c>Services</c> 文件，每项格式为
    /// "文件名 = 理由"；往此列表中添加条目属于架构决策，而不是临时修补。
    /// </summary>
    private static readonly Dictionary<string, string> _acceptedExceptions = new(StringComparer.OrdinalIgnoreCase)
    {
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
            .Where(name => name is not null && !_acceptedExceptions.ContainsKey(name))
            .ToArray();

        Assert.True(offenders.Length == 0,
            "违反 R6：Services 下的新文件不得依赖 Views / ViewModels。" +
            "若确有必要，请在 docs/architecture.md 第 1.5 节说明理由并加入 WinUiLayeringTests._acceptedExceptions。" +
            $"违规文件：{string.Join(", ", offenders)}");
    }

    /// <summary>
    /// <c>Models</c> 只允许依赖 <c>Services.Notifications</c>，因为 <c>ModNotification</c>、
    /// <c>AttentionType</c> 与 <c>NotificationType</c> 属于模型自身的序列化设置负载。
    /// 其他所有 <c>Services</c> 命名空间均禁止依赖。
    /// </summary>
    private const string ModelsAllowedServicesNamespace = "JASM.ModManager.WinUI.Services.Notifications";

    [Fact]
    public void Models_MustNot_DependOn_Services_OutsideNotifications()
    {
        var models = Path.Combine(RepositoryRoot, "src", "JASM.ModManager.WinUI", "Models");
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

    // 仅匹配行首的 using，避免把注释或字符串中的文本误判为依赖。
    private static IEnumerable<string> ReadUiUsings(string file) =>
        File.ReadLines(file).Where(line =>
            line.StartsWith("using JASM.ModManager.WinUI.Views", StringComparison.Ordinal) ||
            line.StartsWith("using JASM.ModManager.WinUI.ViewModels", StringComparison.Ordinal));

    private static IEnumerable<string> ReadServiceUsings(string file) =>
        File.ReadLines(file).Where(line =>
            line.StartsWith("using JASM.ModManager.WinUI.Services", StringComparison.Ordinal) &&
            !line.StartsWith($"using {ModelsAllowedServicesNamespace}", StringComparison.Ordinal));

    // 排除构建输出目录，只检查实际源码。
    private static IEnumerable<string> EnumerateSourceFiles(string directory) =>
        Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));

    private static string WinUiServicesDirectory => Path.Combine(RepositoryRoot, "src", "JASM.ModManager.WinUI", "Services");

    private static string RepositoryRoot { get; } = FindRepositoryRoot();

    // 从测试程序集输出目录向上查找包含 Directory.Packages.props 与 WinUI 项目的仓库根目录。
    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Directory.Packages.props")) &&
                Directory.Exists(Path.Combine(directory.FullName, "src", "JASM.ModManager.WinUI")))
                return directory.FullName;

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException(
            $"从 {AppContext.BaseDirectory} 向上未找到仓库根（含 Directory.Packages.props 与 src/JASM.ModManager.WinUI）。");
    }
}
