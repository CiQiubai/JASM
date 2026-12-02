using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using System.Collections.Immutable;
using System.Text;

namespace JASM.SourceGenerators.Inject;

/// <summary>
/// [Inject] 特性驱动的增量源生成器：为标记了该特性的 partial 属性生成惰性解析或构造函数注入代码。
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class InjectGenerator : IIncrementalGenerator
{
    private const string AttributeMetadataName = "JASM.DependencyInjection.InjectAttribute";

    /// <summary>
    /// 注册生成器的各处理阶段。
    /// </summary>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // 先无条件注入 InjectAttribute 与 InjectServiceLocator 的源码。
        context.RegisterPostInitializationOutput(static ctx =>
            ctx.AddSource(InjectAttributeSource.HintName, SourceText.From(InjectAttributeSource.Source, Encoding.UTF8)));

        // 仅对标记了 [Inject] 的属性声明建模，并过滤掉建模失败的结果。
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

        // 同一诊断（相同 ID、位置与消息参数）只报告一次。
        var reported = new HashSet<string>(StringComparer.Ordinal);

        foreach (var target in targets)
        {
            Report(context, target.TypeDiagnostic, reported);
            Report(context, target.PropertyDiagnostic, reported);
        }

        // 按所属类型分组，每个类型只生成一个 partial 声明。
        foreach (var group in targets.GroupBy(target => target.Type.Key, StringComparer.Ordinal))
        {
            var first = group.First();
            if (!first.Type.IsValid)
                continue;

            // 任一属性或类型存在阻断性诊断时跳过该类型的代码生成。
            if (group.Any(target => IsBlocking(target.PropertyDiagnostic) || IsBlocking(target.TypeDiagnostic)))
                continue;

            // 按源码中的声明顺序排列属性。
            var properties = group
                .Select(target => target.Property)
                .OrderBy(property => property.Order)
                .ToArray();

            // 若无法生成构造函数却存在构造函数注入请求，给出信息级提示（不阻断生成）。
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

        // 无位置时仅以 ID 去重；有位置时附加文件与偏移及消息参数。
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

        // 将命名空间与类型名中非法字符替换为下划线，得到合法的提示名称。
        foreach (var character in prefix)
            builder.Append(char.IsLetterOrDigit(character) || character is '.' or '_' ? character : '_');

        builder.Append(".Inject.g.cs");
        return builder.ToString();
    }
}
