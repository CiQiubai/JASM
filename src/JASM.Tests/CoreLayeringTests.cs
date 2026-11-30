using NetArchTest.Rules;

namespace JASM.Tests;

/// <summary>
/// Enforces the Core dependency rules documented in docs/architecture.md §2 (R1–R4).
/// A failure here means a using directive was added in the wrong direction, not that the
/// feature under test is broken.
/// </summary>
public class CoreLayeringTests
{
    private const string CoreNamespace = "GIMI_ModManager.Core";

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

        var offenders = string.Join(", ", result.FailingTypeNames ?? []);
        Assert.Fail($"违反 {rule}：见 docs/architecture.md 第 1.4 节。违规类型：{offenders}");
    }
}
