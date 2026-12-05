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