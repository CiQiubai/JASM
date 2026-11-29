using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using System.Collections.Immutable;
using System.Text;

namespace JASM.SourceGenerators.Inject;

[Generator(LanguageNames.CSharp)]
public sealed class InjectGenerator : IIncrementalGenerator
{
    private const string AttributeMetadataName = "JASM.DependencyInjection.InjectAttribute";

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        context.RegisterPostInitializationOutput(static ctx =>
            ctx.AddSource(InjectAttributeSource.HintName, SourceText.From(InjectAttributeSource.Source, Encoding.UTF8)));

        var targets = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                AttributeMetadataName,
                static (node, _) => node is PropertyDeclarationSyntax,
                static (ctx, ct) => InjectModelBuilder.Build(ctx, ct))
            .Where(static target => target is not null)
            .Select(static (target, _) => target!);

        context.RegisterSourceOutput(targets.Collect(), static (productionContext, collected) =>
            Execute(productionContext, collected));
    }

    private static void Execute(SourceProductionContext context, ImmutableArray<InjectTarget> targets)
    {
        if (targets.IsDefaultOrEmpty)
            return;

        var reported = new HashSet<string>(StringComparer.Ordinal);

        foreach (var target in targets)
        {
            Report(context, target.TypeDiagnostic, reported);
            Report(context, target.PropertyDiagnostic, reported);
        }

        foreach (var group in targets.GroupBy(target => target.Type.Key, StringComparer.Ordinal))
        {
            var first = group.First();
            if (!first.Type.IsValid)
                continue;

            if (group.Any(target => IsBlocking(target.PropertyDiagnostic) || IsBlocking(target.TypeDiagnostic)))
                continue;

            var properties = group
                .Select(target => target.Property)
                .OrderBy(property => property.Order)
                .ToArray();

            if (first.Type.Strategy == ConstructorStrategy.None && !first.Type.IsAbstract &&
                properties.Any(static property => property.IsConstructorInjectable))
            {
                Report(
                    context,
                    new DiagnosticInfo(
                        InjectDiagnostics.ConstructorInjectionSkipped.Id,
                        first.Type.Location,
                        [first.Type.Name],
                        IsBlocking: false),
                    reported);
            }

            context.AddSource(
                BuildHintName(first.Type),
                SourceText.From(InjectEmitter.Emit(first.Type, properties), Encoding.UTF8));
        }
    }

    private static bool IsBlocking(DiagnosticInfo? info) => info is { IsBlocking: true };

    private static void Report(SourceProductionContext context, DiagnosticInfo? info, HashSet<string> reported)
    {
        if (info is null)
            return;

        var key = info.Location is null
            ? info.Id
            : $"{info.Id}|{info.Location.FilePath}|{info.Location.TextSpan.Start}|{string.Join(";", info.MessageArgs)}";

        if (reported.Add(key))
            context.ReportDiagnostic(info.ToDiagnostic());
    }

    private static string BuildHintName(InjectTypeInfo type)
    {
        var prefix = type.Namespace is null ? type.Name : $"{type.Namespace}.{type.Name}";
        var builder = new StringBuilder(prefix.Length + 16);

        foreach (var character in prefix)
            builder.Append(char.IsLetterOrDigit(character) || character is '.' or '_' ? character : '_');

        builder.Append(".Inject.g.cs");
        return builder.ToString();
    }
}
