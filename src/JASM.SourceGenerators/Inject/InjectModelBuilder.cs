using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace JASM.SourceGenerators.Inject;

/// <summary>
/// 从 Roslyn 符号与语法信息构建 [Inject] 生成所需的模型，并产出相应的诊断。
/// </summary>
internal static class InjectModelBuilder
{
    private const string InjectAttributeFullName = "JASM.DependencyInjection.InjectAttribute";

    // 使用完全限定名，并保留可空引用类型注解（即末尾的 ?）。
    private static readonly SymbolDisplayFormat _typeFormat = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    /// <summary>
    /// 为单个 [Inject] 属性构建生成模型；目标不是属性或无法获取所属类型时返回 <see langword="null"/>。
    /// </summary>
    public static InjectTarget? Build(GeneratorAttributeSyntaxContext context, CancellationToken cancellationToken)
    {
        if (context.TargetSymbol is not IPropertySymbol property)
            return null;

        var type = property.ContainingType;
        if (type is null)
            return null;

        var propertySyntax = property.DeclaringSyntaxReferences.Length > 0
            ? property.DeclaringSyntaxReferences[0].GetSyntax(cancellationToken) as PropertyDeclarationSyntax
            : null;

        var propertyInfo = BuildProperty(property, propertySyntax);
        var typeInfo = BuildType(type, cancellationToken);
        // 类型级诊断优先；一旦类型不合法就不再检查属性。
        var typeDiagnostic = ValidateType(type, typeInfo, cancellationToken);
        var propertyDiagnostic = typeDiagnostic is null ? ValidateProperty(property, propertySyntax, propertyInfo) : null;

        return new InjectTarget(typeInfo, propertyInfo, propertyDiagnostic, typeDiagnostic);
    }

    private static InjectPropertyInfo BuildProperty(IPropertySymbol property, PropertyDeclarationSyntax? syntax)
    {
        var modifiers = BuildModifiers(syntax?.Modifiers, property.DeclaredAccessibility);
        var (expression, allowModification, constructorInjection) = ReadAttribute(property);
        var hasSetter = property.SetMethod is not null;
        var type = property.Type.ToDisplayString(_typeFormat);

        return new InjectPropertyInfo(
            Name: property.Name,
            Type: type,
            IsReferenceType: property.Type.IsReferenceType,
            IsNullable: type.EndsWith("?"),
            Modifiers: modifiers,
            Expression: expression,
            AllowModification: allowModification,
            ConstructorInjection: constructorInjection,
            HasSetter: hasSetter,
            SetterKeyword: hasSetter && property.SetMethod!.IsInitOnly ? "init" : "set",
            Order: property.Locations.Length > 0 ? property.Locations[0].SourceSpan.Start : 0);
    }

    private static InjectTypeInfo BuildType(INamedTypeSymbol type, CancellationToken cancellationToken)
    {
        var key = type.ToDisplayString(_typeFormat);
        var ns = type.ContainingNamespace is { IsGlobalNamespace: false } containingNamespace
            ? containingNamespace.ToDisplayString()
            : null;

        var syntax = type.DeclaringSyntaxReferences.Length > 0
            ? type.DeclaringSyntaxReferences[0].GetSyntax(cancellationToken) as TypeDeclarationSyntax
            : null;

        var isPartial = syntax?.Modifiers.Any(SyntaxKind.PartialKeyword) ?? false;
        var isFileLocal = syntax?.Modifiers.Any(SyntaxKind.FileKeyword) ?? false;
        var isNested = type.ContainingType is not null;
        var isGeneric = type.Arity > 0;

        // 只有同时满足 partial、非嵌套、非泛型、非 file 局部且为 class/struct/record 的类型才可生成。
        var isValid = isPartial && !isNested && !isGeneric && !isFileLocal &&
                      syntax is not null &&
                      syntax is ClassDeclarationSyntax or StructDeclarationSyntax or RecordDeclarationSyntax;

        var keyword = syntax is null ? "class" : GetDeclarationKeyword(syntax);
        var modifiers = syntax is null
            ? AccessibilityText(type.DeclaredAccessibility)
            : BuildModifiers(syntax.Modifiers, type.DeclaredAccessibility);

        return new InjectTypeInfo(
            Key: key,
            Namespace: ns,
            Name: type.Name,
            DeclarationKeyword: keyword,
            Modifiers: modifiers,
            IsValid: isValid,
            IsAbstract: type.IsAbstract,
            Strategy: DetermineStrategy(type, isValid),
            HasOnInjected: HasOnInjected(type),
            DeclaresOnInjectedDefinition: DeclaresOnInjectedDefinition(type),
            Location: LocationInfo.From(type.Locations.Length > 0 ? type.Locations[0] : null));
    }

    private static ConstructorStrategy DetermineStrategy(INamedTypeSymbol type, bool isValid)
    {
        // 抽象或无效类型不生成构造函数，属性保持惰性解析。
        if (!isValid || type.IsAbstract)
            return ConstructorStrategy.None;

        // 只考虑用户显式声明的实例构造函数（排除编译器隐式生成的）。
        var userConstructors = type.InstanceConstructors
            .Where(c => !c.IsStatic && !c.IsImplicitlyDeclared)
            .ToArray();

        if (userConstructors.Length == 0)
            return ConstructorStrategy.New;

        if (userConstructors.Any(c => c.Parameters.Length == 0))
            return ConstructorStrategy.ChainToParameterless;

        return ConstructorStrategy.None;
    }

