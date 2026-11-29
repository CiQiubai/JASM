using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace JASM.SourceGenerators.Inject;

internal enum ConstructorStrategy
{
    /// <summary>No constructors are generated; injected members are resolved lazily.</summary>
    None,

    /// <summary>
    /// The type declares no constructor, so <c>T()</c> and <c>T(services...)</c> are generated when a
    /// member opts into constructor injection.
    /// </summary>
    New,

    /// <summary>
    /// The type declares a parameterless constructor, so only <c>T(services...) : this()</c> is generated
    /// when a member opts into constructor injection.
    /// </summary>
    ChainToParameterless
}

internal sealed record LocationInfo(string FilePath, TextSpan TextSpan, LinePositionSpan LineSpan)
{
    public Location ToLocation() => Location.Create(FilePath, TextSpan, LineSpan);

    public static LocationInfo? From(Location? location)
    {
        if (location?.SourceTree is null)
            return null;

        return new LocationInfo(location.SourceTree.FilePath, location.SourceSpan, location.GetLineSpan().Span);
    }

    public static LocationInfo? From(SyntaxNode? node) => From(node?.GetLocation());
}

internal sealed record DiagnosticInfo(string Id, LocationInfo? Location, string[] MessageArgs, bool IsBlocking = true)
{
    public Diagnostic ToDiagnostic() =>
        Diagnostic.Create(InjectDiagnostics.FromId(Id), Location?.ToLocation() ?? Microsoft.CodeAnalysis.Location.None, MessageArgs);
}

internal sealed record InjectPropertyInfo(
    string Name,
    string Type,
    bool IsReferenceType,
    bool IsNullable,
    string Modifiers,
    string? Expression,
    bool AllowModification,
    bool ConstructorInjection,
    bool HasSetter,
    string SetterKeyword,
    int Order)
{
    /// <summary>
    /// Whether the property is assigned by a generated constructor. Opt-in via
    /// <c>[Inject(ConstructorInjection = true)]</c> and requires a setter; everything else stays lazy.
    /// </summary>
    public bool IsConstructorInjectable => ConstructorInjection && HasSetter;
}

internal sealed record InjectTypeInfo(
    string Key,
    string? Namespace,
    string Name,
    string DeclarationKeyword,
    string Modifiers,
    bool IsValid,
    bool IsAbstract,
    ConstructorStrategy Strategy,
    bool HasOnInjected,
    bool DeclaresOnInjectedDefinition,
    LocationInfo? Location);

internal sealed record InjectTarget(
    InjectTypeInfo Type,
    InjectPropertyInfo Property,
    DiagnosticInfo? PropertyDiagnostic,
    DiagnosticInfo? TypeDiagnostic);
