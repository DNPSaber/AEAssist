using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace AEAssist4.Analyzers;

/// <summary>
/// AEAS0002：生产代码禁用 <c>[PluginService]</c>。Dalamud 服务须经 DI 构造注入获取，
/// 不得使用 Dalamud 的 <c>[PluginService]</c> 静态属性注入，否则破坏抽象层与可模拟性。
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NoPluginServiceAttributeAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "AEAS0002";

    private const string PluginServiceAttrFqn = "Dalamud.IoC.PluginServiceAttribute";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        title: "禁用 [PluginService]",
        messageFormat: "生产代码不得使用 [PluginService]；Dalamud 服务经 DI 构造注入获取（见 AGENTS.md）",
        category: "Architecture",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
        => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(static ctx =>
        {
            var pluginServiceType = ctx.Compilation.GetTypeByMetadataName(PluginServiceAttrFqn);
            if (pluginServiceType is null)
                return;

            ctx.RegisterSyntaxNodeAction(
                nodeCtx => Analyze(nodeCtx, pluginServiceType),
                SyntaxKind.Attribute);
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context, INamedTypeSymbol pluginServiceType)
    {
        var attr = (AttributeSyntax)context.Node;
        var symbol = context.SemanticModel.GetSymbolInfo(attr, context.CancellationToken).Symbol;
        var attrType = (symbol as IMethodSymbol)?.ContainingType
            ?? context.SemanticModel.GetTypeInfo(attr, context.CancellationToken).Type as INamedTypeSymbol;
        if (attrType is null)
            return;

        if (!SymbolEqualityComparer.Default.Equals(attrType.OriginalDefinition, pluginServiceType)
            || !AnalyzerHelpers.IsExactNamespace(attrType.ContainingNamespace, "Dalamud", "IoC"))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Rule, attr.GetLocation()));
    }
}
