using System.Text.Json.Serialization;
using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.GamesService.Models;
using JASM.ModManager.Core.GamesService.Requests;
using JASM.ModManager.Core.Helpers;
using JASM.ModManager.Core.Services;

namespace JASM.Tests;

/// <summary>
/// 验证 JSON 序列化辅助类与文件服务的往返、空值与异常输入处理行为。
/// </summary>
public class JsonSerializationTests : IDisposable
{
    private const string GameAssetsPath = @"..\..\..\..\JASM.ModManager.WinUI\Assets\Games\Genshin";

    private readonly List<string> _tempDirectories = [];

    [Fact]
    public void Json_RoundTripsValues_AndReadsCaseInsensitively()
    {
        // 序列化后应保留缩进；反序列化时属性名大小写不敏感。
        var json = Json.Stringify(new SampleModel
        {
            Name = "JASM",
            OptionalNote = "kept",
            Nested = new Dictionary<string, object> { ["Number"] = 5 }
        });

        Assert.Contains("  \"Name\": \"JASM\"", json);

        var readBack = Json.ToObject<SampleModel>(json.Replace("\"Name\"", "\"name\""));

        Assert.NotNull(readBack);
        Assert.Equal("JASM", readBack!.Name);
        Assert.Equal("kept", readBack.OptionalNote);
        Assert.NotNull(readBack.Nested);
    }

    [Fact]
    public void Json_OmitsNulls_OnlyForPropertiesWithWhenWritingNullCondition()
    {
        var json = Json.Stringify(new SampleModel { Name = null, OptionalNote = null });

        Assert.Contains("\"Name\": null", json);
        Assert.DoesNotContain(nameof(SampleModel.OptionalNote), json);
    }

    [Fact]
    public void Json_RoundTripsVersionAsString()
    {
        var json = Json.Stringify(new VersionModel { Version = new Version(1, 2, 3, 4) });

        Assert.Contains("\"Version\": \"1.2.3.4\"", json);

        var readBack = Json.ToObject<VersionModel>(json);

        Assert.NotNull(readBack);
        Assert.Equal(new Version(1, 2, 3, 4), readBack!.Version);
    }

    [Fact]
    public void FileService_RoundTripsStringMapWithEmbeddedJson()
    {
        var directory = CreateTempDirectory();
        var fileService = new FileService();
        var settings = new Dictionary<string, string>
        {
            ["ScreenSizeSettings"] = "{\"Width\":1920,\"Height\":1080}",
            ["ModManagerOptions"] = "{}"
        };

        fileService.Save(directory, "LocalSettings.json", settings);

        var readBack = fileService.Read<Dictionary<string, string>>(directory, "LocalSettings.json");

        Assert.Equal(2, readBack.Count);
        Assert.Equal("{\"Width\":1920,\"Height\":1080}", readBack["ScreenSizeSettings"]);
        Assert.Equal("{}", readBack["ModManagerOptions"]);
    }

