using GIMI_ModManager.Core.Services;
using GIMI_ModManager.Core.Services.Localization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using System.Globalization;
using System.Xml.Linq;

namespace JASM.Tests.Localization;

/// <summary>
/// 守护旧本地化方案提供的键命名约定与区域回退行为。这里的失败意味着 XAML Uid 或
/// 松散 <c>Strings/</c> 资源文件不再能被解析。
/// </summary>
public class ReswStringLocalizerFactoryTests : IDisposable
{
    private readonly string _rootDirectory =
        Path.Combine(Path.GetTempPath(), "JASM_LocalizationTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        // 清理本次测试生成的临时资源目录。
        if (Directory.Exists(_rootDirectory))
            Directory.Delete(_rootDirectory, true);
    }

    [Fact]
    public void DefaultFile_KeysHaveNoPrefix_OtherFilesUseSlashPrefix()
    {
        WriteResourceFile("en-us", "Resources.resw", ("Overview", "Overview value"));
        WriteResourceFile("en-us", "Settings.resw", ("LanguageSelectorTitle.Text", "Language"));

        var localizer = CreateLocalizer();

        WithUiCulture("en-us", () =>
        {
            Assert.Equal("Overview value", localizer["Overview"].Value);
            Assert.Equal("Language", localizer["/Settings/LanguageSelectorTitle"].Value);
            Assert.True(localizer["LanguageSelectorTitle"].ResourceNotFound);
        });
    }

    [Fact]
    public void KeyWithDot_IsSplitIntoUidAndDependencyProperty()
    {
        WriteResourceFile("en-us", "Resources.resw",
            ("Settings_Title.Text", "Settings"),
            ("Settings_ExportDialogButtons", "Export"),
            ("/Settings/LanguageSelectorTitle.Text", "Language"));

        var factory = CreateFactory();

        WithUiCulture("en-us", () =>
        {
            var title = Assert.Single(factory.GetItems("Settings_Title"));
            Assert.Equal("Settings_Title", title.Uid);
            Assert.Equal("TextProperty", title.DependencyPropertyName);

            var plain = Assert.Single(factory.GetItems("Settings_ExportDialogButtons"));
            Assert.Equal(string.Empty, plain.DependencyPropertyName);

            var prefixed = Assert.Single(factory.GetItems("/Settings/LanguageSelectorTitle"));
            Assert.Equal("TextProperty", prefixed.DependencyPropertyName);
        });
    }

    [Fact]
    public void GetItems_ReturnsEveryPropertyForTheSameUid()
    {
        WriteResourceFile("en-us", "Resources.resw",
            ("Settings_ExportDialogButtons.CloseButtonText", "Cancel"),
            ("Settings_ExportDialogButtons.PrimaryButtonText", "Export"));

        var factory = CreateFactory();

        WithUiCulture("en-us", () =>
        {
            var items = factory.GetItems("Settings_ExportDialogButtons");

            Assert.Equal(2, items.Count);
            Assert.Equal(new[] { "CloseButtonTextProperty", "PrimaryButtonTextProperty" },
                items.Select(item => item.DependencyPropertyName));
        });
    }

    [Fact]
    public void CurrentCulture_ExactMatch_IsUsed()
    {
        WriteResourceFile("en-us", "Resources.resw", ("Greeting", "Hello"));
        WriteResourceFile("zh-cn", "Resources.resw", ("Greeting", "你好"));

        var localizer = CreateLocalizer();

        WithUiCulture("zh-cn", () => Assert.Equal("你好", localizer["Greeting"].Value));
    }

    [Fact]
    public void ParentCulture_IsUsedWhenExactCultureIsMissing()
    {
        WriteResourceFile("zh-hans", "Resources.resw", ("Greeting", "简体"));

        var localizer = CreateLocalizer();

        WithUiCulture("zh-Hans-CN", () => Assert.Equal("简体", localizer["Greeting"].Value));
    }

