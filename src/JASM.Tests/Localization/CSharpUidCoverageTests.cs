using JASM.ModManager.Core.Services;
using JASM.ModManager.Core.Services.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using System.Globalization;
using System.Text.RegularExpressions;

namespace JASM.Tests.Localization;

/// <summary>
/// 守护本地化契约在 C# 一侧的完整性：代码中通过
/// <c>GetLocalizedStringOrDefault("&lt;uid&gt;", ...)</c> 或
/// <c>GetFormattedStringOrDefault("&lt;uid&gt;", ...)</c> 引用的每个 Uid 都必须在
/// en-us 与 zh-cn 两种语言下都有资源，否则会静默回退到硬编码的英文默认值。
/// </summary>
public class CSharpUidCoverageTests
{
    private static readonly string _winUiProjectPath = FindWinUiProjectPath();

    // 两种目标语言都必须提供资源：zh-cn 是默认（回退）语言，en-us 是字面兜底语言。
    private static readonly string[] _requiredLanguages = ["en-us", "zh-cn"];

    [Fact]
    public void EveryCSharpUid_HasResourceInEveryRequiredLanguage()
    {
        var uids = ReadCSharpUids();
        Assert.NotEmpty(uids);

        var factory = new ReswStringLocalizerFactory(
            new AppPathProvider(rootDirectory: _winUiProjectPath),
            NullLogger<ReswStringLocalizerFactory>.Instance);

        var missing = new List<string>();

        foreach (var language in _requiredLanguages)
        {
            foreach (var uid in uids.Where(uid => !HasUid(factory, uid, language)))
                missing.Add($"{language}: {uid}");
        }

        Assert.Empty(missing);
    }

    [Fact]
    public void EveryXamlUid_HasResourceInEveryRequiredLanguage()
    {
        var uids = ReadXamlUids();
        Assert.NotEmpty(uids);

        var factory = new ReswStringLocalizerFactory(
            new AppPathProvider(rootDirectory: _winUiProjectPath),
            NullLogger<ReswStringLocalizerFactory>.Instance);

        var missing = new List<string>();

        foreach (var language in _requiredLanguages)
        {
            foreach (var uid in uids.Where(uid => !HasUid(factory, uid, language)))
                missing.Add($"{language}: {uid}");
        }

        Assert.Empty(missing);
    }

    // 提取 C# 源码中 GetLocalizedString/GetLocalizedStringOrDefault/GetFormattedStringOrDefault
    // 的字面 Uid 实参。
    private static string[] ReadCSharpUids()
    {
        var separator = Path.DirectorySeparatorChar;
        var pattern = new Regex(
            @"Get(?:Localized|Formatted)String(?:OrDefault)?\(\s*""(/[^""]+)""",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        var uids = new List<string>();

        foreach (var file in Directory.EnumerateFiles(_winUiProjectPath, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{separator}obj{separator}", StringComparison.OrdinalIgnoreCase) ||
                file.Contains($"{separator}bin{separator}", StringComparison.OrdinalIgnoreCase))
                continue;

            var text = File.ReadAllText(file);
            if (!text.Contains("GetLocalizedString", StringComparison.Ordinal) &&
                !text.Contains("GetFormattedStringOrDefault", StringComparison.Ordinal))
                continue;

            uids.AddRange(pattern.Matches(text).Select(match => match.Groups[1].Value));
        }

        return uids.Distinct(StringComparer.Ordinal).OrderBy(uid => uid, StringComparer.Ordinal).ToArray();
    }

    // 收集所有 XAML 文件中声明的 Uid 并去重。
    private static string[] ReadXamlUids()
    {
        var separator = Path.DirectorySeparatorChar;
        var uids = new List<string>();

        foreach (var file in Directory.EnumerateFiles(_winUiProjectPath, "*.xaml", SearchOption.AllDirectories))
        {
            if (file.Contains($"{separator}obj{separator}", StringComparison.OrdinalIgnoreCase) ||
                file.Contains($"{separator}bin{separator}", StringComparison.OrdinalIgnoreCase))
                continue;

            var text = File.ReadAllText(file);
            foreach (Match match in Regex.Matches(text, @"Uids\.Uid=""([^""]+)"""))
                uids.Add(match.Groups[1].Value);
        }

        return uids.Distinct(StringComparer.Ordinal).OrderBy(uid => uid, StringComparer.Ordinal).ToArray();
    }

    // 在指定语言下检查该 Uid 是否能解析出资源；结束后恢复原 UI 区域性。
    private static bool HasUid(ReswStringLocalizerFactory factory, string uid, string language)
    {
        var previousCulture = CultureInfo.CurrentUICulture;

        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
            return factory.GetItems(uid).Count > 0;
        }
        finally
        {
            CultureInfo.CurrentUICulture = previousCulture;
        }
    }

    // 从测试输出目录向上逐级查找仓库内的 WinUI 项目目录。
    private static string FindWinUiProjectPath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "src", "JASM.ModManager.WinUI");
            if (Directory.Exists(candidate))
                return candidate;

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException(
            $"Could not locate src\\JASM.ModManager.WinUI by walking up from {AppContext.BaseDirectory}");
    }
}
