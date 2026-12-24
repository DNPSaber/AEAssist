using System.Collections.Generic;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace AEAssist4.Analyzers;

/// <summary>
/// AEAS0013 子规则 2（<c>ContinueWith</c>）、子规则 5（丢弃回调须含无条件 broad <c>try/catch</c>）及通用实参/丢弃/本地方法体解析辅助。
/// </summary>
internal static class AsyncCallbackRules
{
    // ── 子规则 2：Task.ContinueWith / Task<T>.ContinueWith ──

    public static void AnalyzeContinueWith(
        SyntaxNodeAnalysisContext context,
        InvocationExpressionSyntax invocation,
        IMethodSymbol method,
        AsyncCallbackSymbols symbols)
    {
        var ct = context.CancellationToken;
        var args = invocation.ArgumentList.Arguments;

        // 2a：必须显式传递非 ambient 的 TaskScheduler 参数
        ArgumentSyntax? schedulerArg = null;
        for (var i = 0; i < args.Count; i++)
        {
            var param = GetParameterForArgument(method, args, i);
            if (param is not null && symbols.IsTaskScheduler(param.Type))
            {
                schedulerArg = args[i];
                break;
            }
        }

        if (schedulerArg is null)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                AsyncCallbackSafetyAnalyzer.Rule,
                invocation.GetLocation(),
                "Task.ContinueWith must explicitly pass a TaskScheduler (such as TaskScheduler.Default) (AEAS0013)."));
        }
        else if (IsAmbientTaskScheduler(schedulerArg.Expression, context.SemanticModel, symbols, ct))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                AsyncCallbackSafetyAnalyzer.Rule,
                invocation.GetLocation(),
                "Task.ContinueWith must not use TaskScheduler.Current or TaskScheduler.FromCurrentSynchronizationContext(); pass TaskScheduler.Default explicitly (AEAS0013)."));
        }

        // 2b：丢弃结果时必须真正观察 antecedent Task 的异常（.Exception / .Wait() / .Result / .GetAwaiter().GetResult()）。
        // 注意：仅读取 .IsFaulted、.Status 或裸 .GetAwaiter() 不会在 CLR 中标记异常已观察。
        if (!IsResultDiscarded(invocation, context.SemanticModel, ct))
            return;

        var delegateArg = FindFirstDelegateArgument(method, args);
        if (delegateArg is null || !ContinuationObservesAntecedent(delegateArg.Expression, context.SemanticModel, ct))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                AsyncCallbackSafetyAnalyzer.Rule,
                invocation.GetLocation(),
                "Discarded Task.ContinueWith continuation must observe the antecedent Task exception via .Exception, .GetAwaiter().GetResult(), .Wait(), or .Result (AEAS0013)."));
        }
    }

    private static bool IsAmbientTaskScheduler(
        ExpressionSyntax expression,
        SemanticModel semanticModel,
        AsyncCallbackSymbols symbols,
        CancellationToken ct)
    {
        var expr = AnalyzerHelpers.UnwrapExpression(expression);
        if (expr is InvocationExpressionSyntax inv
            && semanticModel.GetSymbolInfo(inv, ct).Symbol is IMethodSymbol method
            && method.Name == "FromCurrentSynchronizationContext"
            && method.ContainingType is not null
            && symbols.IsTaskScheduler(method.ContainingType))
        {
            return true;
        }

        var symbol = semanticModel.GetSymbolInfo(expr, ct).Symbol;
        return symbol is IPropertySymbol prop
            && prop.Name == "Current"
            && prop.ContainingType is not null
            && symbols.IsTaskScheduler(prop.ContainingType);
    }

    private static bool ContinuationObservesAntecedent(
        ExpressionSyntax expression,
        SemanticModel semanticModel,
        CancellationToken ct)
    {
        var expr = AnalyzerHelpers.UnwrapDelegateExpression(expression, semanticModel, ct);
        if (expr is AnonymousFunctionExpressionSyntax anonymous)
        {
            if (semanticModel.GetSymbolInfo(anonymous, ct).Symbol is not IMethodSymbol lambdaSymbol
                || lambdaSymbol.Parameters.Length == 0)
            {
                return false;
            }

            var param = lambdaSymbol.Parameters[0];
            return !param.IsDiscard && BodyObservesTaskParameter(anonymous.Body, param, semanticModel, ct);
        }

        if (TryResolveLocalMethodBody(expr, semanticModel, ct, out var targetMethod, out var targetBody, out var targetModel))
        {
            if (targetMethod.Parameters.Length == 0)
                return false;
            var param = targetMethod.Parameters[0];
            return !param.IsDiscard && BodyObservesTaskParameter(targetBody, param, targetModel, ct);
        }

        return false;
    }

    private static bool BodyObservesTaskParameter(
        SyntaxNode body,
        IParameterSymbol antecedentParam,
        SemanticModel semanticModel,
        CancellationToken ct)
    {
        var cmp = SymbolEqualityComparer.Default;
        var stack = new Stack<SyntaxNode>();
        stack.Push(body);

        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (!ReferenceEquals(current, body)
                && current is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax)
            {
                // 跳过嵌套闭包/局部函数，避免未同步执行的延迟检查被误算为已观察异常。
                continue;
            }

            if (current is MemberAccessExpressionSyntax memberAccess
                && cmp.Equals(semanticModel.GetSymbolInfo(AnalyzerHelpers.UnwrapExpression(memberAccess.Expression), ct).Symbol, antecedentParam))
            {
                if (IsObservingMemberAccess(memberAccess))
                    return true;
            }
            else if (current is ConditionalAccessExpressionSyntax conditional
                && cmp.Equals(semanticModel.GetSymbolInfo(AnalyzerHelpers.UnwrapExpression(conditional.Expression), ct).Symbol, antecedentParam)
                && ConditionalObservesTaskException(conditional.WhenNotNull))
            {
                return true;
            }

            foreach (var child in current.ChildNodes())
                stack.Push(child);
        }

        return false;
    }

    private static bool IsObservingMemberAccess(MemberAccessExpressionSyntax memberAccess)
    {
        var name = memberAccess.Name.Identifier.ValueText;
        if (name is "Exception" or "Result")
            return true;

        if (name == "Wait" && memberAccess.Parent is InvocationExpressionSyntax waitInv && waitInv.Expression == memberAccess)
            return true;

        // 仅接受链式 .GetAwaiter().GetResult()，不接受裸 .GetAwaiter()。
        if (name == "GetAwaiter"
            && memberAccess.Parent is InvocationExpressionSyntax awaiterInv
            && awaiterInv.Expression == memberAccess
            && awaiterInv.Parent is MemberAccessExpressionSyntax getResultMa
            && getResultMa.Expression == awaiterInv
            && getResultMa.Name.Identifier.ValueText == "GetResult"
            && getResultMa.Parent is InvocationExpressionSyntax getResultInv
            && getResultInv.Expression == getResultMa)
        {
            return true;
        }

        return false;
    }

    private static bool ConditionalObservesTaskException(ExpressionSyntax whenNotNull)
    {
        if (whenNotNull is MemberBindingExpressionSyntax direct)
            return direct.Name.Identifier.ValueText is "Exception" or "Result";

        if (whenNotNull is InvocationExpressionSyntax { Expression: MemberBindingExpressionSyntax invBinding } inv)
        {
            if (invBinding.Name.Identifier.ValueText == "Wait")
                return true;

            if (invBinding.Name.Identifier.ValueText == "GetAwaiter"
                && inv.Parent is MemberAccessExpressionSyntax getResultMa
                && getResultMa.Expression == inv
                && getResultMa.Name.Identifier.ValueText == "GetResult"
                && getResultMa.Parent is InvocationExpressionSyntax getResultInv
                && getResultInv.Expression == getResultMa)
            {
                return true;
            }
        }

        if (whenNotNull is MemberAccessExpressionSyntax access)
        {
            if (access.Name.Identifier.ValueText == "GetResult"
                && access.Expression is InvocationExpressionSyntax { Expression: MemberBindingExpressionSyntax mb }
                && mb.Name.Identifier.ValueText == "GetAwaiter"
                && access.Parent is InvocationExpressionSyntax)
            {
                return true;
            }

            return ConditionalObservesTaskException(access.Expression);
        }

        if (whenNotNull is InvocationExpressionSyntax nestedInv)
            return ConditionalObservesTaskException(nestedInv.Expression);

        return false;
    }

    // ── 子规则 5：丢弃结果的 Task.Run / RunOnFrameworkThread / RunOnTick 须含 broad try/catch ──

    public static void AnalyzeDiscardedCallbackTryCatch(
        SyntaxNodeAnalysisContext context,
        InvocationExpressionSyntax invocation,
        IMethodSymbol method,
        AsyncCallbackSymbols symbols)
    {
        var delegateArg = FindFirstDelegateArgument(method, invocation.ArgumentList.Arguments);
        if (delegateArg is null)
            return;

        var ct = context.CancellationToken;
        var expr = AnalyzerHelpers.UnwrapDelegateExpression(delegateArg.Expression, context.SemanticModel, ct);

        if (expr is AnonymousFunctionExpressionSyntax anonymous)
        {
            if (anonymous.Block is null || !BlockHasBroadTryCatch(anonymous.Block, context.SemanticModel, symbols, ct))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    AsyncCallbackSafetyAnalyzer.Rule,
                    invocation.GetLocation(),
                    $"Discarded {AnalyzerHelpers.ExtractInvokedName(invocation.Expression) ?? "callback"} delegate must wrap its body in an unconditional broad try/catch (without unconditional bare rethrow) (AEAS0013)."));
            }

            return;
        }

        if (TryResolveLocalMethodBody(expr, context.SemanticModel, ct, out _, out var targetBody, out var targetModel)
            && targetBody is BlockSyntax targetBlock
            && BlockHasBroadTryCatch(targetBlock, targetModel, symbols, ct))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            AsyncCallbackSafetyAnalyzer.Rule,
            invocation.GetLocation(),
            $"Discarded {AnalyzerHelpers.ExtractInvokedName(invocation.Expression) ?? "callback"} method group must provably wrap its body in an unconditional broad try/catch (without unconditional bare rethrow) (AEAS0013)."));
    }

    private static bool BlockHasBroadTryCatch(
        BlockSyntax block,
        SemanticModel semanticModel,
        AsyncCallbackSymbols symbols,
        CancellationToken ct)
    {
        var statements = block.Statements;
        var idx = 0;

        // 允许前置简单早退 guard（如 if (_disposed) return;）
        while (idx < statements.Count && IsSimpleEarlyReturnGuard(statements[idx]))
            idx++;

        if (idx >= statements.Count || statements[idx] is not TryStatementSyntax tryStmt)
            return false;

        // try/catch 后不应残留未受保护的语句（空语句除外）
        for (var j = idx + 1; j < statements.Count; j++)
        {
            if (statements[j] is not EmptyStatementSyntax)
                return false;
        }

        foreach (var catchClause in tryStmt.Catches)
        {
            if (catchClause.Filter is not null)
                continue;

            var isBroad = catchClause.Declaration is null
                || (semanticModel.GetTypeInfo(catchClause.Declaration.Type, ct).Type is INamedTypeSymbol named
                    && symbols.IsSystemException(named));
            if (!isBroad)
                continue;

            // 拒绝无条件裸 `throw;`，因为异常仍会逃逸为未观察异常或崩溃框架线程。
            if (catchClause.Block is not null && !BlockAlwaysExecutesBareThrow(catchClause.Block))
                return true;
        }

        return false;
    }

    private static bool BlockAlwaysExecutesBareThrow(BlockSyntax block)
    {
        foreach (var stmt in block.Statements)
        {
            if (stmt is ThrowStatementSyntax { Expression: null })
                return true;
            if (stmt is BlockSyntax nested && BlockAlwaysExecutesBareThrow(nested))
                return true;
            if (stmt is ReturnStatementSyntax or ThrowStatementSyntax)
                return false;
        }

        return false;
    }

    private static bool IsSimpleEarlyReturnGuard(StatementSyntax statement)
    {
        if (statement is not IfStatementSyntax { Else: null } ifStmt)
            return false;

        if (ifStmt.Statement is ReturnStatementSyntax)
            return true;

        return ifStmt.Statement is BlockSyntax { Statements.Count: 1 } block
            && block.Statements[0] is ReturnStatementSyntax;
    }

    // ── 通用辅助方法 ──

    public static bool IsDirectBackgroundCallbackArgument(
        AnonymousFunctionExpressionSyntax anonymous,
        SemanticModel semanticModel,
        AsyncCallbackSymbols symbols,
        CancellationToken ct)
    {
        SyntaxNode current = anonymous;
        while (current.Parent is ParenthesizedExpressionSyntax
               || current.Parent is CastExpressionSyntax
               || (current.Parent is ArgumentSyntax arg
                   && arg.Parent is ArgumentListSyntax { Arguments.Count: 1 } argList
                   && argList.Parent is ObjectCreationExpressionSyntax creation
                   && semanticModel.GetTypeInfo(creation, ct).Type is { TypeKind: TypeKind.Delegate }))
        {
            current = current.Parent is ArgumentSyntax { Parent: ArgumentListSyntax { Parent: ObjectCreationExpressionSyntax c } }
                ? c
                : current.Parent;
        }

        if (current.Parent is ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax inv } })
        {
            if (semanticModel.GetSymbolInfo(inv, ct).Symbol is IMethodSymbol method)
            {
                var target = method.ReducedFrom ?? method;
                if (target.ContainingType is { } owner
                    && ((target.Name == "Run" && symbols.IsTask(owner))
                        || (target.Name == "ContinueWith" && symbols.IsTaskOrTaskOfT(owner))
                        || (target.Name == "StartNew" && symbols.IsTaskFactory(owner))
                        || (target.Name is "QueueUserWorkItem" or "UnsafeQueueUserWorkItem" && symbols.IsThreadPool(owner))))
                {
                    return true;
                }
            }
        }

        if (current.Parent is ArgumentSyntax { Parent: ArgumentListSyntax { Parent: BaseObjectCreationExpressionSyntax objCreation } })
        {
            if (semanticModel.GetTypeInfo(objCreation, ct).Type is INamedTypeSymbol createdType
                && (symbols.IsThread(createdType) || symbols.IsSystemThreadingTimer(createdType)))
            {
                return true;
            }
        }

        if (current.Parent is AssignmentExpressionSyntax assign
            && assign.IsKind(SyntaxKind.AddAssignmentExpression)
            && assign.Right == current
            && semanticModel.GetSymbolInfo(assign.Left, ct).Symbol is IEventSymbol ev
            && ev.ContainingType is { } evOwner)
        {
            return (ev.Name == "Elapsed" && symbols.IsSystemTimersTimer(evOwner))
                || (AsyncCallbackSafetyAnalyzer.FileSystemWatcherEvents.Contains(ev.Name) && symbols.IsFileSystemWatcher(evOwner));
        }

        return false;
    }

    public static bool IsResultDiscarded(InvocationExpressionSyntax invocation, SemanticModel semanticModel, CancellationToken ct)
    {
        SyntaxNode current = invocation;
        while (current.Parent is ParenthesizedExpressionSyntax or ConditionalAccessExpressionSyntax)
            current = current.Parent;

        if (current.Parent is ExpressionStatementSyntax)
            return true;

        // void 返回的表达式体方法/局部函数/Lambda 会静默丢弃调用返回值。
        if (current.Parent is ArrowExpressionClauseSyntax arrow)
        {
            var arrowSymbol = arrow.Parent switch
            {
                MethodDeclarationSyntax m => semanticModel.GetDeclaredSymbol(m, ct),
                LocalFunctionStatementSyntax lf => semanticModel.GetDeclaredSymbol(lf, ct) as IMethodSymbol,
                _ => null,
            };
            if (arrowSymbol is { ReturnsVoid: true })
                return true;
        }

        if (current.Parent is AnonymousFunctionExpressionSyntax anon
            && anon.ExpressionBody == current
            && semanticModel.GetSymbolInfo(anon, ct).Symbol is IMethodSymbol { ReturnsVoid: true })
        {
            return true;
        }

        if (current.Parent is AssignmentExpressionSyntax assign
            && assign.IsKind(SyntaxKind.SimpleAssignmentExpression)
            && assign.Right == current)
        {
            return IsDiscardTarget(assign.Left, semanticModel, ct);
        }

        // 元组解构丢弃，例如 (a, _) = (1, Task.Run(() => Do()));
        if (current.Parent is ArgumentSyntax tupleArg
            && tupleArg.Parent is TupleExpressionSyntax rightTuple
            && rightTuple.Parent is AssignmentExpressionSyntax tupleAssign
            && tupleAssign.IsKind(SyntaxKind.SimpleAssignmentExpression)
            && tupleAssign.Right == rightTuple)
        {
            var argIndex = rightTuple.Arguments.IndexOf(tupleArg);
            if (argIndex >= 0)
            {
                if (tupleAssign.Left is TupleExpressionSyntax leftTuple
                    && argIndex < leftTuple.Arguments.Count
                    && IsDiscardTarget(leftTuple.Arguments[argIndex].Expression, semanticModel, ct))
                {
                    return true;
                }

                if (tupleAssign.Left is DeclarationExpressionSyntax { Designation: ParenthesizedVariableDesignationSyntax parenDes }
                    && argIndex < parenDes.Variables.Count
                    && parenDes.Variables[argIndex] is DiscardDesignationSyntax)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsDiscardTarget(ExpressionSyntax expr, SemanticModel semanticModel, CancellationToken ct)
    {
        if (expr is DeclarationExpressionSyntax { Designation: DiscardDesignationSyntax })
            return true;

        return semanticModel.GetSymbolInfo(expr, ct).Symbol is IDiscardSymbol;
    }

    public static ArgumentSyntax? FindFirstDelegateArgument(IMethodSymbol method, SeparatedSyntaxList<ArgumentSyntax> args)
    {
        for (var i = 0; i < args.Count; i++)
        {
            var param = GetParameterForArgument(method, args, i);
            if (param is not null && param.Type.TypeKind == TypeKind.Delegate)
                return args[i];
        }

        return null;
    }

    public static IParameterSymbol? GetParameterForArgument(
        IMethodSymbol method,
        SeparatedSyntaxList<ArgumentSyntax> args,
        int argIndex)
    {
        var arg = args[argIndex];
        if (arg.NameColon is not null)
        {
            var name = arg.NameColon.Name.Identifier.ValueText;
            foreach (var p in method.Parameters)
            {
                if (p.Name == name)
                    return p;
            }

            return null;
        }

        return argIndex < method.Parameters.Length ? method.Parameters[argIndex] : null;
    }

    public static bool TryResolveLocalMethodBody(
        ExpressionSyntax expression,
        SemanticModel semanticModel,
        CancellationToken ct,
        out IMethodSymbol method,
        out SyntaxNode body,
        out SemanticModel bodyModel)
    {
        method = null!;
        body = null!;
        bodyModel = null!;

        if (semanticModel.GetSymbolInfo(expression, ct).Symbol is not IMethodSymbol resolved)
            return false;

        var decl = resolved.DeclaringSyntaxReferences;
        if (decl.Length == 0)
            return false;

        var syntax = decl[0].GetSyntax(ct);
        SyntaxNode? resolvedBody = syntax switch
        {
            MethodDeclarationSyntax m => (SyntaxNode?)m.Body ?? m.ExpressionBody?.Expression,
            LocalFunctionStatementSyntax lf => (SyntaxNode?)lf.Body ?? lf.ExpressionBody?.Expression,
            _ => null,
        };

        if (resolvedBody is null)
            return false;

        var tree = syntax.SyntaxTree;
        if (ReferenceEquals(tree, semanticModel.SyntaxTree))
        {
            bodyModel = semanticModel;
        }
        else if (semanticModel.Compilation.ContainsSyntaxTree(tree))
        {
            bodyModel = semanticModel.Compilation.GetSemanticModel(tree);
        }
        else
        {
            return false;
        }

        method = resolved;
        body = resolvedBody;
        return true;
    }
}
