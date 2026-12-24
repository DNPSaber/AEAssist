using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace AEAssist4.Analyzers;

/// <summary>
/// AEAS0015：禁止 ACR 生产代码直接使用仅返回首条记录的 <c>FrameQuery.Status</c> 判断存在性、来源或剩余时间；
/// 请改用 <c>StatusQuery.HasActiveStatus</c> / <c>StatusQuery.RemainingMs</c> / <c>StatusQuery.TryGetActive</c> / <c>StatusQuery.OwnedStacks</c>
/// 或 <c>FrameQuery.HasOwnedPlayerStatus</c> / <c>FrameQuery.OwnedStatusRemaining</c>。
/// （豁免 <c>StatusQuery</c>、ACR 命名空间内的 <c>*DebugPanel</c> 与仅读取 <c>.Stacks</c> 的表达式。）
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NoFirstSlotStatusQueryAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "AEAS0015";

    private const string FrameQueryTypeFqn = "AEAssist4.CombatRoutine.Contracts.FrameQuery";
    private const string StatusQueryTypeFqn = "AEAssist4.ACR.Common.StatusQuery";
    private const string PriorityDebugPanelBaseFqn = "AEAssist4.ACR.Common.Ui.PriorityDebugPanelBase";
    private const string CombatRoutinePackageFqn = "AEAssist4.CombatRoutine.Contracts.ICombatRoutinePackageHost";
    private const string AcrCommonAssemblyName = "AEAssist4.ACR.Common";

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
        var compilation = context.Compilation;
        if (!IsAcrCompilation(compilation))
            return;

        var frameQueryType = compilation.GetTypeByMetadataName(FrameQueryTypeFqn);
        if (frameQueryType is null)
            return;

        var statusQueryType = compilation.GetTypeByMetadataName(StatusQueryTypeFqn);
        var debugPanelBaseType = compilation.GetTypeByMetadataName(PriorityDebugPanelBaseFqn);

        context.RegisterSyntaxNodeAction(
            ctx => AnalyzeInvocation(ctx, frameQueryType, statusQueryType, debugPanelBaseType),
            SyntaxKind.InvocationExpression);
        context.RegisterSyntaxNodeAction(
            ctx => AnalyzeMethodGroup(ctx, frameQueryType, statusQueryType, debugPanelBaseType),
            SyntaxKind.SimpleMemberAccessExpression,
            SyntaxKind.IdentifierName);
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

        if (IsStacksOnlyRead(node))
            return;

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

    /// <summary>豁免仅提取 <c>.Stacks</c> 属性的调用（如 <c>?.Stacks</c>、<c>.Value.Stacks</c>、<c>.GetValueOrDefault().Stacks</c> 或 <c>is [StatusSnapshot] { Stacks: ... }</c>）。</summary>
    private static bool IsStacksOnlyRead(InvocationExpressionSyntax invocation)
    {
        SyntaxNode current = invocation;
        while (current.Parent is ParenthesizedExpressionSyntax
               || (current.Parent is PostfixUnaryExpressionSyntax post
                   && post.IsKind(SyntaxKind.SuppressNullableWarningExpression)
                   && post.Operand == current))
        {
            current = current.Parent;
        }

        if (current.Parent is MemberAccessExpressionSyntax ma
            && ma.Expression == current
            && string.Equals(ma.Name.Identifier.ValueText, "Stacks", StringComparison.Ordinal))
        {
            return true;
        }

        if (current.Parent is MemberAccessExpressionSyntax valueMa
            && valueMa.Expression == current
            && string.Equals(valueMa.Name.Identifier.ValueText, "Value", StringComparison.Ordinal)
            && valueMa.Parent is MemberAccessExpressionSyntax valueStacksMa
            && valueStacksMa.Expression == valueMa
            && string.Equals(valueStacksMa.Name.Identifier.ValueText, "Stacks", StringComparison.Ordinal))
        {
            return true;
        }

        if (current.Parent is MemberAccessExpressionSyntax getValMa
            && getValMa.Expression == current
            && string.Equals(getValMa.Name.Identifier.ValueText, "GetValueOrDefault", StringComparison.Ordinal)
            && getValMa.Parent is InvocationExpressionSyntax getValInv
            && getValInv.Expression == getValMa
            && getValInv.Parent is MemberAccessExpressionSyntax stacksMa
            && stacksMa.Expression == getValInv
            && string.Equals(stacksMa.Name.Identifier.ValueText, "Stacks", StringComparison.Ordinal))
        {
            return true;
        }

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
        RecursivePatternSyntax { PositionalPatternClause: null, PropertyPatternClause: { } prop } rec
            when rec.Type is null || IsStatusSnapshotTypeSyntax(rec.Type)
            => prop.Subpatterns.Count > 0 && AllSubpatternsAreStacks(prop.Subpatterns),
        _ => false,
    };

    private static bool IsStatusSnapshotTypeSyntax(TypeSyntax typeSyntax) => typeSyntax switch
    {
        IdentifierNameSyntax id => string.Equals(id.Identifier.ValueText, "StatusSnapshot", StringComparison.Ordinal),
        QualifiedNameSyntax q => string.Equals(q.Right.Identifier.ValueText, "StatusSnapshot", StringComparison.Ordinal),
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
}
