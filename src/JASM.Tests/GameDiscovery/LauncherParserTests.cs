using JASM.ModManager.Core.Services.GameDiscovery;

namespace JASM.Tests;

/// <summary>
/// 验证 Steam 库配置解析：多库提取、转义反斜杠与畸形输入。
/// </summary>
public class SteamLibraryVdfParserTests
{
    /// <summary>
    /// 应提取所有库路径并还原 VDF 中的转义反斜杠。
    /// </summary>
    [Fact]
    public void ParseLibraryPaths_ExtractsAllLibraries()
    {
        const string content = """
                               "libraryfolders"
                               {
                                "0"
                                {
                                    "path"		"C:\\Program Files (x86)\\Steam"
                                    "label"		""
                                    "apps"
                                    {
                                        "730"		"1234"
                                    }
                                }
                                "1"
                                {
                                    "path"		"D:\\SteamLibrary"
                                }
                               }
                               """;

        var paths = SteamLibraryVdfParser.ParseLibraryPaths(content);

        Assert.Equal<string>([@"C:\Program Files (x86)\Steam", @"D:\SteamLibrary"], paths);
    }

    /// <summary>
    /// 重复库路径只应返回一次（忽略大小写）。
    /// </summary>
    [Fact]
    public void ParseLibraryPaths_DeduplicatesCaseInsensitively()
    {
        const string content = """
                               "path"		"D:\\SteamLibrary"
                               "path"		"d:\\steamlibrary"
                               """;

        Assert.Equal<string>([@"D:\SteamLibrary"], SteamLibraryVdfParser.ParseLibraryPaths(content));
    }

    /// <summary>
    /// 空或畸形输入返回空集合。
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\"libraryfolders\" { \"0\" { \"label\" \"\" } }")]
    [InlineData("\"path\" \"\"")]
    public void ParseLibraryPaths_ReturnsEmpty_ForInvalidInput(string? content)
    {
        Assert.Empty(SteamLibraryVdfParser.ParseLibraryPaths(content));
    }

    /// <summary>
    /// 应从 <c>appmanifest</c> 中提取 <c>installdir</c>。
    /// </summary>
    [Fact]
    public void ParseInstallDirectory_ExtractsFolderName()
    {
        const string content = """
                               "AppState"
                               {
                                   "appid"      "4162040"
                                   "installdir" "ZenlessZoneZero"
                               }
                               """;

        Assert.Equal("ZenlessZoneZero", SteamLibraryVdfParser.ParseInstallDirectory(content));
    }

    /// <summary>
    /// 缺失或空白的 <c>installdir</c> 返回 <c>null</c>。
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("\"AppState\" { \"appid\" \"1\" }")]
    [InlineData("\"installdir\" \"\"")]
    public void ParseInstallDirectory_ReturnsNull_ForInvalidInput(string? content)
    {
        Assert.Null(SteamLibraryVdfParser.ParseInstallDirectory(content));
    }
}

/// <summary>
/// 验证启动器安装信息文件解析：嵌套属性、属性名白名单与畸形输入。
/// </summary>
public class LauncherConfigParserTests
{
    /// <summary>
    /// 应递归提取任意层级上的匹配属性。
    /// </summary>
    [Fact]
    public void ExtractInstallPaths_ReadsNestedProperties()
    {
        const string content = """
                               {
                                 "game_info": { "installPath": "C:\\Games\\Genshin Impact Game" },
                                 "persistentInstallPath": "D:\\Games\\Genshin Impact Game"
                               }
                               """;

        var paths = LauncherConfigParser.ExtractInstallPaths(content,
            ["installPath", "persistentInstallPath"]);

        Assert.Equal<string>([@"C:\Games\Genshin Impact Game", @"D:\Games\Genshin Impact Game"], paths);
    }

    /// <summary>
    /// 白名单之外的属性被忽略，重复路径（忽略大小写）只保留一次。
    /// </summary>
    [Fact]
    public void ExtractInstallPaths_IgnoresOtherPropertiesAndDuplicates()
    {
        const string content = """
                               {
                                 "path": "D:\\Wuthering Waves",
                                 "gamePath": "d:\\wuthering waves",
                                 "other": "D:\\Nope"
                               }
                               """;

        Assert.Equal<string>([@"D:\Wuthering Waves"],
            LauncherConfigParser.ExtractInstallPaths(content, ["path", "gamePath"]));
    }

    /// <summary>
    /// 畸形 JSON 或空内容返回空集合。
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{ not json")]
    [InlineData("[1, 2, 3]")]
    [InlineData("\"just a string\"")]
    public void ExtractInstallPaths_ReturnsEmpty_ForInvalidContent(string? content)
    {
        Assert.Empty(LauncherConfigParser.ExtractInstallPaths(content, ["installPath"]));
    }
}

/// <summary>
/// 验证 Epic 清单解析：字段提取与畸形输入的降级。
/// </summary>
public class EpicManifestParserTests
{
    /// <summary>
    /// 应读取显示名与安装位置。
    /// </summary>
    [Fact]
    public void Parse_ReadsDisplayNameAndInstallLocation()
    {
        const string content = """
                               {
                                 "DisplayName": "Genshin Impact",
                                 "InstallLocation": "C:\\Games\\Genshin Impact",
                                 "LaunchExecutable": "GenshinImpact.exe"
                               }
                               """;

        var entry = EpicManifestParser.Parse(content);

        Assert.NotNull(entry);
        Assert.Equal("Genshin Impact", entry.DisplayName);
        Assert.Equal(@"C:\Games\Genshin Impact", entry.InstallLocation);
    }

    /// <summary>
    /// 缺少安装位置时无法定位游戏，返回 <c>null</c>。
    /// </summary>
    [Fact]
    public void Parse_ReturnsNull_WithoutInstallLocation()
    {
        Assert.Null(EpicManifestParser.Parse("""{ "DisplayName": "Genshin Impact" }"""));
        Assert.Null(EpicManifestParser.Parse("""{ "InstallLocation": "   " }"""));
    }

    /// <summary>
    /// 畸形或非对象 JSON 返回 <c>null</c> 而不抛出异常。
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{ not json")]
    [InlineData("[1, 2, 3]")]
    [InlineData("\"just a string\"")]
    public void Parse_ReturnsNull_ForInvalidContent(string? content)
    {
        Assert.Null(EpicManifestParser.Parse(content));
    }
}