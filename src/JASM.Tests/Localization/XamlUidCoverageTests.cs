using GIMI_ModManager.Core.Services;
using GIMI_ModManager.Core.Services.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using System.Globalization;
using System.Xml.Linq;

namespace JASM.Tests.Localization;

/// <summary>
/// 守护本地化契约在 XAML 一侧的完整性：每个 <c>l:Uids.Uid</c> 都必须至少存在于一个
/// 松散资源文件中，否则该元素会永久保留字面文本而不报错。
/// </summary>
public class XamlUidCoverageTests
{
    private static readonly string _winUiProjectPath = FindWinUiProjectPath();

    // 需要校验 Uid 覆盖的 XAML 文件清单：所有实际使用了 l:Uids.Uid 的文件。
    private static readonly string[] _xamlFiles = DiscoverXamlFilesWithUids();

    [Fact]
    public void EveryXamlUid_HasAtLeastOneResource()
    {
        var uids = ReadXamlUids();
        Assert.NotEmpty(uids);

        var factory = new ReswStringLocalizerFactory(
            new AppPathProvider(rootDirectory: _winUiProjectPath),
            NullLogger<ReswStringLocalizerFactory>.Instance);

        var missing = uids.Where(uid => !AnyLanguageHasUid(factory, uid)).ToArray();

        Assert.Empty(missing);
    }

    [Fact]
    public void XamlFiles_UseTheInAppLocalizationNamespace()
    {
        foreach (var file in _xamlFiles)
        {
            var document = XDocument.Load(file);
            var namespaces = document.Root!.Attributes()
                .Where(attribute => attribute.IsNamespaceDeclaration)
                .Select(attribute => attribute.Value)
                .ToArray();

            Assert.Contains("using:GIMI_ModManager.WinUI.Localization", namespaces);
            Assert.DoesNotContain("using:WinUI3Localizer", namespaces);
        }
    }

    // 收集所有 XAML 文件中声明的 Uid 并去重。
    private static string[] ReadXamlUids()
    {
        var uids = new List<string>();

        foreach (var file in _xamlFiles)
        {
            var document = XDocument.Load(file);
            uids.AddRange(document.Descendants()
                .Attributes()
                .Where(attribute => attribute.Name.LocalName == "Uids.Uid")
                .Select(attribute => attribute.Value));
        }

        return uids.Distinct(StringComparer.Ordinal).ToArray();
    }

    // 逐个语言切换 UI 区域性，检查该 Uid 是否至少有一种语言提供资源；结束后恢复原区域性。
    private static bool AnyLanguageHasUid(ReswStringLocalizerFactory factory, string uid)
    {
        var previousCulture = CultureInfo.CurrentUICulture;

        try
        {
            foreach (var language in factory.AvailableLanguages)
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
                if (factory.GetItems(uid).Count > 0)
                    return true;
            }

            return false;
        }
        finally
        {
            CultureInfo.CurrentUICulture = previousCulture;
        }
    }

    // 枚举 WinUI 项目中声明了 Uid 的 XAML 文件，跳过 obj/bin 生成目录。
    private static string[] DiscoverXamlFilesWithUids()
    {
        var separator = Path.DirectorySeparatorChar;

        return Directory.EnumerateFiles(_winUiProjectPath, "*.xaml", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{separator}obj{separator}", StringComparison.OrdinalIgnoreCase))
            .Where(file => !file.Contains($"{separator}bin{separator}", StringComparison.OrdinalIgnoreCase))
            .Where(file => File.ReadAllText(file).Contains("Uids.Uid", StringComparison.Ordinal))
            .OrderBy(file => file, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    // 从测试输出目录向上逐级查找仓库内的 WinUI 项目目录。
    private static string FindWinUiProjectPath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "src", "GIMI-ModManager.WinUI");
            if (Directory.Exists(candidate))
                return candidate;

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException(
            $"Could not locate src\\GIMI-ModManager.WinUI by walking up from {AppContext.BaseDirectory}");
    }
}