    [Fact]
    public void MissingCultureResource_FallsBackToDefaultLanguage()
    {
        WriteResourceFile("en-us", "Resources.resw", ("OnlyEnglish", "English"));
        WriteResourceFile("ru-ru", "Resources.resw", ("Other", "Другое"));

        var localizer = CreateLocalizer();

        WithUiCulture("ru-ru", () => Assert.Equal("English", localizer["OnlyEnglish"].Value));
    }

    [Fact]
    public void MissingKey_ReturnsResourceNotFound_AndTheNameAsValue()
    {
        WriteResourceFile("en-us", "Resources.resw", ("Known", "value"));

        var localizer = CreateLocalizer();

        WithUiCulture("en-us", () =>
        {
            var result = localizer["Missing"];

            Assert.True(result.ResourceNotFound);
            Assert.Equal("Missing", result.Value);
        });
    }

    [Fact]
    public void GetAllStrings_ReturnsItemsOfCurrentLanguage()
    {
        WriteResourceFile("en-us", "Resources.resw", ("A", "a"), ("B", "b"));
        WriteResourceFile("en-us", "Settings.resw", ("C.Text", "c"));

        var localizer = CreateLocalizer();

        WithUiCulture("en-us", () =>
        {
            var all = localizer.GetAllStrings(includeParentCultures: false)
                .ToDictionary(item => item.Name, item => item.Value, StringComparer.Ordinal);

            Assert.Equal(3, all.Count);
            Assert.Equal("a", all["A"]);
            Assert.Equal("b", all["B"]);
            Assert.Equal("c", all["/Settings/C"]);
        });
    }

