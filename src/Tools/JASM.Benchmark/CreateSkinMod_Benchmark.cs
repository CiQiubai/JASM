using BenchmarkDotNet.Attributes;
using JASM.ModManager.Core.Contracts.Entities;
using JASM.ModManager.Core.Entities.Mods.Contract;
using JASM.ModManager.Core.Entities.Mods.SkinMod;

namespace JASM.Benchmark;

/// <summary>
/// 基准测试：从磁盘创建 <see cref="SkinMod"/> 实例的耗时。
/// </summary>
[SimpleJob(invocationCount: 10000)]
[GcServer(false)]
public class CreateSkinMod_Benchmark
{
    private DirectoryInfo _modFolder = null!;

    /// <summary>
    /// 解析测试用 Mod 文件夹路径。
    /// </summary>
    [GlobalSetup]
    public void SetupFolders()
    {
        _modFolder = new DirectoryInfo(Values.TestModFolderPath);
        Console.WriteLine("ModFolder: " + _modFolder.FullName);
    }


    /// <summary>
    /// 基准方法：创建 SkinMod 并返回结果。
    /// </summary>
    [Benchmark]
    public async Task<ISkinMod> CreateModAsync()
    {
        return await SkinMod.CreateModAsync(_modFolder).ConfigureAwait(false);
    }
}

/// <summary>
/// 基准测试：读取 SkinMod 设置文件的耗时（禁用缓存）。
/// </summary>
[SimpleJob(invocationCount: 10000)]
[GcServer(false)]
public class ReadSkinModSettings_Benchmark
{
    private DirectoryInfo _modFolder = null!;
    private ISkinMod _skinMod = null!;

    /// <summary>
    /// 解析测试用 Mod 文件夹路径。
    /// </summary>
    [GlobalSetup]
    public void SetupFolders()
    {
        _modFolder = new DirectoryInfo(Values.TestModFolderPath);
        Console.WriteLine("ModFolder: " + _modFolder.FullName);
    }


    /// <summary>
    /// 每次迭代前重建 SkinMod 实例，确保测量只包含读取设置的开销。
    /// </summary>
    [IterationSetup]
    public void Setup()
    {
        _skinMod = SkinMod.CreateModAsync(_modFolder).GetAwaiter().GetResult();
    }


    /// <summary>
    /// 基准方法：不使用缓存地读取 Mod 设置。
    /// </summary>
    [Benchmark]
    public async Task<ModSettings> ReadModSettingsAsync()
    {
        return await _skinMod.Settings.ReadSettingsAsync(useCache: false).ConfigureAwait(false);
    }
}