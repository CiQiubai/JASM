using GIMI_ModManager.Core.Services;

namespace JASM.Tests;

/// <summary>
/// Guards the single source of truth for runtime paths: everything the app reads or writes must be
/// derivable from the root directory handed to <see cref="AppPathProvider"/>.
/// </summary>
public class AppPathProviderTests : IDisposable
{
    private readonly string _rootDirectory =
        Path.Combine(Path.GetTempPath(), "JASM_PathProviderTests", Guid.NewGuid().ToString("N"));

    private readonly string _tempDirectory =
        Path.Combine(Path.GetTempPath(), "JASM_PathProviderTests", Guid.NewGuid().ToString("N"), "tmp");

    public void Dispose()
    {
        var parent = Directory.GetParent(_rootDirectory)?.FullName;
        if (parent is not null && Directory.Exists(parent))
            Directory.Delete(parent, true);
    }

    [Fact]
    public void Directories_AreDerivedFromRootDirectory()
    {
        var provider = new AppPathProvider(rootDirectory: _rootDirectory, tempDirectory: _tempDirectory);

        Assert.Equal(_rootDirectory, provider.RootDirectory);
        Assert.Equal(Path.Combine(_rootDirectory, "Assets"), provider.AssetsDirectory);
        Assert.Equal(Path.Combine(_rootDirectory, "Strings"), provider.StringsDirectory);
        Assert.Equal(Path.Combine(_rootDirectory, "logs"), provider.LogsDirectory);
        Assert.Equal(Path.Combine(_rootDirectory, "logs", "log.txt"), provider.LogFilePath);
        Assert.Equal(_tempDirectory, provider.TempDirectory);
        Assert.Equal(Path.GetTempPath(), provider.SystemTempDirectory);
    }

    [Fact]
    public void GetGameAssetsDirectory_NestsGameUnderAssets()
    {
        var provider = new AppPathProvider(rootDirectory: _rootDirectory, tempDirectory: _tempDirectory);

        Assert.Equal(Path.Combine(_rootDirectory, "Assets", "Games", "Genshin"),
            provider.GetGameAssetsDirectory("Genshin"));
    }

    [Fact]
    public void CreateTempDirectory_CreatesUniqueDirectoriesUnderTempRoot()
    {
        var provider = new AppPathProvider(rootDirectory: _rootDirectory, tempDirectory: _tempDirectory);

        var first = provider.CreateTempDirectory();
        var second = provider.CreateTempDirectory();

        Assert.True(first.Exists);
        Assert.True(second.Exists);
        Assert.NotEqual(first.FullName, second.FullName);
        Assert.Equal(_tempDirectory, first.Parent!.FullName);
        Assert.Equal(_tempDirectory, second.Parent!.FullName);
    }

    [Fact]
    public void CreateTempDirectory_DisposeDeletesDirectoryAndContents()
    {
        var provider = new AppPathProvider(rootDirectory: _rootDirectory,
            tempDirectory: Path.Combine(_rootDirectory, "tmp"));

        var scope = provider.CreateTempDirectory();
        var path = scope.FullName;
        File.WriteAllText(Path.Combine(path, "mod.ini"), "content");
        Directory.CreateDirectory(Path.Combine(path, "nested"));
        File.WriteAllText(Path.Combine(path, "nested", "texture.dds"), "content");

        Assert.True(Directory.Exists(path));

        scope.Dispose();

        Assert.False(Directory.Exists(path));
    }

    [Fact]
    public void CreateTempDirectory_DisposeIsIdempotentWhenDirectoryIsAlreadyGone()
    {
        var provider = new AppPathProvider(rootDirectory: _rootDirectory,
            tempDirectory: Path.Combine(_rootDirectory, "tmp"));

        var scope = provider.CreateTempDirectory();
        Directory.Delete(scope.FullName, true);

        scope.Dispose();
        scope.Dispose();

        Assert.False(Directory.Exists(scope.FullName));
    }

    [Fact]
    public void CreateTempDirectory_DisposeDoesNotThrowWhenAFileIsStillLocked()
    {
        var provider = new AppPathProvider(rootDirectory: _rootDirectory,
            tempDirectory: Path.Combine(_rootDirectory, "tmp"));

        var scope = provider.CreateTempDirectory();
        var lockedFile = Path.Combine(scope.FullName, "locked.txt");
        File.WriteAllText(lockedFile, "content");

        using (new FileStream(lockedFile, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var exception = Record.Exception(scope.Dispose);

            // The shutdown cleanup retries later, so a locked file must not surface as an error.
            Assert.Null(exception);
            Assert.True(File.Exists(lockedFile));
        }
    }

    [Fact]
    public void Default_UsesApplicationBaseDirectoryAndSystemTemp()
    {
        Assert.Equal(AppContext.BaseDirectory, AppPathProvider.Default.RootDirectory);
        Assert.Equal(Path.Combine(Path.GetTempPath(), AppPathProvider.TempFolderName),
            AppPathProvider.Default.TempDirectory);
    }
}
