using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace AEAssist4.Analyzers;

/// <summary>
/// AEAS0004：AEAssist4.* 命名空间段不得为 "Dalamud"。否则会遮蔽厂商命名空间 Dalamud.*，
/// 导致 Framework 子命名空间内的 using Dalamud.X 解析失败（CS0234/CS0118）。用 Adapters 等替代。
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NoDalamudNamespaceSegmentAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "AEAS0004";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        title: "命名空间段不得为 Dalamud",
        messageFormat: "AEAssist4.* 命名空间段不得为 \"Dalamud\"，会遮蔽厂商命名空间 Dalamud.*；用 MemApi、Adapters 等非厂商命名空间段替代",
        category: "Architecture",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
        => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.NamespaceDeclaration, SyntaxKind.FileScopedNamespaceDeclaration);
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        if (context.SemanticModel.GetDeclaredSymbol(context.Node, context.CancellationToken) is not INamespaceSymbol ns) return;
        if (ns.IsGlobalNamespace) return;

        var hasDalamud = false;
        var outermost = ns;
        for (var curr = ns; !curr.IsGlobalNamespace; curr = curr.ContainingNamespace)
        {
            if (curr.Name == "Dalamud")
                hasDalamud = true;
            outermost = curr;
        }

        if (outermost.Name != "AEAssist4" || !hasDalamud)
            return;

        var loc = ((BaseNamespaceDeclarationSyntax)context.Node).Name.GetLocation();
        context.ReportDiagnostic(Diagnostic.Create(Rule, loc));
    }
}