    [Fact]
    public void IndexerWithArguments_FormatsWithCurrentCulture()
    {
        WriteResourceFile("en-us", "Resources.resw", ("Amount", "{0:N2}"));

        var localizer = CreateLocalizer();

        // UI 区域性决定取哪份资源，格式化却使用 CurrentCulture（此处为德语的逗号小数分隔符）。
        var originalUiCulture = CultureInfo.CurrentUICulture;
        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-us");
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

            Assert.Equal("1.234,50", localizer["Amount", 1234.5].Value);
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalUiCulture;
            CultureInfo.CurrentCulture = originalCulture;
        }
    }

    [Fact]
    public void AvailableLanguages_AreLowercase_AndContainTheDefaultLanguage()
    {
        WriteResourceFile("EN-US", "Resources.resw", ("Greeting", "Hello"));
        WriteResourceFile("zh-cn", "Resources.resw", ("Greeting", "你好"));

        var factory = CreateFactory();

        Assert.All(factory.AvailableLanguages, code => Assert.Equal(code.ToLowerInvariant(), code));
        Assert.Contains("en-us", factory.AvailableLanguages);
        Assert.Contains("zh-cn", factory.AvailableLanguages);
    }

    [Fact]
    public void GetItems_DoesNotFallBackToTheDefaultLanguage()
    {
        WriteResourceFile("en-us", "Resources.resw", ("OnlyEnglish", "English"));
        WriteResourceFile("ru-ru", "Resources.resw", ("Other", "Другое"));

        var factory = CreateFactory();

        WithUiCulture("ru-ru", () =>
        {
            Assert.Empty(factory.GetItems("OnlyEnglish"));
            Assert.Single(factory.GetItems("Other"));
        });
    }

    [Fact]
    public void BrokenResourceFile_IsSkipped_WithoutThrowing()
    {
        WriteRawResourceFile("en-us", "Broken.resw", "<root><data name=\"X\"><value>oops</root>");
        WriteResourceFile("en-us", "Resources.resw", ("Good", "ok"));

        var factory = CreateFactory();
        var localizer = factory.Create(typeof(ReswStringLocalizerFactoryTests));

        WithUiCulture("en-us", () => Assert.Equal("ok", localizer["Good"].Value));
    }

    [Fact]
    public void Reload_PicksUpNewLanguageDirectory()
    {
        WriteResourceFile("en-us", "Resources.resw", ("Greeting", "Hello"));

        var factory = CreateFactory();
        Assert.DoesNotContain("fr-fr", factory.AvailableLanguages);

        WriteResourceFile("fr-fr", "Resources.resw", ("Greeting", "Bonjour"));
        factory.Reload();

        Assert.Contains("fr-fr", factory.AvailableLanguages);
        WithUiCulture("fr-fr", () => Assert.Equal("Bonjour", factory.Create(typeof(ReswStringLocalizerFactoryTests))["Greeting"].Value));
    }

    [Fact]
    public void MixedReswAndResx_InOneLanguageDirectory_AreBothLoaded()
    {
        WriteResourceFile("en-us", "Resources.resw", ("A", "a"));
        WriteResourceFile("en-us", "Settings.resx", ("B.Text", "b"));

        var localizer = CreateLocalizer();

        WithUiCulture("en-us", () =>
        {
            Assert.Equal("a", localizer["A"].Value);
            Assert.Equal("b", localizer["/Settings/B"].Value);
        });
    }

    [Fact]
    public void LanguageDirectoryWithOnlyResx_IsAvailable()
    {
        WriteResourceFile("de-de", "Settings.resx", ("C.Text", "c"));

        var factory = CreateFactory();

        Assert.Contains("de-de", factory.AvailableLanguages);
    }

    [Fact]
    public void ResxHeadersCommentsAndTypeAttributes_AreIgnored()
    {
        WriteRawResourceFile("en-us", "Resources.resx", """
            <?xml version="1.0" encoding="utf-8"?>
            <root>
              <resheader name="resmimetype"><value>text/microsoft-resx</value></resheader>
              <resheader name="version"><value>2.0</value></resheader>
              <!-- comments must not become resources -->
              <data name="Typed" type="System.String" xml:space="preserve"><value>typed value</value></data>
            </root>
            """);

        var localizer = CreateLocalizer();

        WithUiCulture("en-us", () =>
        {
            Assert.Equal("typed value", localizer["Typed"].Value);
            Assert.Equal(new[] { "Typed" }, localizer.GetAllStrings(includeParentCultures: false).Select(item => item.Name));
        });
    }

    /// <summary>
    /// 基于临时根目录创建待测的本地化工厂。
    /// </summary>
    private ReswStringLocalizerFactory CreateFactory()
    {
        var pathProvider = new AppPathProvider(
            rootDirectory: _rootDirectory,
            tempDirectory: Path.Combine(_rootDirectory, "tmp"));

        return new ReswStringLocalizerFactory(pathProvider, NullLogger<ReswStringLocalizerFactory>.Instance);
    }

    private IStringLocalizer CreateLocalizer() =>
        CreateFactory().Create(typeof(ReswStringLocalizerFactoryTests));

    // 生成一个包含标准 resheader 的合法资源文件，条目由调用方给出。
    private void WriteResourceFile(string language, string fileName, params (string Name, string Value)[] entries)
    {
        var document = new XDocument(
            new XElement("root",
                new XElement("resheader",
                    new XAttribute("name", "resmimetype"),
                    new XElement("value", "text/microsoft-resx")),
                new XElement("resheader",
                    new XAttribute("name", "version"),
                    new XElement("value", "2.0")),
                entries.Select(entry => new XElement("data",
                    new XAttribute("name", entry.Name),
                    new XAttribute(XNamespace.Xml + "space", "preserve"),
                    new XElement("value", entry.Value)))));

        var path = GetResourceFilePath(language, fileName);
        document.Save(path);
    }

    private void WriteRawResourceFile(string language, string fileName, string content)
    {
        var path = GetResourceFilePath(language, fileName);
        File.WriteAllText(path, content);
    }

    // 资源文件约定位于 <根目录>/Strings/<语言代码>/ 下。
    private string GetResourceFilePath(string language, string fileName)
    {
        var directory = Path.Combine(_rootDirectory, "Strings", language);
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, fileName);
    }

    // 临时切换 UI 区域性，执行断言后恢复原值。
    private static void WithUiCulture(string cultureName, Action action)
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(cultureName);
            action();
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }
}
