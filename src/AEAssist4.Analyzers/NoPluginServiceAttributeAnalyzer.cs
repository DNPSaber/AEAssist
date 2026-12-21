using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace AEAssist4.Analyzers;

/// <summary>
/// AEAS0002：Core 内禁用 [PluginService]。Dalamud 服务须经 DI 构造注入获取，
/// 不得用 Dalamud 的 [PluginService] 静态属性注入，否则破坏抽象层与可模拟性。
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NoPluginServiceAttributeAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "AEAS0002";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        title: "禁用 [PluginService]",
        messageFormat: "Core 内不得使用 [PluginService]；Dalamud 服务经 DI 构造注入获取（见 AGENTS.md）",
        category: "Architecture",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
        => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.Attribute);
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var attr = (AttributeSyntax)context.Node;
        var name = ExtractAttributeName(attr.Name);
        if (name is null || (name != "PluginService" && name != "PluginServiceAttribute"))
            return;
        if (context.SemanticModel.GetSymbolInfo(attr, context.CancellationToken).Symbol is not IMethodSymbol ctor) return;
        var t = ctor.ContainingType;
        if (t is null || t.Name != "PluginServiceAttribute") return;
        if (!AnalyzerHelpers.IsDalamudNamespace(t.ContainingNamespace)) return;
        context.ReportDiagnostic(Diagnostic.Create(Rule, attr.GetLocation()));
    }

    private static string? ExtractAttributeName(NameSyntax name) => name switch
    {
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
        _ => null,
    };
}
