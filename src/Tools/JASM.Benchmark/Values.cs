namespace JASM.Benchmark;

/// <summary>
/// 基准测试使用的固定路径配置，均相对于仓库目录推算。
/// </summary>
public static class Values
{
    /// <summary>当前生效的 Mod 文件夹路径（仓库上级目录下的 Testing\Mods）。</summary>
    public static string ActiveModsFolderPath { get; } = Path.Combine(Helpers.GetDevProjectSrcFolder().Parent!.FullName, "Testing\\Mods");

    /// <summary>3DMigoto 根目录（仓库上级目录下的 Testing）。</summary>
    public static string ThreeMigotoRootfolder { get; } = Path.Combine(Helpers.GetDevProjectSrcFolder().Parent!.FullName, "Testing");

    /// <summary>基准测试自带的测试 Mod 文件夹路径。</summary>
    public static string TestModFolderPath { get; } = Path.Combine(Helpers.GetDevProjectSrcFolder()!.FullName, "Tools\\JASM.Benchmark\\Testing\\TestMod");
}