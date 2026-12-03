using NetArchTest.Rules;

namespace JASM.Tests;

/// <summary>
/// 强制执行 docs/architecture.md §2 中记录的 Core 依赖规则（R1–R4）。
/// 这里的失败意味着 using 指令方向写错，而不是被测功能本身有问题。
/// </summary>
public class CoreLayeringTests
{
    private const string CoreNamespace = "JASM.ModManager.Core";

    private const string Contracts = CoreNamespace + ".Contracts";
    private const string Entities = CoreNamespace + ".Entities";
    private const string Helpers = CoreNamespace + ".Helpers";
    private const string GamesService = CoreNamespace + ".GamesService";
    private const string Services = CoreNamespace + ".Services";

    private static readonly System.Reflection.Assembly CoreAssembly = typeof(InternalName).Assembly;

    [Fact]
    public void Contracts_MustNot_DependOn_Services_GamesService_Helpers()
    {
        var result = Types.InAssembly(CoreAssembly)
            .That().ResideInNamespaceMatching($@"^{Contracts}(\.|$)")
            .ShouldNot().HaveDependencyOnAny(Services, GamesService, Helpers)
            .GetResult();

        AssertRuleHolds(result, "R1");
    }

    [Fact]
    public void Entities_MustNot_DependOn_GamesService()
    {
        var result = Types.InAssembly(CoreAssembly)
            .That().ResideInNamespaceMatching($@"^{Entities}(\.|$)")
            .ShouldNot().HaveDependencyOnAny(GamesService, Services)
            .GetResult();

        AssertRuleHolds(result, "R2");
    }

    [Fact]
    public void Helpers_MustNot_DependOn_Entities()
    {
        var result = Types.InAssembly(CoreAssembly)
            .That().ResideInNamespaceMatching($@"^{Helpers}(\.|$)")
            .ShouldNot().HaveDependencyOn(Entities)
            .GetResult();

        AssertRuleHolds(result, "R3");
    }

    [Fact]
    public void Core_MustNot_DependOn_UiOrHosting()
    {
        var result = Types.InAssembly(CoreAssembly)
            .ShouldNot().HaveDependencyOnAny("Microsoft.UI.Xaml", "Microsoft.Extensions.Hosting", "Windows.Foundation")
            .GetResult();

        AssertRuleHolds(result, "R4");
    }

    // 防止命名空间为空导致架构规则退化成恒真断言。
    [Theory]
    [InlineData(Contracts)]
    [InlineData(Entities)]
    [InlineData(Helpers)]
    public void CoreNamespaces_ContainTypes_SoLayeringRulesAreNotVacuous(string ns)
    {
        var count = CoreAssembly.GetTypes().Count(t =>
            t.Namespace is not null &&
            (t.Namespace == ns || t.Namespace.StartsWith(ns + ".", StringComparison.Ordinal)));

        Assert.True(count > 0, $"命名空间 {ns} 中没有任何类型，对应的架构规则会退化成恒真断言。");
    }

    private static void AssertRuleHolds(NetArchTest.Rules.TestResult result, string rule)
    {
        if (result.IsSuccessful)
            return;

        // 失败时列出违规类型，便于快速定位越层引用。
        var offenders = string.Join(", ", result.FailingTypeNames ?? []);
        Assert.Fail($"违反 {rule}：见 docs/architecture.md 第 1.4 节。违规类型：{offenders}");
    }
}