    private static bool HasOnInjected(INamedTypeSymbol type) =>
        type.DeclaringSyntaxReferences.Any(reference =>
            reference.GetSyntax() is TypeDeclarationSyntax typeSyntax &&
            typeSyntax.Members.OfType<MethodDeclarationSyntax>().Any(method =>
                method.Identifier.ValueText == "OnInjected" &&
                method.ParameterList.Parameters.Count == 0 &&
                method.Modifiers.Any(SyntaxKind.PartialKeyword)));

    private static bool DeclaresOnInjectedDefinition(INamedTypeSymbol type) =>
        type.DeclaringSyntaxReferences.Any(reference =>
            reference.GetSyntax() is TypeDeclarationSyntax typeSyntax &&
            typeSyntax.Members.OfType<MethodDeclarationSyntax>().Any(method =>
                method.Identifier.ValueText == "OnInjected" &&
                method.ParameterList.Parameters.Count == 0 &&
                method.Body is null &&
                method.ExpressionBody is null &&
                method.Modifiers.Any(SyntaxKind.PartialKeyword)));

    private static DiagnosticInfo? ValidateType(INamedTypeSymbol type, InjectTypeInfo info, CancellationToken cancellationToken)
    {
        if (info.IsValid)
            return null;

        var syntax = type.DeclaringSyntaxReferences.Length > 0
            ? type.DeclaringSyntaxReferences[0].GetSyntax(cancellationToken)
            : null;

        // 泛型或嵌套类型优先报告为不支持。
        if (type.Arity > 0 || type.ContainingType is not null)
        {
            return new DiagnosticInfo(
                InjectDiagnostics.UnsupportedType.Id,
                LocationInfo.From(type.Locations.Length > 0 ? type.Locations[0] : null),
                [type.Name]);
        }

        var isPartial = syntax is TypeDeclarationSyntax tds && tds.Modifiers.Any(SyntaxKind.PartialKeyword);
        if (!isPartial)
        {
            return new DiagnosticInfo(
                InjectDiagnostics.ContainingTypeMustBePartial.Id,
                LocationInfo.From(syntax),
                [type.Name]);
        }

        return new DiagnosticInfo(
            InjectDiagnostics.UnsupportedType.Id,
            LocationInfo.From(type.Locations.Length > 0 ? type.Locations[0] : null),
            [type.Name]);
    }

    private static DiagnosticInfo? ValidateProperty(
        IPropertySymbol property,
        PropertyDeclarationSyntax? syntax,
        InjectPropertyInfo info)
    {
        if (syntax is null)
            return null;

        var isPartial = syntax.Modifiers.Any(SyntaxKind.PartialKeyword);
        if (!isPartial)
        {
            return new DiagnosticInfo(
                InjectDiagnostics.PropertyMustBePartial.Id,
                LocationInfo.From(syntax),
                [property.Name]);
        }

        if (property.IsStatic || property.IsIndexer || property.IsAbstract)
        {
            return new DiagnosticInfo(
                InjectDiagnostics.InvalidProperty.Id,
                LocationInfo.From(syntax),
                [property.Name]);
        }

        return null;
    }

    private static (string? Expression, bool AllowModification, bool ConstructorInjection) ReadAttribute(
        IPropertySymbol property)
    {
        foreach (var attribute in property.GetAttributes())
        {
            if (attribute.AttributeClass?.ToDisplayString() != InjectAttributeFullName)
                continue;

            string? expression = null;
            if (attribute.ConstructorArguments.Length > 0 && attribute.ConstructorArguments[0].Value is string value)
                expression = value;

            var allowModification = false;
            var constructorInjection = false;
            foreach (var named in attribute.NamedArguments)
            {
                if (named.Value.Value is not bool flag)
                    continue;

                if (named.Key == "AllowModification")
                    allowModification = flag;
                else if (named.Key == "ConstructorInjection")
                    constructorInjection = flag;
            }

            return (expression, allowModification, constructorInjection);
        }

        return (null, false, false);
    }

    private static string GetDeclarationKeyword(TypeDeclarationSyntax syntax) => syntax switch
    {
        // record 可能是 record / record class / record struct，需要保留其原始关键字组合。
        RecordDeclarationSyntax record => record.ClassOrStructKeyword.IsKind(SyntaxKind.StructKeyword)
            ? "record struct"
            : record.ClassOrStructKeyword.IsKind(SyntaxKind.ClassKeyword)
                ? "record class"
                : "record",
        StructDeclarationSyntax => "struct",
        InterfaceDeclarationSyntax => "interface",
        _ => "class"
    };

    private static string BuildModifiers(SyntaxTokenList? syntaxModifiers, Accessibility accessibility)
    {
        if (syntaxModifiers is null)
            return AccessibilityText(accessibility);

        var parts = syntaxModifiers.Value
            .Where(token => !token.IsKind(SyntaxKind.PartialKeyword))
            .Select(token => token.Text)
            .ToList();

        if (parts.Count == 0)
            return AccessibilityText(accessibility);

        return string.Join(" ", parts);
    }

    private static string AccessibilityText(Accessibility accessibility) => accessibility switch
    {
        Accessibility.Public => "public",
        Accessibility.Internal => "internal",
        Accessibility.Private => "private",
        Accessibility.Protected => "protected",
        Accessibility.ProtectedOrInternal => "protected internal",
        Accessibility.ProtectedAndInternal => "private protected",
        _ => "internal"
    };
}
