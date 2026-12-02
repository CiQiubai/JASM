using GIMI_ModManager.Core.Services;
using GIMI_ModManager.Core.Services.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using System.Globalization;
using System.Xml.Linq;

namespace JASM.Tests.Localization;

/// <summary>
/// Guards the XAML side of the localization contract: every <c>l:Uids.Uid</c> must exist in at least
/// one of the loose resource files, otherwise the element silently keeps its literal text forever.
/// </summary>
public class XamlUidCoverageTests
{
    private static readonly string _winUiProjectPath = FindWinUiProjectPath();

    private static readonly string[] _xamlFiles =
    [
        Path.Combine(_winUiProjectPath, "Views", "Settings", "SettingsPage.xaml"),
        Path.Combine(_winUiProjectPath, "Views", "StartupPage.xaml")
    ];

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
