using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.Services;

namespace JASM.Tests;

/// <summary>
/// 覆盖从 WinUI 项目迁移到 Core 之后的设置存储。正是这次迁移使这些测试成为可能：
/// <see cref="LocalSettingsService"/> 原先位于本测试项目无法引用的 WinUI 项目中。
/// </summary>
public sealed class LocalSettingsServiceTests : IDisposable
{
    private readonly string _root;

    public LocalSettingsServiceTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "JASM.Tests", Guid.NewGuid().ToString("N"));
    }

    private LocalSettingsService CreateService(string? folderSuffix = null) =>
        new(new FileService(), new LocalSettingsServiceOptions
        {
            ApplicationDataRoot = _root,
            FolderSuffix = folderSuffix ?? string.Empty
        });

    [Fact]
    public async Task SaveThenRead_RoundTripsValue_WithinGameScope()
    {
        var service = CreateService();

        await service.SaveSettingAsync("SkinName", "HuTao");

        Assert.Equal("HuTao", await service.ReadSettingAsync<string>("SkinName"));
    }

    [Fact]
    public async Task ReadSettingAsync_ReturnsDefault_WhenKeyMissing()
    {
        var service = CreateService();

        Assert.Null(await service.ReadSettingAsync<string>("DoesNotExist"));
        Assert.Null(service.ReadSetting<string>("DoesNotExist"));
    }

    [Fact]
    public async Task ReadOrCreateSettingAsync_ReturnsNewInstance_WhenKeyMissing()
    {
        var service = CreateService();

        var value = await service.ReadOrCreateSettingAsync<SampleSetting>("DoesNotExist");

        Assert.Equal(0, value.Count);
        Assert.Null(value.Name);
    }

    [Fact]
    public async Task SaveSettingAsync_PersistsToDisk_AndIsReadableByNewInstance()
    {
        await CreateService().SaveSettingAsync("SkinName", "HuTao");

        var reopened = CreateService();

        Assert.Equal("HuTao", await reopened.ReadSettingAsync<string>("SkinName"));
        Assert.True(File.Exists(Path.Combine(reopened.ApplicationDataFolder, "LocalSettings.json")));
    }

    [Fact]
    public async Task ReadSettingAsync_ToleratesZeroByteSettingsFiles()
    {
        // 旧版本曾创建零字节占位文件，读取它们过去会抛异常。
        var service = CreateService("_Debug");
        Directory.CreateDirectory(service.ApplicationDataFolder);
        await File.WriteAllTextAsync(service.AppScopedSettingsLocation, string.Empty,
            TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(service.GameScopedSettingsLocation, string.Empty,
            TestContext.Current.CancellationToken);

        Assert.Null(await service.ReadSettingAsync<string>("Missing"));

        await service.SaveSettingAsync("Key", "app", SettingScope.App);

        Assert.Equal("app", await service.ReadSettingAsync<string>("Key", SettingScope.App));
    }

    [Fact]
    public async Task AppScopedSettings_AreIndependentOfGameScopedSettings()
    {
        var service = CreateService();

        await service.SaveSettingAsync("Key", "game", SettingScope.Game);
        await service.SaveSettingAsync("Key", "app", SettingScope.App);

        Assert.Equal("game", await service.ReadSettingAsync<string>("Key", SettingScope.Game));
        Assert.Equal("app", await service.ReadSettingAsync<string>("Key", SettingScope.App));
        Assert.NotEqual(service.GameScopedSettingsLocation, service.AppScopedSettingsLocation);
    }

    [Fact]
    public async Task SetApplicationDataFolderName_IsolatesGameScopedSettings()
    {
        var service = CreateService();
        await service.SaveSettingAsync("SkinName", "HuTao");

        service.SetApplicationDataFolderName("GameB");

        Assert.Equal(Path.Combine(_root, "GameB"), service.ApplicationDataFolder);
        Assert.Null(await service.ReadSettingAsync<string>("SkinName"));
    }

    [Fact]
    public async Task AppScopedSettings_SurviveApplicationDataFolderChange()
    {
        var service = CreateService();
        await service.SaveSettingAsync("Language", "zh-CN", SettingScope.App);

        service.SetApplicationDataFolderName("GameB");

        Assert.Equal("zh-CN", await service.ReadSettingAsync<string>("Language", SettingScope.App));
    }

    [Fact]
    public void FolderSuffix_IsAppliedToDataFolderAndAppScopedFileName()
    {
        var service = CreateService("_Debug");

        Assert.Equal(Path.Combine(_root, "ApplicationData_Debug"), service.ApplicationDataFolder);
        Assert.Equal(Path.Combine(_root, "LocalAppSettings_Debug.json"), service.AppScopedSettingsLocation);

        service.SetApplicationDataFolderName("GameB");
        Assert.Equal(Path.Combine(_root, "GameB_Debug"), service.ApplicationDataFolder);
    }

    [Fact]
    public void FolderSuffix_IsNotAppliedToGameScopedFileName()
    {
        var service = CreateService("_Debug");

        Assert.Equal(Path.Combine(_root, "ApplicationData_Debug", "LocalSettings.json"),
            service.GameScopedSettingsLocation);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void SetApplicationDataFolderName_Throws_OnNullOrEmpty(string? folderName)
    {
        var service = CreateService();

        Assert.Throws<ArgumentException>(() => service.SetApplicationDataFolderName(folderName!));
    }

    [Fact]
    public async Task ReadSettingAsync_Throws_OnUnknownScope()
    {
        var service = CreateService();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            service.ReadSettingAsync<string>("Key", (SettingScope)42));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    /// <summary>
    /// 测试用的简单设置模型。
    /// </summary>
    private sealed class SampleSetting
    {
        public string? Name { get; set; }
        public int Count { get; set; }
    }
}
