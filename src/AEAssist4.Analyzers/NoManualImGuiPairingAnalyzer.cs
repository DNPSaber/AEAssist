using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace AEAssist4.Analyzers;

/// <summary>
/// AEAS0009：Core 与 ACR 内禁止手写成对 ImGui / ImGuiP / ImDrawListPtr / ImPlot 调用
/// （Begin/End、Push/Pop、TreeNode、Indent/Unindent、Columns、DrawList 裁剪与纹理栈等），
/// 须改用 <c>ImRaii</c> 或 <c>AEAssist4.ImGuiEx</c>（如 <c>ClipRectScope</c>）。<c>AEAssist4.ImGuiEx.*</c> 命名空间豁免。
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NoManualImGuiPairingAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "AEAS0009";

    private const string ImGuiType = "Dalamud.Bindings.ImGui.ImGui";
    private const string ImGuiPType = "Dalamud.Bindings.ImGui.ImGuiP";
    private const string ImDrawListPtrType = "Dalamud.Bindings.ImGui.ImDrawListPtr";
    private const string ImPlotType = "Dalamud.Bindings.ImPlot.ImPlot";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        title: "禁手写成对的 ImGui 调用",
        messageFormat: "不得手写 {0}()：成对的 Begin/End、Push/Pop 一律走 ImRaii 或 AEAssist4.ImGuiEx 的封装（漏一次配对就是界面错位，且没有任何异常与日志）",
        category: "Architecture",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
        => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(OnCompilationStart);
    }

    private static void OnCompilationStart(CompilationStartAnalysisContext context)
    {
        var symbols = new WellKnownSymbols(context.Compilation);
        if (!symbols.HasAnyTarget)
            return;

        context.RegisterSyntaxNodeAction(
            ctx => AnalyzeInvocation(ctx, symbols),
            SyntaxKind.InvocationExpression);
        context.RegisterSyntaxNodeAction(
            ctx => AnalyzeMethodGroup(ctx, symbols),
            SyntaxKind.SimpleMemberAccessExpression,
            SyntaxKind.MemberBindingExpression,
            SyntaxKind.IdentifierName);
    }

    private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context, WellKnownSymbols symbols)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        var name = AnalyzerHelpers.ExtractInvokedName(invocation.Expression);
        if (name is null || !AnalyzerHelpers.AllImGuiPairedCallNames.Contains(name))
            return;

        var info = context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken);
        if ((info.Symbol ?? info.CandidateSymbols.FirstOrDefault()) is not IMethodSymbol methodSymbol)
            return;

        ReportIfForbidden(context, invocation.GetLocation(), methodSymbol, symbols);
    }

    private static void AnalyzeMethodGroup(SyntaxNodeAnalysisContext context, WellKnownSymbols symbols)
    {
        var node = context.Node;
        if (node is IdentifierNameSyntax id)
        {
            if ((id.Parent is MemberAccessExpressionSyntax ma && ma.Name == id)
                || (id.Parent is MemberBindingExpressionSyntax mb && mb.Name == id)
                || (id.Parent is QualifiedNameSyntax q && q.Right == id)
                || (id.Parent is AliasQualifiedNameSyntax a && a.Name == id)
                || id.Parent is NameColonSyntax)
            {
                return;
            }
        }

        if (node.Parent is InvocationExpressionSyntax inv && inv.Expression == node)
            return;

        var name = node switch
        {
            MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
            MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
            IdentifierNameSyntax ident => ident.Identifier.ValueText,
            _ => null,
        };
        if (name is null || !AnalyzerHelpers.AllImGuiPairedCallNames.Contains(name))
            return;

        if (AnalyzerHelpers.IsInsideCref(node)
            || AnalyzerHelpers.IsInsideNameOf(node, context.SemanticModel, context.CancellationToken))
            return;

        var info = context.SemanticModel.GetSymbolInfo(node, context.CancellationToken);
        if ((info.Symbol ?? info.CandidateSymbols.FirstOrDefault()) is not IMethodSymbol methodSymbol)
            return;

        ReportIfForbidden(context, node.GetLocation(), methodSymbol, symbols);
    }

    private static void ReportIfForbidden(
        SyntaxNodeAnalysisContext context,
        Location location,
        IMethodSymbol methodSymbol,
        WellKnownSymbols symbols)
    {
        var owner = methodSymbol.ContainingType;
        if (owner is null || !symbols.IsForbiddenPairedCall(owner, methodSymbol.Name))
            return;

        if (AnalyzerHelpers.IsInImGuiExNamespace(context.ContainingSymbol))
            return;

        context.ReportDiagnostic(Diagnostic.Create(Rule, location, $"{owner.Name}.{methodSymbol.Name}"));
    }

    private sealed class WellKnownSymbols
    {
        private readonly INamedTypeSymbol? _imGui;
        private readonly INamedTypeSymbol? _imGuiP;
        private readonly INamedTypeSymbol? _imDrawListPtr;
        private readonly INamedTypeSymbol? _imPlot;

        public WellKnownSymbols(Compilation compilation)
        {
            _imGui = compilation.GetTypeByMetadataName(ImGuiType);
            _imGuiP = compilation.GetTypeByMetadataName(ImGuiPType);
            _imDrawListPtr = compilation.GetTypeByMetadataName(ImDrawListPtrType);
            _imPlot = compilation.GetTypeByMetadataName(ImPlotType);
        }

        public bool HasAnyTarget =>
            _imGui is not null || _imGuiP is not null || _imDrawListPtr is not null || _imPlot is not null;

        public bool IsForbiddenPairedCall(INamedTypeSymbol owner, string methodName)
        {
            var cmp = SymbolEqualityComparer.Default;
            if (cmp.Equals(owner, _imGui))
                return AnalyzerHelpers.ImGuiPairedCalls.Contains(methodName);
            if (cmp.Equals(owner, _imGuiP))
                return AnalyzerHelpers.ImGuiPPairedCalls.Contains(methodName);
            if (cmp.Equals(owner, _imDrawListPtr))
                return AnalyzerHelpers.ImDrawListPairedCalls.Contains(methodName);
            if (cmp.Equals(owner, _imPlot))
                return AnalyzerHelpers.ImPlotPairedCalls.Contains(methodName);
            return false;
        }
    }
}
