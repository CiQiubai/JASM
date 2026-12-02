using JASM.SourceGenerators.Inject;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using System.Collections.Immutable;

namespace JASM.Tests;

/// <summary>
/// 通过内存编译驱动 <see cref="InjectGenerator"/>，验证生成的属性实现、构造函数形态与诊断。
/// </summary>
public sealed class InjectGeneratorTests
{
    private const string LocatorGetIBar =
        "get => field ??= global::JASM.DependencyInjection.InjectServiceLocator.Get<global::Sample.IBar>();";

    // 从受信任平台程序集列表中构建元数据引用，使测试编译能解析基础框架类型。
    private static readonly Lazy<ImmutableArray<MetadataReference>> _frameworkReferences = new(() =>
    {
        var trustedAssemblies = (string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? string.Empty;

        return trustedAssemblies
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToImmutableArray();
    });

    [Fact]
    public void ConstructorInjectsPropertiesThatDeclareASetter()
    {
        const string source = """
            using JASM.DependencyInjection;

            namespace Sample
            {
                public interface IBar { }

                public partial class Foo
                {
                    [Inject(ConstructorInjection = true)]
                    public partial IBar Bar { get; set; }
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratorDiagnostics);
        AssertNoCompilationErrors(run);

        var generated = run.GeneratedSource;
        Assert.Contains("public Foo()", generated);
        Assert.Contains("public Foo(global::Sample.IBar bar)", generated);
        Assert.Contains("Bar = bar;", generated);
        Assert.Contains(LocatorGetIBar, generated);
        Assert.Contains("if (field is null)", generated);
        Assert.DoesNotContain("__injected_", generated);
    }

    [Fact]
    public void GetterOnlyPropertyIsResolvedLazilyAndExcludedFromConstructorInjection()
    {
        const string source = """
            using JASM.DependencyInjection;

            namespace Sample
            {
                public interface IBar { }

                public partial class Foo
                {
                    [Inject(ConstructorInjection = true)]
                    public partial IBar Bar { get; }
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratorDiagnostics);
        AssertNoCompilationErrors(run);

        var generated = run.GeneratedSource;
        Assert.DoesNotContain("public Foo(", generated);
        Assert.DoesNotContain("public Foo(global::Sample.IBar bar)", generated);
        Assert.Contains(LocatorGetIBar, generated);
        Assert.DoesNotContain("if (field is null)", generated);
        Assert.DoesNotContain("__injected_", generated);
    }

    [Fact]
    public void AllowModificationRemovesTheSetterGuard()
    {
        const string source = """
            using JASM.DependencyInjection;

            namespace Sample
            {
                public interface IBar { }

                public partial class Foo
                {
                    [Inject(AllowModification = true, ConstructorInjection = true)]
                    public partial IBar Bar { get; set; }
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratorDiagnostics);
        AssertNoCompilationErrors(run);

        var generated = run.GeneratedSource;
        Assert.Contains("set => field = value;", generated);
        Assert.DoesNotContain("if (field is null)", generated);
        Assert.Contains("public Foo(global::Sample.IBar bar)", generated);
    }

    [Fact]
    public void ExpressionIsEvaluatedByTheGeneratedConstructorAndTheLazyGetter()
    {
        const string source = """
            using JASM.DependencyInjection;

            namespace Serilog
            {
                public interface ILogger { }

                public static class Log
                {
                    public static ILogger ForContext<T>() => null!;
                }
            }

            namespace Sample
            {
                public partial class Foo
                {
                    [Inject("global::Serilog.Log.ForContext<global::Sample.Foo>()", ConstructorInjection = true)]
                    public partial global::Serilog.ILogger Logger { get; set; }
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratorDiagnostics);
        AssertNoCompilationErrors(run);

        var generated = run.GeneratedSource;
        Assert.Contains("Logger = global::Serilog.Log.ForContext<global::Sample.Foo>();", generated);
        Assert.Contains("get => field ??= global::Serilog.Log.ForContext<global::Sample.Foo>();", generated);
        Assert.DoesNotContain("public Foo(global::Serilog.ILogger logger)", generated);
        Assert.DoesNotContain("InjectServiceLocator.Get<global::Serilog.ILogger>", generated);
    }

    [Fact]
    public void ValueTypePropertyUsesEqualityComparerInsteadOfNullChecks()
    {
        const string source = """
            using JASM.DependencyInjection;

            namespace Sample
            {
                public partial class Foo
                {
                    [Inject]
                    public partial int Retries { get; set; }
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratorDiagnostics);
        AssertNoCompilationErrors(run);

        var generated = run.GeneratedSource;
        Assert.Contains(
            "if (global::System.Collections.Generic.EqualityComparer<int>.Default.Equals(field, default(int)))",
            generated);
        Assert.DoesNotContain("field is null", generated);
        Assert.DoesNotContain("??=", generated);
    }

    [Fact]
    public void ChainsToExistingParameterlessConstructor()
    {
        const string source = """
            using JASM.DependencyInjection;

            namespace Sample
            {
                public interface IBar { }

                public partial class Foo
                {
                    public Foo() { }

                    [Inject(ConstructorInjection = true)]
                    public partial IBar Bar { get; set; }
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratorDiagnostics);
        AssertNoCompilationErrors(run);

        var generated = run.GeneratedSource;
        Assert.Contains("public Foo(global::Sample.IBar bar) : this()", generated);
        Assert.DoesNotContain("public Foo()", generated);
    }

    [Fact]
    public void ReportsInfoAndFallsBackToLazyResolutionWhenOnlyParameterizedConstructorExists()
    {
        const string source = """
            using JASM.DependencyInjection;

            namespace Sample
            {
                public interface IBar { }

                public partial class Foo
                {
                    public Foo(int value) { }

                    [Inject(ConstructorInjection = true)]
                    public partial IBar Bar { get; set; }
                }
            }
            """;

        var run = Run(source);

        Assert.Contains(run.GeneratorDiagnostics, d => d.Id == "JASM0005");
        AssertNoCompilationErrors(run);

        var generated = run.GeneratedSource;
        Assert.DoesNotContain("public Foo(global::Sample.IBar bar)", generated);
        Assert.Contains(LocatorGetIBar, generated);
    }

    [Fact]
    public void GeneratesConstructorAndHookWhenUserImplementsOnInjected()
    {
        const string source = """
            using JASM.DependencyInjection;

            namespace Sample
            {
                public interface IBar { }

                public partial class Foo
                {
                    [Inject]
                    public partial IBar Bar { get; set; }

                    partial void OnInjected()
                    {
                        _ = Bar;
                    }
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratorDiagnostics);
        AssertNoCompilationErrors(run);

        var generated = run.GeneratedSource;
        Assert.Contains("partial void OnInjected();", generated);
        Assert.Contains("OnInjected();", generated);
        Assert.Contains("public Foo()", generated);
    }

    [Fact]
    public void DoesNotRedeclareOnInjectedHookWhenUserDeclaresIt()
    {
        const string source = """
            using JASM.DependencyInjection;

            namespace Sample
            {
                public interface IBar { }

                public partial class Foo
                {
                    partial void OnInjected();

                    [Inject]
                    public partial IBar Bar { get; set; }
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratorDiagnostics);
        AssertNoCompilationErrors(run);

        var generated = run.GeneratedSource;
        Assert.DoesNotContain("partial void OnInjected();", generated);
        Assert.Contains("OnInjected();", generated);
    }

    [Fact]
    public void DoesNotGenerateConstructorOrHookWhenNoMemberUsesConstructorInjection()
    {
        const string source = """
            using JASM.DependencyInjection;

            namespace Sample
            {
                public interface IBar { }
                public interface IBaz { }

                public partial class Foo
                {
                    [Inject]
                    public partial IBar Bar { get; set; }

                    [Inject]
                    public partial IBaz Baz { get; }
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratorDiagnostics);
        AssertNoCompilationErrors(run);

        var generated = run.GeneratedSource;
        Assert.DoesNotContain("public Foo(", generated);
        Assert.DoesNotContain("OnInjected", generated);
        Assert.Contains(LocatorGetIBar, generated);
    }

    [Fact]
    public void EmitsOneImplementationPerPropertyInDeclarationOrder()
    {
        const string source = """
            using JASM.DependencyInjection;

            namespace Sample
            {
                public interface IBar { }
                public interface IBaz { }

                public partial class Foo
                {
                    [Inject(ConstructorInjection = true)]
                    public partial IBar Bar { get; set; }

                    [Inject(ConstructorInjection = true)]
                    public partial IBaz Baz { get; set; }
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratorDiagnostics);
        AssertNoCompilationErrors(run);

        var generated = run.GeneratedSource;
        Assert.Contains("public Foo(global::Sample.IBar bar, global::Sample.IBaz baz)", generated);
        Assert.True(
            generated.IndexOf("partial global::Sample.IBar Bar", StringComparison.Ordinal) <
            generated.IndexOf("partial global::Sample.IBaz Baz", StringComparison.Ordinal));
    }

    [Fact]
    public void GeneratedCodeProducesNoNullableWarnings()
    {
        const string source = """
            using JASM.DependencyInjection;

            namespace Sample
            {
                public interface IBar { }
                public interface IBaz { }

                public partial class Foo
                {
                    public Foo() { }

                    [Inject]
                    public partial IBar Bar { get; set; }

                    [Inject]
                    public partial IBaz Baz { get; }
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratorDiagnostics);
        AssertNoCompilationErrors(run);

        var warnings = run.Output.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(d => d.Severity == DiagnosticSeverity.Warning)
            .Select(d => d.ToString())
            .ToArray();

        Assert.True(warnings.Length == 0, string.Join(Environment.NewLine, warnings));
    }

    [Fact]
    public void ReportsJasm0001WhenPropertyIsNotPartial()
    {
        const string source = """
            using JASM.DependencyInjection;

            namespace Sample
            {
                public interface IBar { }

                public partial class Foo
                {
                    [Inject] public IBar Bar { get; }
                }
            }
            """;

        var run = Run(source);

        Assert.Contains(run.GeneratorDiagnostics, d => d.Id == "JASM0001");
        Assert.Empty(run.GeneratedSources);
    }

    [Fact]
    public void ReportsJasm0002WhenContainingTypeIsNotPartial()
    {
        const string source = """
            using JASM.DependencyInjection;

            namespace Sample
            {
                public interface IBar { }

                public class Foo
                {
                    [Inject] public partial IBar Bar { get; }
                }
            }
            """;

        var run = Run(source);

        Assert.Contains(run.GeneratorDiagnostics, d => d.Id == "JASM0002");
        Assert.Empty(run.GeneratedSources);
    }

    [Fact]
    public void ReportsJasm0003ForStaticProperties()
    {
        const string source = """
            using JASM.DependencyInjection;

            namespace Sample
            {
                public interface IBar { }

                public partial class Foo
                {
                    [Inject] public static partial IBar Bar { get; }
                }
            }
            """;

        var run = Run(source);

        Assert.Contains(run.GeneratorDiagnostics, d => d.Id == "JASM0003");
        Assert.Empty(run.GeneratedSources);
    }

    [Fact]
    public void ReportsJasm0004ForGenericTypes()
    {
        const string source = """
            using JASM.DependencyInjection;

            namespace Sample
            {
                public interface IBar { }

                public partial class Foo<T>
                {
                    [Inject] public partial IBar Bar { get; }
                }
            }
            """;

        var run = Run(source);

        Assert.Contains(run.GeneratorDiagnostics, d => d.Id == "JASM0004");
        Assert.Empty(run.GeneratedSources);
    }

    [Fact]
    public void NullablePropertyUsesGetOrDefaultAndBecomesNullableConstructorParameter()
    {
        const string source = """
            using JASM.DependencyInjection;

            namespace Sample
            {
                public interface IBar { }

                public partial class Foo
                {
                    [Inject(ConstructorInjection = true)]
                    public partial IBar? Bar { get; set; }
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratorDiagnostics);
        AssertNoCompilationErrors(run);

        var generated = run.GeneratedSource;
        Assert.Contains(
            "get => field ??= global::JASM.DependencyInjection.InjectServiceLocator.GetOrDefault<global::Sample.IBar?>()",
            generated);
        Assert.DoesNotContain("InjectServiceLocator.Get<global::Sample.IBar?>()", generated);
        Assert.Contains("public Foo(global::Sample.IBar? bar)", generated);
    }

    [Fact]
    public void ConstructorInjectionDefaultsToFalse()
    {
        const string source = """
            using JASM.DependencyInjection;

            namespace Sample
            {
                public interface IBar { }

                public partial class Foo
                {
                    [Inject]
                    public partial IBar Bar { get; set; }
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratorDiagnostics);
        AssertNoCompilationErrors(run);

        var generated = run.GeneratedSource;
        Assert.DoesNotContain("public Foo(", generated);
        Assert.DoesNotContain("public Foo(global::Sample.IBar bar)", generated);
        Assert.DoesNotContain("Bar = bar;", generated);
        Assert.Contains(LocatorGetIBar, generated);
    }

    [Fact]
    public void ExpressionPropertyIsNotAssignedInTheConstructorByDefault()
    {
        const string source = """
            using JASM.DependencyInjection;

            namespace Serilog
            {
                public interface ILogger { }

                public static class Log
                {
                    public static ILogger ForContext<T>() => null!;
                }
            }

            namespace Sample
            {
                public partial class Foo
                {
                    [Inject("global::Serilog.Log.ForContext<global::Sample.Foo>()")]
                    public partial global::Serilog.ILogger Logger { get; set; }
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratorDiagnostics);
        AssertNoCompilationErrors(run);

        var generated = run.GeneratedSource;
        Assert.Contains("get => field ??= global::Serilog.Log.ForContext<global::Sample.Foo>();", generated);
        Assert.DoesNotContain("Logger = global::Serilog.Log.ForContext<global::Sample.Foo>();", generated);
    }

    [Fact]
    public void EmitsServiceProviderBasedLocator()
    {
        const string source = """
            using JASM.DependencyInjection;

            namespace Sample
            {
                public interface IBar { }

                public partial class Foo
                {
                    [Inject]
                    public partial IBar Bar { get; set; }
                }
            }
            """;

        var run = Run(source);

        AssertNoCompilationErrors(run);

        var attributeSource = run.AttributeSource;
        Assert.Contains("using Microsoft.Extensions.DependencyInjection;", attributeSource);
        Assert.Contains("global::System.IServiceProvider? Services", attributeSource);
        Assert.Contains("public static T Get<T>()", attributeSource);
        Assert.Contains("public static T? GetOrDefault<T>()", attributeSource);
        Assert.Contains("services.GetRequiredService<T>()", attributeSource);
        Assert.Contains("services.GetService<T>()", attributeSource);
        Assert.DoesNotContain("Resolver", attributeSource);
    }

    /// <summary>
    /// 断言编译结果中没有任何错误级诊断。
    /// </summary>
    private static void AssertNoCompilationErrors(GeneratorRun run)
    {
        var errors = run.Output.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d => d.ToString())
            .ToArray();

        Assert.True(errors.Length == 0, string.Join(Environment.NewLine, errors));
    }

    // 用给定的源码片段构造一次内存编译，并运行源生成器。
    private static GeneratorRun Run(string source)
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.Preview);
        var syntaxTree = CSharpSyntaxTree.ParseText(source, parseOptions);

        var compilation = CSharpCompilation.Create(
            "InjectGeneratorTests",
            [syntaxTree],
            _frameworkReferences.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new InjectGenerator().AsSourceGenerator()],
            parseOptions: parseOptions);

        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var generatorDiagnostics);

        return new GeneratorRun(driver.GetRunResult(), outputCompilation, generatorDiagnostics);
    }

    /// <summary>
    /// 一次生成器运行的产物：生成结果、更新后的编译以及生成器诊断。
    /// </summary>
    private sealed record GeneratorRun(
        GeneratorDriverRunResult Result,
        Compilation Output,
        ImmutableArray<Diagnostic> GeneratorDiagnostics)
    {
        // 排除无条件注入的 Attributes 源，只保留按类型生成的源码。
        public IReadOnlyList<string> GeneratedSources => Result.Results
            .SelectMany(result => result.GeneratedSources)
            .Where(source => !source.HintName.EndsWith("Attributes.g.cs", StringComparison.Ordinal))
            .Select(source => source.SourceText.ToString())
            .ToArray();

        public string GeneratedSource => string.Join(Environment.NewLine, GeneratedSources);

        // 单独取出 Attributes.g.cs，便于断言注入的特性与服务定位器源码。
        public string AttributeSource => string.Join(
            Environment.NewLine,
            Result.Results
                .SelectMany(result => result.GeneratedSources)
                .Where(source => source.HintName.EndsWith("Attributes.g.cs", StringComparison.Ordinal))
                .Select(source => source.SourceText.ToString()));
    }
}