    [Fact]
    public void FileService_ReturnsNewInstance_WhenFileIsMissing()
    {
        var directory = CreateTempDirectory();

        var readBack = new FileService().Read<Dictionary<string, string>>(directory, "Missing.json");

        Assert.NotNull(readBack);
        Assert.Empty(readBack);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \r\n\t")]
    public void FileService_ReturnsNewInstance_WhenFileIsEmpty(string content)
    {
        var directory = CreateTempDirectory();
        File.WriteAllText(Path.Combine(directory, "LocalSettings.json"), content);

        var readBack = new FileService().Read<Dictionary<string, string>>(directory, "LocalSettings.json");

        Assert.NotNull(readBack);
        Assert.Empty(readBack);
    }

    [Fact]
    public void FileService_ReturnsNewInstance_WhenFileContainsMalformedJson()
    {
        var directory = CreateTempDirectory();
        File.WriteAllText(Path.Combine(directory, "LocalSettings.json"), "{ not json");

        var readBack = new FileService().Read<Dictionary<string, string>>(directory, "LocalSettings.json");

        Assert.NotNull(readBack);
        Assert.Empty(readBack);
    }

    [Fact]
    public void FileService_Save_NullContent_DoesNotLeaveAnEmptyFile()
    {
        var directory = CreateTempDirectory();
        var fileService = new FileService();

        // 传入 null 内容时仍应写出合法 JSON（而非留下零字节文件）。
        fileService.Save<Dictionary<string, string>>(directory, "LocalSettings.json", null!);

        var path = Path.Combine(directory, "LocalSettings.json");
        Assert.True(new FileInfo(path).Length > 0);
        Assert.Empty(fileService.Read<Dictionary<string, string>>(directory, "LocalSettings.json"));
    }

    [Fact]
    public void FileService_Save_ReplacesExistingFileAndLeavesNoTempFiles()
    {
        var directory = CreateTempDirectory();
        var fileService = new FileService();

        // 二次保存应覆盖旧内容，且临时文件不应残留。
        fileService.Save(directory, "LocalSettings.json", new Dictionary<string, string> { ["A"] = "1" });
        fileService.Save(directory, "LocalSettings.json", new Dictionary<string, string> { ["B"] = "2" });

        var readBack = fileService.Read<Dictionary<string, string>>(directory, "LocalSettings.json");

        Assert.Single(readBack);
        Assert.Equal("2", readBack["B"]);
        Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
    }

    [Fact]
    public async Task GameService_CustomCharacter_SurvivesSettingsRoundTrip()
    {
        const string customCharacterId = "JasmRoundTripTestCharacter";

        var settingsDirectory = CreateTempDirectory();
        var service = await InitGameServiceAsync(settingsDirectory);
        var created = await service.CreateCharacterAsync(new CreateCharacterRequest
        {
            InternalName = new InternalName(customCharacterId),
            DisplayName = "Round Trip Test Character",
            Rarity = 4,
            Keys = ["roundtriptestkey"],
            IsMultiMod = true
        });

        Assert.True(created.IsCustomModObject);
        Assert.True(File.Exists(service.GameServiceSettingsFilePath));

        var settingsJson = await File.ReadAllTextAsync(service.GameServiceSettingsFilePath,
            TestContext.Current.CancellationToken);
        Assert.Contains(created.InternalName.Id, settingsJson);

        var reloadedService = await InitGameServiceAsync(settingsDirectory);
        var reloaded = reloadedService.GetCharacterByIdentifier(created.InternalName.Id);

        Assert.NotNull(reloaded);
        Assert.True(reloaded!.IsCustomModObject);
        Assert.Equal("Round Trip Test Character", reloaded.DisplayName);
        Assert.Equal(4, reloaded.Rarity);
        Assert.True(reloaded.IsMultiMod);
        Assert.Contains("roundtriptestkey", reloaded.Keys);
    }

    [Fact]
    public async Task GameService_CharacterExport_OmitsNullFields()
    {
        var service = await InitGameServiceAsync();

        var (json, character) = await service.CreateJsonCharacterExportAsync(new CreateCharacterRequest
        {
            InternalName = new InternalName("JasmExportTestCharacter"),
            DisplayName = "Export Test Character",
            Rarity = 3
        });

        Assert.Equal("jasmexporttestcharacter", character.InternalName.Id);
        Assert.Contains($"\"InternalName\": \"{character.InternalName.Id}\"", json);
        Assert.Contains("\"DisplayName\": \"Export Test Character\"", json);
        Assert.DoesNotContain("\"Class\"", json);
        Assert.DoesNotContain("\"Element\"", json);
        Assert.DoesNotContain("\"Image\"", json);
        Assert.DoesNotContain("\"InGameSkins\"", json);
    }

    /// <summary>
    /// 使用指定设置目录（或新建临时目录）初始化游戏服务。
    /// </summary>
    private async Task<IGameService> InitGameServiceAsync(string? settingsDirectory = null)
    {
        var gameService = new GameService(new MockLocalizer(), new MockLoggerFactory());

        await gameService.InitializeAsync(new InitializationOptions
        {
            AssetsDirectory = Path.GetFullPath(GameAssetsPath),
            LocalSettingsDirectory = settingsDirectory ?? CreateTempDirectory()
        });

        return gameService;
    }

    // 记录创建的临时目录，便于在 Dispose 中统一清理。
    private string CreateTempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(path);
        _tempDirectories.Add(path);
        return path;
    }

    public void Dispose()
    {
        foreach (var directory in _tempDirectories.Where(Directory.Exists))
            Directory.Delete(directory, true);
    }

    /// <summary>
    /// 用于验证序列化行为的测试模型。
    /// </summary>
    private sealed class SampleModel
    {
        public string? Name { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? OptionalNote { get; set; }

        public Dictionary<string, object>? Nested { get; set; }
    }

    /// <summary>
    /// 用于验证 <see cref="System.Version"/> 以字符串形式往返的测试模型。
    /// </summary>
    private sealed class VersionModel
    {
        public Version? Version { get; set; }
    }
}
