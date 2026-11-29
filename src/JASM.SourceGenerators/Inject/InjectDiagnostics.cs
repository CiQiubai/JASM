using Microsoft.CodeAnalysis;

namespace JASM.SourceGenerators.Inject;

internal static class InjectDiagnostics
{
    private const string Category = "JASM.DependencyInjection";

    public static DiagnosticDescriptor PropertyMustBePartial { get; } = new(
        id: "JASM0001",
        title: "Injected property must be partial",
        messageFormat: "Property '{0}' marked with [Inject] must be declared 'partial'",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static DiagnosticDescriptor ContainingTypeMustBePartial { get; } = new(
        id: "JASM0002",
        title: "Containing type must be partial",
        messageFormat: "Type '{0}' contains [Inject] members but is not declared 'partial'",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static DiagnosticDescriptor InvalidProperty { get; } = new(
        id: "JASM0003",
        title: "Injected property shape is invalid",
        messageFormat: "Property '{0}' marked with [Inject] must be a non-static, non-indexer, non-abstract instance property",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static DiagnosticDescriptor UnsupportedType { get; } = new(
        id: "JASM0004",
        title: "Generic or nested types are not supported",
        messageFormat: "Type '{0}' cannot use [Inject]: generic and nested types are not supported",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static DiagnosticDescriptor ConstructorInjectionSkipped { get; } = new(
        id: "JASM0005",
        title: "Constructor injection skipped",
        messageFormat: "Type '{0}' declares only parameterized constructors, so [Inject] members will be resolved lazily through the service locator instead of constructor injection",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Info,
        isEnabledByDefault: true);

    public static DiagnosticDescriptor FromId(string id) => id switch
    {
        "JASM0001" => PropertyMustBePartial,
        "JASM0002" => ContainingTypeMustBePartial,
        "JASM0003" => InvalidProperty,
        "JASM0004" => UnsupportedType,
        "JASM0005" => ConstructorInjectionSkipped,
        _ => throw new ArgumentOutOfRangeException(nameof(id), id, "Unknown diagnostic id")
    };
}
