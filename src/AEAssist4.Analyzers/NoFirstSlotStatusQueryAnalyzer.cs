using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace AEAssist4.Analyzers;

/// <summary>
/// AEAS0015：禁止 ACR 生产代码直接使用仅返回首条记录的 <c>FrameQuery.Status</c>（含 <c>.Stacks</c>），
/// 并禁止直接用 <c>StatusSnapshot.RemainingMs == 0</c> / <c>&gt;= 0</c> 判定有效性；
/// 请改用 <c>StatusQuery.HasActiveStatus</c> / <c>StatusQuery.RemainingMs</c> / <c>StatusQuery.TryGetActive</c> / <c>StatusQuery.OwnedStacks</c>
/// 或 <c>FrameQuery.IsStatusActive</c> / <c>FrameQuery.HasOwnedPlayerStatus</c> / <c>FrameQuery.OwnedStatusRemaining</c>。
/// （豁免 <c>StatusQuery</c> 与 ACR 命名空间内的 <c>*DebugPanel</c>。）
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NoFirstSlotStatusQueryAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "AEAS0015";

    private const string FrameQueryTypeFqn = "AEAssist4.CombatRoutine.Contracts.FrameQuery";
    private const string StatusSnapshotTypeFqn = "AEAssist4.CombatRoutine.Contracts.StatusSnapshot";
    private const string StatusQueryTypeFqn = "AEAssist4.ACR.Common.StatusQuery";
    private const string PriorityDebugPanelBaseFqn = "AEAssist4.ACR.Common.Ui.PriorityDebugPanelBase";
    private const string CombatRoutinePackageFqn = "AEAssist4.CombatRoutine.Contracts.ICombatRoutinePackageHost";
    private const string AcrCommonAssemblyName = "AEAssist4.ACR.Common";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        title: "禁止在 ACR 决策代码中使用首条匹配的 FrameQuery.Status 或直接比较 StatusSnapshot.RemainingMs 与 0",
        messageFormat: "不得直接调用 FrameQuery.Status（含 .Stacks）或直接将 StatusSnapshot.RemainingMs 与 0 比较（同键多来源/过期条目会遮蔽或误判常驻状态）；请改用 StatusQuery 或 FrameQuery.IsStatusActive/HasOwnedPlayerStatus/OwnedStatusRemaining",
        category: "Correctness",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "FrameQuery.Status 仅返回首个匹配槽位，同键多条并存（如双同职 HoT/减伤或过期旧条目）时会导致状态遮蔽；直接用 StatusSnapshot.RemainingMs == 0 或 >= 0 会混淆常驻状态与过期 0ms 状态。");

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
        var compilation = context.Compilation;
        if (!IsAcrCompilation(compilation))
            return;

        var frameQueryType = compilation.GetTypeByMetadataName(FrameQueryTypeFqn);
        if (frameQueryType is null)
            return;

        var statusSnapshotType = compilation.GetTypeByMetadataName(StatusSnapshotTypeFqn);
        var statusQueryType = compilation.GetTypeByMetadataName(StatusQueryTypeFqn);
        var debugPanelBaseType = compilation.GetTypeByMetadataName(PriorityDebugPanelBaseFqn);

        context.RegisterSyntaxNodeAction(
            ctx => AnalyzeInvocation(ctx, frameQueryType, statusQueryType, debugPanelBaseType),
            SyntaxKind.InvocationExpression);
        context.RegisterSyntaxNodeAction(
            ctx => AnalyzeMethodGroup(ctx, frameQueryType, statusQueryType, debugPanelBaseType),
            SyntaxKind.SimpleMemberAccessExpression,
            SyntaxKind.IdentifierName);
        if (statusSnapshotType is not null)
        {
            context.RegisterSyntaxNodeAction(
                ctx => AnalyzeBinaryComparison(ctx, statusSnapshotType, statusQueryType, debugPanelBaseType),
                SyntaxKind.EqualsExpression,
                SyntaxKind.GreaterThanOrEqualExpression,
                SyntaxKind.LessThanOrEqualExpression);
            context.RegisterSyntaxNodeAction(
                ctx => AnalyzeSubpatternComparison(ctx, statusSnapshotType, statusQueryType, debugPanelBaseType),
                SyntaxKind.Subpattern);
            context.RegisterSyntaxNodeAction(
                ctx => AnalyzeIsPatternComparison(ctx, statusSnapshotType, statusQueryType, debugPanelBaseType),
                SyntaxKind.IsPatternExpression);
        }
    }

    private static bool IsAcrCompilation(Compilation compilation)
    {
        var assemblyName = compilation.AssemblyName ?? string.Empty;
        if (AnalyzerHelpers.IsAcrAssemblyName(assemblyName))
        {
            return true;
        }

        // 宿主与核心库（AEAssist4*）不适用 ACR 规则；外部自定义命名 ACR 包按引用 ACR.Common 或实现 ICombatRoutinePackage 识别。
        if (assemblyName.StartsWith("AEAssist4", StringComparison.Ordinal))
            return false;

        foreach (var reference in compilation.ReferencedAssemblyNames)
        {
            if (string.Equals(reference.Name, AcrCommonAssemblyName, StringComparison.Ordinal))
                return true;
        }

        var packageInterface = compilation.GetTypeByMetadataName(CombatRoutinePackageFqn);
        return packageInterface is not null && AssemblyImplementsInterface(compilation.Assembly, packageInterface);
    }

    private static bool AssemblyImplementsInterface(IAssemblySymbol assembly, INamedTypeSymbol targetInterface)
    {
        var cmp = SymbolEqualityComparer.Default;
        var stack = new System.Collections.Generic.Stack<INamespaceSymbol>();
        stack.Push(assembly.GlobalNamespace);
        while (stack.Count > 0)
        {
            var ns = stack.Pop();
            foreach (var type in ns.GetTypeMembers())
            {
                if (type.TypeKind == TypeKind.Class && !type.IsAbstract)
                {
                    foreach (var iface in type.AllInterfaces)
                    {
                        if (cmp.Equals(iface, targetInterface))
                            return true;
                    }
                }
            }

            foreach (var childNs in ns.GetNamespaceMembers())
                stack.Push(childNs);
        }

        return false;
    }

    private static void AnalyzeInvocation(
        SyntaxNodeAnalysisContext context,
        INamedTypeSymbol frameQueryType,
        INamedTypeSymbol? statusQueryType,
        INamedTypeSymbol? debugPanelBaseType)
    {
        var node = (InvocationExpressionSyntax)context.Node;
        var invokedName = AnalyzerHelpers.ExtractInvokedName(node.Expression);
        if (!string.Equals(invokedName, "Status", StringComparison.Ordinal))
            return;

        if (IsExemptType(context.ContainingSymbol?.ContainingType, statusQueryType, debugPanelBaseType))
            return;

        var info = context.SemanticModel.GetSymbolInfo(node, context.CancellationToken);
        if ((info.Symbol ?? info.CandidateSymbols.FirstOrDefault()) is not IMethodSymbol method)
            return;

        if (!SymbolEqualityComparer.Default.Equals(method.ContainingType, frameQueryType)
            || !string.Equals(method.Name, "Status", StringComparison.Ordinal))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Rule, node.GetLocation()));
    }

    private static void AnalyzeMethodGroup(
        SyntaxNodeAnalysisContext context,
        INamedTypeSymbol frameQueryType,
        INamedTypeSymbol? statusQueryType,
        INamedTypeSymbol? debugPanelBaseType)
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
            IdentifierNameSyntax ident => ident.Identifier.ValueText,
            _ => null,
        };
        if (!string.Equals(name, "Status", StringComparison.Ordinal))
            return;

        if (IsExemptType(context.ContainingSymbol?.ContainingType, statusQueryType, debugPanelBaseType))
            return;

        if (AnalyzerHelpers.IsInsideCref(node)
            || AnalyzerHelpers.IsInsideNameOf(node, context.SemanticModel, context.CancellationToken))
            return;

        var info = context.SemanticModel.GetSymbolInfo(node, context.CancellationToken);
        if ((info.Symbol ?? info.CandidateSymbols.FirstOrDefault()) is not IMethodSymbol method)
            return;

        if (!SymbolEqualityComparer.Default.Equals(method.ContainingType, frameQueryType)
            || !string.Equals(method.Name, "Status", StringComparison.Ordinal))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Rule, node.GetLocation()));
    }

    private static bool IsExemptType(
        INamedTypeSymbol? type,
        INamedTypeSymbol? statusQueryType,
        INamedTypeSymbol? debugPanelBaseType)
    {
        var cmp = SymbolEqualityComparer.Default;
        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (statusQueryType is not null && cmp.Equals(current, statusQueryType))
                return true;

            if (debugPanelBaseType is not null)
            {
                for (var baseType = current.BaseType; baseType is not null; baseType = baseType.BaseType)
                {
                    if (cmp.Equals(baseType, debugPanelBaseType))
                        return true;
                }
            }

            if (current.Name.EndsWith("DebugPanel", StringComparison.Ordinal)
                && (AnalyzerHelpers.IsNamespaceOrChild(current.ContainingNamespace, "AEAssist", "ACR")
                    || AnalyzerHelpers.IsNamespaceOrChild(current.ContainingNamespace, "AEAssist4", "ACR")))
            {
                return true;
            }
        }

        return false;
    }

    private static void AnalyzeBinaryComparison(
        SyntaxNodeAnalysisContext context,
        INamedTypeSymbol statusSnapshotType,
        INamedTypeSymbol? statusQueryType,
        INamedTypeSymbol? debugPanelBaseType)
    {
        var binary = (BinaryExpressionSyntax)context.Node;
        var kind = binary.Kind();
        var matchLeft = kind is SyntaxKind.EqualsExpression or SyntaxKind.GreaterThanOrEqualExpression;
        var matchRight = kind is SyntaxKind.EqualsExpression or SyntaxKind.LessThanOrEqualExpression;
        var hit = (matchLeft && IsZeroLiteral(binary.Right) && IsStatusSnapshotRemainingMs(binary.Left, statusSnapshotType, context.SemanticModel, context.CancellationToken))
            || (matchRight && IsZeroLiteral(binary.Left) && IsStatusSnapshotRemainingMs(binary.Right, statusSnapshotType, context.SemanticModel, context.CancellationToken));
        if (!hit)
            return;

        if (IsExemptType(context.ContainingSymbol?.ContainingType, statusQueryType, debugPanelBaseType))
            return;

        context.ReportDiagnostic(Diagnostic.Create(Rule, binary.GetLocation()));
    }

    private static void AnalyzeSubpatternComparison(
        SyntaxNodeAnalysisContext context,
        INamedTypeSymbol statusSnapshotType,
        INamedTypeSymbol? statusQueryType,
        INamedTypeSymbol? debugPanelBaseType)
    {
        var subpattern = (SubpatternSyntax)context.Node;
        var nameNode = subpattern.ExpressionColon?.Expression as IdentifierNameSyntax
            ?? subpattern.NameColon?.Name;
        if (nameNode is null || !string.Equals(nameNode.Identifier.ValueText, "RemainingMs", StringComparison.Ordinal))
            return;

        if (!PatternComparesWithZeroOrNonNegative(subpattern.Pattern))
            return;

        var info = context.SemanticModel.GetSymbolInfo(nameNode, context.CancellationToken);
        if ((info.Symbol ?? info.CandidateSymbols.FirstOrDefault()) is not IPropertySymbol prop
            || !SymbolEqualityComparer.Default.Equals(prop.ContainingType, statusSnapshotType)
            || !string.Equals(prop.Name, "RemainingMs", StringComparison.Ordinal))
        {
            return;
        }

        if (IsExemptType(context.ContainingSymbol?.ContainingType, statusQueryType, debugPanelBaseType))
            return;

        context.ReportDiagnostic(Diagnostic.Create(Rule, subpattern.GetLocation()));
    }

    private static void AnalyzeIsPatternComparison(
        SyntaxNodeAnalysisContext context,
        INamedTypeSymbol statusSnapshotType,
        INamedTypeSymbol? statusQueryType,
        INamedTypeSymbol? debugPanelBaseType)
    {
        var isPattern = (IsPatternExpressionSyntax)context.Node;
        if (!PatternComparesWithZeroOrNonNegative(isPattern.Pattern))
            return;

        if (!IsStatusSnapshotRemainingMs(isPattern.Expression, statusSnapshotType, context.SemanticModel, context.CancellationToken))
            return;

        if (IsExemptType(context.ContainingSymbol?.ContainingType, statusQueryType, debugPanelBaseType))
            return;

        context.ReportDiagnostic(Diagnostic.Create(Rule, isPattern.GetLocation()));
    }

    private static bool IsStatusSnapshotRemainingMs(
        ExpressionSyntax expr,
        INamedTypeSymbol statusSnapshotType,
        SemanticModel semanticModel,
        System.Threading.CancellationToken cancellationToken)
    {
        while (expr is ParenthesizedExpressionSyntax paren)
            expr = paren.Expression;

        var target = expr switch
        {
            MemberAccessExpressionSyntax ma when string.Equals(ma.Name.Identifier.ValueText, "RemainingMs", StringComparison.Ordinal) => (SyntaxNode)ma,
            ConditionalAccessExpressionSyntax ca when ca.WhenNotNull is MemberBindingExpressionSyntax mb && string.Equals(mb.Name.Identifier.ValueText, "RemainingMs", StringComparison.Ordinal) => mb,
            _ => null,
        };
        if (target is null)
            return false;

        var info = semanticModel.GetSymbolInfo(target, cancellationToken);
        return (info.Symbol ?? info.CandidateSymbols.FirstOrDefault()) is IPropertySymbol prop
            && SymbolEqualityComparer.Default.Equals(prop.ContainingType, statusSnapshotType)
            && string.Equals(prop.Name, "RemainingMs", StringComparison.Ordinal);
    }

    private static bool IsZeroLiteral(ExpressionSyntax expr)
    {
        while (expr is ParenthesizedExpressionSyntax paren)
            expr = paren.Expression;
        return expr is LiteralExpressionSyntax lit
            && lit.IsKind(SyntaxKind.NumericLiteralExpression)
            && lit.Token.Value switch
            {
                0 or 0L or 0u or 0UL or 0f or 0d => true,
                _ => false,
            };
    }

    private static bool PatternComparesWithZeroOrNonNegative(PatternSyntax pattern) => pattern switch
    {
        ConstantPatternSyntax cp => IsZeroLiteral(cp.Expression),
        RelationalPatternSyntax rp when rp.OperatorToken.IsKind(SyntaxKind.GreaterThanEqualsToken) => IsZeroLiteral(rp.Expression),
        BinaryPatternSyntax bp => PatternComparesWithZeroOrNonNegative(bp.Left) || PatternComparesWithZeroOrNonNegative(bp.Right),
        ParenthesizedPatternSyntax pp => PatternComparesWithZeroOrNonNegative(pp.Pattern),
        _ => false,
    };
}
