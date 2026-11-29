namespace JASM.Benchmark;

public static class Values
{
    public static string ActiveModsFolderPath { get; } = Path.Combine(Helpers.GetDevProjectSrcFolder().Parent!.FullName, "Testing\\Mods");
    public static string ThreeMigotoRootfolder { get; } = Path.Combine(Helpers.GetDevProjectSrcFolder().Parent!.FullName, "Testing");
    public static string TestModFolderPath { get; } = Path.Combine(Helpers.GetDevProjectSrcFolder()!.FullName, "Tools\\JASM.Benchmark\\Testing\\TestMod");
}