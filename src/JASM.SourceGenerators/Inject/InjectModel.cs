using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace JASM.SourceGenerators.Inject;

/// <summary>
/// 生成构造函数的策略。
/// </summary>
internal enum ConstructorStrategy
{
    /// <summary>不生成构造函数；被注入成员按需惰性解析。</summary>
    None,

    /// <summary>
    /// 类型未声明任何构造函数，因此当有成员选择构造函数注入时，生成 <c>T()</c> 和 <c>T(services...)</c>。
    /// </summary>
    New,

    /// <summary>
    /// 类型声明了无参构造函数，因此当有成员选择构造函数注入时，只生成 <c>T(services...) : this()</c>。
    /// </summary>
    ChainToParameterless
}

/// <summary>
/// 记录源码位置，便于在诊断中复用。
/// </summary>
internal sealed record LocationInfo(string FilePath, TextSpan TextSpan, LinePositionSpan LineSpan)
{
    /// <summary>
    /// 转换为 Roslyn 的 <see cref="Microsoft.CodeAnalysis.Location"/>。
    /// </summary>
    public Location ToLocation() => Location.Create(FilePath, TextSpan, LineSpan);

    /// <summary>
    /// 从 Roslyn 位置构造位置信息；位置或其语法树为空时返回 <see langword="null"/>。
    /// </summary>
    public static LocationInfo? From(Location? location)
    {
        if (location?.SourceTree is null)
            return null;

        return new LocationInfo(location.SourceTree.FilePath, location.SourceSpan, location.GetLineSpan().Span);
    }

    /// <summary>
    /// 从语法节点构造位置信息。
    /// </summary>
    public static LocationInfo? From(SyntaxNode? node) => From(node?.GetLocation());
}

/// <summary>
/// 待报告的诊断信息；<paramref name="IsBlocking"/> 为真时会阻止该类型的代码生成。
/// </summary>
internal sealed record DiagnosticInfo(string Id, LocationInfo? Location, string[] MessageArgs, bool IsBlocking = true)
{
    /// <summary>
    /// 转换为 Roslyn 诊断对象；无位置时使用 <see cref="Microsoft.CodeAnalysis.Location.None"/>。
    /// </summary>
    public Diagnostic ToDiagnostic() =>
        Diagnostic.Create(InjectDiagnostics.FromId(Id), Location?.ToLocation() ?? Microsoft.CodeAnalysis.Location.None, MessageArgs);
}

/// <summary>
/// 描述一个被 [Inject] 标记的属性。
/// </summary>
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
    /// 该属性是否由生成的构造函数赋值。需通过 <c>[Inject(ConstructorInjection = true)]</c> 选择启用，
    /// 且要求存在 setter；其余情况保持惰性解析。
    /// </summary>
    public bool IsConstructorInjectable => ConstructorInjection && HasSetter;
}

/// <summary>
/// 描述一个包含 [Inject] 成员的类型。
/// </summary>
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

/// <summary>
/// 一个属性及其所属类型、相关诊断的组合，供生成阶段使用。
/// </summary>
internal sealed record InjectTarget(
    InjectTypeInfo Type,
    InjectPropertyInfo Property,
    DiagnosticInfo? PropertyDiagnostic,
    DiagnosticInfo? TypeDiagnostic);
