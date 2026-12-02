using Microsoft.CodeAnalysis;

namespace JASM.SourceGenerators.Inject;

/// <summary>
/// 定义 [Inject] 源生成器所报告的诊断描述符。
/// </summary>
internal static class InjectDiagnostics
{
    private const string Category = "JASM.DependencyInjection";

    /// <summary>JASM0001：被注入的属性必须声明为 partial。</summary>
    public static DiagnosticDescriptor PropertyMustBePartial { get; } = new(
        id: "JASM0001",
        title: "Injected property must be partial",
        messageFormat: "Property '{0}' marked with [Inject] must be declared 'partial'",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>JASM0002：包含 [Inject] 成员的类型必须声明为 partial。</summary>
    public static DiagnosticDescriptor ContainingTypeMustBePartial { get; } = new(
        id: "JASM0002",
        title: "Containing type must be partial",
        messageFormat: "Type '{0}' contains [Inject] members but is not declared 'partial'",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>JASM0003：被注入属性的形态非法（静态、索引器或抽象）。</summary>
    public static DiagnosticDescriptor InvalidProperty { get; } = new(
        id: "JASM0003",
        title: "Injected property shape is invalid",
        messageFormat: "Property '{0}' marked with [Inject] must be a non-static, non-indexer, non-abstract instance property",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>JASM0004：不支持泛型或嵌套类型。</summary>
    public static DiagnosticDescriptor UnsupportedType { get; } = new(
        id: "JASM0004",
        title: "Generic or nested types are not supported",
        messageFormat: "Type '{0}' cannot use [Inject]: generic and nested types are not supported",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>JASM0005：因仅存在带参构造函数，构造函数注入被跳过（信息级提示）。</summary>
    public static DiagnosticDescriptor ConstructorInjectionSkipped { get; } = new(
        id: "JASM0005",
        title: "Constructor injection skipped",
        messageFormat: "Type '{0}' declares only parameterized constructors, so [Inject] members will be resolved lazily through the service locator instead of constructor injection",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Info,
        isEnabledByDefault: true);

    /// <summary>
    /// 根据诊断 ID 查找对应的描述符。
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">传入未知的诊断 ID 时抛出。</exception>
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
