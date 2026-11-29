using BenchmarkDotNet.Attributes;
using GIMI_ModManager.Core.Contracts.Entities;
using GIMI_ModManager.Core.Entities.Mods.Contract;
using GIMI_ModManager.Core.Entities.Mods.SkinMod;

namespace JASM.Benchmark;

[SimpleJob(invocationCount: 10000)]
[GcServer(false)]
public class CreateSkinMod_Benchmark
{
    private DirectoryInfo _modFolder = null!;

    [GlobalSetup]
    public void SetupFolders()
    {
        _modFolder = new DirectoryInfo(Values.TestModFolderPath);
        Console.WriteLine("ModFolder: " + _modFolder.FullName);
    }


    [Benchmark]
    public async Task<ISkinMod> CreateModAsync()
    {
        return await SkinMod.CreateModAsync(_modFolder).ConfigureAwait(false);
    }
}

[SimpleJob(invocationCount: 10000)]
[GcServer(false)]
public class ReadSkinModSettings_Benchmark
{
    private DirectoryInfo _modFolder = null!;
    private ISkinMod _skinMod = null!;

    [GlobalSetup]
    public void SetupFolders()
    {
        _modFolder = new DirectoryInfo(Values.TestModFolderPath);
        Console.WriteLine("ModFolder: " + _modFolder.FullName);
    }


    [IterationSetup]
    public void Setup()
    {
        _skinMod = SkinMod.CreateModAsync(_modFolder).GetAwaiter().GetResult();
    }


    [Benchmark]
    public async Task<ModSettings> ReadModSettingsAsync()
    {
        return await _skinMod.Settings.ReadSettingsAsync(useCache: false).ConfigureAwait(false);
    }
}