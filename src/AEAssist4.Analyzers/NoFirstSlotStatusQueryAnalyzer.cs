using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace AEAssist4.Analyzers;

/// <summary>
/// AEAS0015：禁止 ACR 生产代码直接使用仅返回首条记录的 <c>FrameQuery.Status</c> 判断存在性、来源或剩余时间；
/// 请改用 <c>StatusQuery.HasActiveStatus</c> / <c>StatusQuery.RemainingMs</c> / <c>StatusQuery.TryGetActive</c> / <c>StatusQuery.OwnedStacks</c>
/// 或 <c>FrameQuery.HasOwnedPlayerStatus</c> / <c>FrameQuery.OwnedStatusRemaining</c>。
/// （豁免 <c>StatusQuery</c>、<c>*DebugPanel</c> 与仅读取 <c>.Stacks</c> 的表达式。）
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NoFirstSlotStatusQueryAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "AEAS0015";

    private const string FrameQueryTypeFqn = "AEAssist4.CombatRoutine.Contracts.FrameQuery";
    private const string StatusQueryTypeFqn = "AEAssist4.ACR.Common.StatusQuery";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        title: "禁止在 ACR 决策代码中使用首条匹配的 FrameQuery.Status",
        messageFormat: "不得直接调用 FrameQuery.Status 判断状态存在性、来源或剩余时间（同键多来源或过期条目会遮蔽有效状态）；请改用 StatusQuery 或 FrameQuery.HasOwnedPlayerStatus/OwnedStatusRemaining",
        category: "Correctness",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "FrameQuery.Status 仅返回首个匹配槽位，同键多条并存（如双同职 HoT/减伤或过期旧条目）时会导致状态遮蔽。");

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
        var assemblyName = context.Compilation.AssemblyName ?? string.Empty;
        if (!assemblyName.StartsWith("AEAssist.ACR.", StringComparison.Ordinal)
            && !string.Equals(assemblyName, "AEAssist4.ACR.Common", StringComparison.Ordinal))
        {
            return;
        }

        var frameQueryType = context.Compilation.GetTypeByMetadataName(FrameQueryTypeFqn);
        if (frameQueryType is null)
            return;

        var statusQueryType = context.Compilation.GetTypeByMetadataName(StatusQueryTypeFqn);

        context.RegisterSyntaxNodeAction(
            ctx => AnalyzeInvocation(ctx, frameQueryType, statusQueryType),
            SyntaxKind.InvocationExpression);
    }

    private static void AnalyzeInvocation(
        SyntaxNodeAnalysisContext context,
        INamedTypeSymbol frameQueryType,
        INamedTypeSymbol? statusQueryType)
    {
        var node = (InvocationExpressionSyntax)context.Node;
        var invokedName = ExtractInvokedName(node.Expression);
        if (!string.Equals(invokedName, "Status", StringComparison.Ordinal))
            return;

        if (IsExemptType(context.ContainingSymbol?.ContainingType, statusQueryType))
            return;

        if (context.SemanticModel.GetSymbolInfo(node, context.CancellationToken).Symbol is not IMethodSymbol method)
            return;

        if (!SymbolEqualityComparer.Default.Equals(method.ContainingType, frameQueryType)
            || !string.Equals(method.Name, "Status", StringComparison.Ordinal))
        {
            return;
        }

        if (IsStacksOnlyRead(node))
            return;

        context.ReportDiagnostic(Diagnostic.Create(Rule, node.GetLocation()));
    }

    private static bool IsExemptType(INamedTypeSymbol? type, INamedTypeSymbol? statusQueryType)
    {
        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (statusQueryType is not null && SymbolEqualityComparer.Default.Equals(current, statusQueryType))
                return true;

            if (current.Name.EndsWith("DebugPanel", StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    /// <summary>豁免仅提取 <c>.Stacks</c> 属性的调用（如 <c>FrameQuery.Status(...)?.Stacks</c> 或 <c>is { Stacks: ... }</c>）。</summary>
    private static bool IsStacksOnlyRead(InvocationExpressionSyntax invocation)
    {
        SyntaxNode current = invocation;
        while (current.Parent is ParenthesizedExpressionSyntax)
            current = current.Parent;

        return current.Parent switch
        {
            ConditionalAccessExpressionSyntax conditional
                when ReferenceEquals(conditional.Expression, current)
                     && conditional.WhenNotNull is MemberBindingExpressionSyntax binding
                     && string.Equals(binding.Name.Identifier.ValueText, "Stacks", StringComparison.Ordinal)
                => true,
            IsPatternExpressionSyntax isPattern
                when ReferenceEquals(isPattern.Expression, current)
                     && PatternReadsOnlyStacks(isPattern.Pattern)
                => true,
            _ => false,
        };
    }

    private static bool PatternReadsOnlyStacks(PatternSyntax pattern) => pattern switch
    {
        RecursivePatternSyntax { Type: null, PositionalPatternClause: null, PropertyPatternClause: { } prop }
            => prop.Subpatterns.Count > 0 && AllSubpatternsAreStacks(prop.Subpatterns),
        _ => false,
    };

    private static bool AllSubpatternsAreStacks(SeparatedSyntaxList<SubpatternSyntax> subpatterns)
    {
        foreach (var sub in subpatterns)
        {
            if (sub.NameColon is not null
                && string.Equals(sub.NameColon.Name.Identifier.ValueText, "Stacks", StringComparison.Ordinal))
            {
                continue;
            }

            if (sub.ExpressionColon?.Expression is IdentifierNameSyntax ident
                && string.Equals(ident.Identifier.ValueText, "Stacks", StringComparison.Ordinal))
            {
                continue;
            }

            return false;
        }

        return true;
    }

    private static string? ExtractInvokedName(ExpressionSyntax expression) => expression switch
    {
        MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        _ => null,
    };
}
