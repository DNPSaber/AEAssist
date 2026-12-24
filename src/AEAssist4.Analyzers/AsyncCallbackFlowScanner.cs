using System.Collections.Generic;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace AEAssist4.Analyzers;

/// <summary>
/// AEAS0013 子规则 4：后台回调及 <c>ConfigureAwait(false)</c>/<c>ContextFreeTask</c> 续体控制流与跨线程 API 扫描器。
/// </summary>
internal static class AsyncCallbackFlowScanner
{
    private const string ContinuationLabel = "async continuation after ConfigureAwait(false)/ContextFreeTask";

    private enum FlowState
    {
        Framework = 0,
        Background = 1,
        AlwaysExits = 2,
    }

    public static void AnalyzeAsyncCallableContinuation(SyntaxNodeAnalysisContext context, AsyncCallbackSymbols symbols)
    {
        BlockSyntax? block = null;
        ExpressionSyntax? expressionBody = null;
        var isAsync = false;

        switch (context.Node)
        {
            case MethodDeclarationSyntax method:
                isAsync = method.Modifiers.Any(SyntaxKind.AsyncKeyword);
                block = method.Body;
                expressionBody = method.ExpressionBody?.Expression;
                break;

            case LocalFunctionStatementSyntax local:
                isAsync = local.Modifiers.Any(SyntaxKind.AsyncKeyword);
                block = local.Body;
                expressionBody = local.ExpressionBody?.Expression;
                break;

            case AnonymousFunctionExpressionSyntax anonymous:
                isAsync = anonymous.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword);
                block = anonymous.Block;
                expressionBody = anonymous.ExpressionBody;
                // 若已是后台回调入口（如 Task.Run(async () => ...)）的参数（含括号/强转/委托构造包装），由入口调用处统一扫描，避免重复告警。
                if (isAsync && AsyncCallbackRules.IsDirectBackgroundCallbackArgument(anonymous, context.SemanticModel, symbols, context.CancellationToken))
                    return;
                break;
        }

        if (!isAsync || (block is null && expressionBody is null))
            return;

        if (AnalyzerHelpers.IsInsideNameOf(context.Node, context.SemanticModel, context.CancellationToken))
            return;

        if (block is not null)
        {
            ScanBlockForForbiddenApis(
                context,
                block,
                context.SemanticModel,
                symbols,
                initialBackground: false,
                contextLabel: ContinuationLabel);
        }
        else if (expressionBody is not null)
        {
            ScanPostAwaitSubexpressions(
                context,
                expressionBody,
                context.SemanticModel,
                symbols,
                ContinuationLabel);
        }
    }

    public static void AnalyzeBackgroundDelegateArguments(
        SyntaxNodeAnalysisContext context,
        IMethodSymbol method,
        ArgumentListSyntax argumentList,
        AsyncCallbackSymbols symbols,
        string sourceLabel)
    {
        var args = argumentList.Arguments;
        for (var i = 0; i < args.Count; i++)
        {
            var param = AsyncCallbackRules.GetParameterForArgument(method, args, i);
            if (param is null || param.Type.TypeKind != TypeKind.Delegate)
                continue;

            AnalyzeBackgroundCallbackExpression(context, args[i].Expression, symbols, sourceLabel);
        }
    }

    public static void AnalyzeBackgroundCallbackExpression(
        SyntaxNodeAnalysisContext context,
        ExpressionSyntax expression,
        AsyncCallbackSymbols symbols,
        string sourceLabel)
    {
        var expr = AnalyzerHelpers.UnwrapDelegateExpression(expression, context.SemanticModel, context.CancellationToken);
        if (expr is AnonymousFunctionExpressionSyntax anonymous)
        {
            if (anonymous.Block is not null)
            {
                ScanBlockForForbiddenApis(context, anonymous.Block, context.SemanticModel, symbols, initialBackground: true, sourceLabel);
            }
            else if (anonymous.ExpressionBody is not null)
            {
                ScanExpressionOrSubtreeForForbiddenApis(context, anonymous.ExpressionBody, context.SemanticModel, symbols, sourceLabel);
            }

            return;
        }

        if (AsyncCallbackRules.TryResolveLocalMethodBody(expr, context.SemanticModel, context.CancellationToken, out _, out var targetBody, out var targetModel))
        {
            if (targetBody is BlockSyntax targetBlock)
            {
                ScanBlockForForbiddenApis(context, targetBlock, targetModel, symbols, initialBackground: true, sourceLabel);
            }
            else
            {
                ScanExpressionOrSubtreeForForbiddenApis(context, targetBody, targetModel, symbols, sourceLabel);
            }
        }
    }

    private static FlowState ScanBlockForForbiddenApis(
        SyntaxNodeAnalysisContext context,
        BlockSyntax block,
        SemanticModel semanticModel,
        AsyncCallbackSymbols symbols,
        bool initialBackground,
        string contextLabel)
        => ScanStatementsForForbiddenApis(context, block.Statements, semanticModel, symbols, initialBackground, contextLabel);

    private static FlowState ScanStatementsForForbiddenApis(
        SyntaxNodeAnalysisContext context,
        SyntaxList<StatementSyntax> statements,
        SemanticModel semanticModel,
        AsyncCallbackSymbols symbols,
        bool initialBackground,
        string contextLabel)
    {
        var state = initialBackground ? FlowState.Background : FlowState.Framework;
        var ct = context.CancellationToken;

        foreach (var statement in statements)
        {
            if (state == FlowState.AlwaysExits)
                break;

            if (IsUnconditionalSwitchToFrameworkThread(statement, semanticModel, symbols, ct))
            {
                state = FlowState.Framework;
                continue;
            }

            var isBackground = state == FlowState.Background;
            if (isBackground)
            {
                state = ScanStatementAsBackground(context, statement, semanticModel, symbols, contextLabel);
                continue;
            }

            // 非后台状态下，扫描嵌套控制流并仅在可能正常流出且已切换为后台时更新外层状态（早退分支不污染外层）。
            state = ScanStatementAsFramework(context, statement, semanticModel, symbols, contextLabel);
        }

        return state;
    }

    private static FlowState ScanStatementAsFramework(
        SyntaxNodeAnalysisContext context,
        StatementSyntax statement,
        SemanticModel semanticModel,
        AsyncCallbackSymbols symbols,
        string contextLabel)
    {
        var ct = context.CancellationToken;

        switch (statement)
        {
            case ReturnStatementSyntax or ThrowStatementSyntax or BreakStatementSyntax or ContinueStatementSyntax:
                ScanPostAwaitSubexpressions(context, statement, semanticModel, symbols, contextLabel);
                return FlowState.AlwaysExits;

            case BlockSyntax nestedBlock:
                return ScanBlockForForbiddenApis(context, nestedBlock, semanticModel, symbols, initialBackground: false, contextLabel);

            case IfStatementSyntax ifStmt:
            {
                var condTransitions = ScanPostAwaitSubexpressions(context, ifStmt.Condition, semanticModel, symbols, contextLabel);
                var thenState = ScanChildStatement(context, ifStmt.Statement, semanticModel, symbols, condTransitions, contextLabel);
                var elseState = ifStmt.Else is not null
                    ? ScanChildStatement(context, ifStmt.Else.Statement, semanticModel, symbols, condTransitions, contextLabel)
                    : (condTransitions ? FlowState.Background : FlowState.Framework);
                return MergeFlowStates(thenState, elseState);
            }

            case SwitchStatementSyntax switchStmt:
            {
                var exprTransitions = ScanPostAwaitSubexpressions(context, switchStmt.Expression, semanticModel, symbols, contextLabel);
                var hasDefault = false;
                var merged = FlowState.AlwaysExits;
                foreach (var section in switchStmt.Sections)
                {
                    foreach (var label in section.Labels)
                    {
                        if (label is DefaultSwitchLabelSyntax)
                            hasDefault = true;
                    }

                    var sectionState = ScanStatementsForForbiddenApis(
                        context,
                        section.Statements,
                        semanticModel,
                        symbols,
                        initialBackground: exprTransitions,
                        contextLabel);
                    // switch 节末尾的 break 只跳出 switch，对 switch 自身而言属于正常流出。
                    if (sectionState == FlowState.AlwaysExits && EndsWithBreakOnly(section.Statements))
                        sectionState = ContainsContextFreeAwait(section.Statements, semanticModel, symbols, ct) || exprTransitions
                            ? FlowState.Background
                            : FlowState.Framework;

                    merged = MergeFlowStates(merged, sectionState);
                }

                if (!hasDefault)
                    merged = MergeFlowStates(merged, exprTransitions ? FlowState.Background : FlowState.Framework);

                return merged;
            }

            case TryStatementSyntax tryStmt:
            {
                var tryState = ScanBlockForForbiddenApis(context, tryStmt.Block, semanticModel, symbols, initialBackground: false, contextLabel);
                var tryMayBeBackground = tryState == FlowState.Background
                    || ContainsContextFreeAwait(tryStmt.Block, semanticModel, symbols, ct);

                var merged = tryState;
                foreach (var catchClause in tryStmt.Catches)
                {
                    var catchState = ScanBlockForForbiddenApis(
                        context,
                        catchClause.Block,
                        semanticModel,
                        symbols,
                        initialBackground: tryMayBeBackground,
                        contextLabel);
                    merged = MergeFlowStates(merged, catchState);
                }

                if (tryStmt.Finally is not null)
                {
                    var finallyState = ScanBlockForForbiddenApis(
                        context,
                        tryStmt.Finally.Block,
                        semanticModel,
                        symbols,
                        initialBackground: tryMayBeBackground,
                        contextLabel);
                    if (finallyState == FlowState.Background && merged != FlowState.AlwaysExits)
                        merged = FlowState.Background;
                    else if (finallyState == FlowState.Framework && tryStmt.Finally.Block.Statements.Count > 0
                        && EndsWithUnconditionalSwitchToFramework(tryStmt.Finally.Block.Statements, semanticModel, symbols, ct))
                    {
                        merged = FlowState.Framework;
                    }
                }

                return merged;
            }

            case UsingStatementSyntax usingStmt:
            {
                var hdrTransitions = ScanUsingHeaderForPostAwait(context, usingStmt, semanticModel, symbols, contextLabel);
                return ScanChildStatement(context, usingStmt.Statement, semanticModel, symbols, hdrTransitions, contextLabel);
            }

            case LockStatementSyntax lockStmt:
            {
                var hdrTransitions = ScanPostAwaitSubexpressions(context, lockStmt.Expression, semanticModel, symbols, contextLabel);
                return ScanChildStatement(context, lockStmt.Statement, semanticModel, symbols, hdrTransitions, contextLabel);
            }

            case ForEachStatementSyntax forEachStmt:
            {
                var hdrTransitions = ScanPostAwaitSubexpressions(context, forEachStmt.Expression, semanticModel, symbols, contextLabel);
                var bodyState = ScanChildStatement(context, forEachStmt.Statement, semanticModel, symbols, hdrTransitions, contextLabel);
                return bodyState == FlowState.Background ? FlowState.Background : (hdrTransitions ? FlowState.Background : FlowState.Framework);
            }

            case ForStatementSyntax forStmt:
            {
                var hdrTransitions = false;
                if (forStmt.Declaration is not null)
                    hdrTransitions |= ScanPostAwaitSubexpressions(context, forStmt.Declaration, semanticModel, symbols, contextLabel);
                foreach (var init in forStmt.Initializers)
                    hdrTransitions |= ScanPostAwaitSubexpressions(context, init, semanticModel, symbols, contextLabel);
                if (forStmt.Condition is not null)
                    hdrTransitions |= ScanPostAwaitSubexpressions(context, forStmt.Condition, semanticModel, symbols, contextLabel);
                var bodyState = ScanChildStatement(context, forStmt.Statement, semanticModel, symbols, hdrTransitions, contextLabel);
                return bodyState == FlowState.Background ? FlowState.Background : (hdrTransitions ? FlowState.Background : FlowState.Framework);
            }

            case WhileStatementSyntax whileStmt:
            {
                var hdrTransitions = ScanPostAwaitSubexpressions(context, whileStmt.Condition, semanticModel, symbols, contextLabel);
                var bodyState = ScanChildStatement(context, whileStmt.Statement, semanticModel, symbols, hdrTransitions, contextLabel);
                return bodyState == FlowState.Background ? FlowState.Background : (hdrTransitions ? FlowState.Background : FlowState.Framework);
            }

            case DoStatementSyntax doStmt:
            {
                var bodyState = ScanChildStatement(context, doStmt.Statement, semanticModel, symbols, initialBackground: false, contextLabel);
                var condTransitions = ScanPostAwaitSubexpressions(context, doStmt.Condition, semanticModel, symbols, contextLabel);
                return bodyState == FlowState.Background || condTransitions ? FlowState.Background : FlowState.Framework;
            }

            case FixedStatementSyntax fixedStmt:
            {
                var hdrTransitions = ScanPostAwaitSubexpressions(context, fixedStmt.Declaration, semanticModel, symbols, contextLabel);
                return ScanChildStatement(context, fixedStmt.Statement, semanticModel, symbols, hdrTransitions, contextLabel);
            }

            case CheckedStatementSyntax checkedStmt:
                return ScanBlockForForbiddenApis(context, checkedStmt.Block, semanticModel, symbols, initialBackground: false, contextLabel);

            case UnsafeStatementSyntax unsafeStmt:
                return ScanBlockForForbiddenApis(context, unsafeStmt.Block, semanticModel, symbols, initialBackground: false, contextLabel);

            case LabeledStatementSyntax labeledStmt:
                return ScanStatementAsFramework(context, labeledStmt.Statement, semanticModel, symbols, contextLabel);

            default:
            {
                // 同语句内 await 后的子表达式（如 ImGui.Text((await Foo().ConfigureAwait(false)).ToString());）立即按后台检查。
                var transitions = ScanPostAwaitSubexpressions(context, statement, semanticModel, symbols, contextLabel);
                return transitions ? FlowState.Background : FlowState.Framework;
            }
        }
    }

    private static FlowState ScanStatementAsBackground(
        SyntaxNodeAnalysisContext context,
        StatementSyntax statement,
        SemanticModel semanticModel,
        AsyncCallbackSymbols symbols,
        string contextLabel)
    {
        switch (statement)
        {
            case ReturnStatementSyntax or ThrowStatementSyntax or BreakStatementSyntax or ContinueStatementSyntax:
                ScanExpressionOrSubtreeForForbiddenApis(context, statement, semanticModel, symbols, contextLabel);
                return FlowState.AlwaysExits;

            case BlockSyntax block:
                return ScanBlockForForbiddenApis(context, block, semanticModel, symbols, initialBackground: true, contextLabel);

            case IfStatementSyntax ifStmt:
            {
                ScanExpressionOrSubtreeForForbiddenApis(context, ifStmt.Condition, semanticModel, symbols, contextLabel);
                var thenState = ScanStatementAsBackground(context, ifStmt.Statement, semanticModel, symbols, contextLabel);
                var elseState = ifStmt.Else is not null
                    ? ScanStatementAsBackground(context, ifStmt.Else.Statement, semanticModel, symbols, contextLabel)
                    : FlowState.Background;
                return MergeFlowStates(thenState, elseState);
            }

            case SwitchStatementSyntax switchStmt:
            {
                ScanExpressionOrSubtreeForForbiddenApis(context, switchStmt.Expression, semanticModel, symbols, contextLabel);
                foreach (var section in switchStmt.Sections)
                    ScanStatementsForForbiddenApis(context, section.Statements, semanticModel, symbols, initialBackground: true, contextLabel);
                return FlowState.Background;
            }

            case TryStatementSyntax tryStmt:
            {
                ScanBlockForForbiddenApis(context, tryStmt.Block, semanticModel, symbols, initialBackground: true, contextLabel);
                foreach (var catchClause in tryStmt.Catches)
                    ScanBlockForForbiddenApis(context, catchClause.Block, semanticModel, symbols, initialBackground: true, contextLabel);
                if (tryStmt.Finally is not null)
                    ScanBlockForForbiddenApis(context, tryStmt.Finally.Block, semanticModel, symbols, initialBackground: true, contextLabel);
                return FlowState.Background;
            }

            case UsingStatementSyntax usingStmt:
                if (usingStmt.Declaration is not null)
                    ScanExpressionOrSubtreeForForbiddenApis(context, usingStmt.Declaration, semanticModel, symbols, contextLabel);
                if (usingStmt.Expression is not null)
                    ScanExpressionOrSubtreeForForbiddenApis(context, usingStmt.Expression, semanticModel, symbols, contextLabel);
                return ScanStatementAsBackground(context, usingStmt.Statement, semanticModel, symbols, contextLabel);

            case LockStatementSyntax lockStmt:
                ScanExpressionOrSubtreeForForbiddenApis(context, lockStmt.Expression, semanticModel, symbols, contextLabel);
                return ScanStatementAsBackground(context, lockStmt.Statement, semanticModel, symbols, contextLabel);

            case ForEachStatementSyntax forEachStmt:
                ScanExpressionOrSubtreeForForbiddenApis(context, forEachStmt.Expression, semanticModel, symbols, contextLabel);
                ScanStatementAsBackground(context, forEachStmt.Statement, semanticModel, symbols, contextLabel);
                return FlowState.Background;

            case ForStatementSyntax forStmt:
                if (forStmt.Declaration is not null)
                    ScanExpressionOrSubtreeForForbiddenApis(context, forStmt.Declaration, semanticModel, symbols, contextLabel);
                foreach (var init in forStmt.Initializers)
                    ScanExpressionOrSubtreeForForbiddenApis(context, init, semanticModel, symbols, contextLabel);
                if (forStmt.Condition is not null)
                    ScanExpressionOrSubtreeForForbiddenApis(context, forStmt.Condition, semanticModel, symbols, contextLabel);
                ScanStatementAsBackground(context, forStmt.Statement, semanticModel, symbols, contextLabel);
                foreach (var inc in forStmt.Incrementors)
                    ScanExpressionOrSubtreeForForbiddenApis(context, inc, semanticModel, symbols, contextLabel);
                return FlowState.Background;

            case WhileStatementSyntax whileStmt:
                ScanExpressionOrSubtreeForForbiddenApis(context, whileStmt.Condition, semanticModel, symbols, contextLabel);
                ScanStatementAsBackground(context, whileStmt.Statement, semanticModel, symbols, contextLabel);
                return FlowState.Background;

            case DoStatementSyntax doStmt:
                ScanStatementAsBackground(context, doStmt.Statement, semanticModel, symbols, contextLabel);
                ScanExpressionOrSubtreeForForbiddenApis(context, doStmt.Condition, semanticModel, symbols, contextLabel);
                return FlowState.Background;

            case FixedStatementSyntax fixedStmt:
                ScanExpressionOrSubtreeForForbiddenApis(context, fixedStmt.Declaration, semanticModel, symbols, contextLabel);
                return ScanStatementAsBackground(context, fixedStmt.Statement, semanticModel, symbols, contextLabel);

            case CheckedStatementSyntax checkedStmt:
                return ScanBlockForForbiddenApis(context, checkedStmt.Block, semanticModel, symbols, initialBackground: true, contextLabel);

            case UnsafeStatementSyntax unsafeStmt:
                return ScanBlockForForbiddenApis(context, unsafeStmt.Block, semanticModel, symbols, initialBackground: true, contextLabel);

            case LabeledStatementSyntax labeledStmt:
                return ScanStatementAsBackground(context, labeledStmt.Statement, semanticModel, symbols, contextLabel);

            default:
                ScanExpressionOrSubtreeForForbiddenApis(context, statement, semanticModel, symbols, contextLabel);
                return FlowState.Background;
        }
    }

    private static FlowState ScanChildStatement(
        SyntaxNodeAnalysisContext context,
        StatementSyntax statement,
        SemanticModel semanticModel,
        AsyncCallbackSymbols symbols,
        bool initialBackground,
        string contextLabel)
        => initialBackground
            ? ScanStatementAsBackground(context, statement, semanticModel, symbols, contextLabel)
            : ScanStatementAsFramework(context, statement, semanticModel, symbols, contextLabel);

    private static FlowState MergeFlowStates(FlowState a, FlowState b)
    {
        if (a == FlowState.AlwaysExits)
            return b;
        if (b == FlowState.AlwaysExits)
            return a;
        return a == FlowState.Background || b == FlowState.Background
            ? FlowState.Background
            : FlowState.Framework;
    }

    private static bool EndsWithBreakOnly(SyntaxList<StatementSyntax> statements)
    {
        for (var i = statements.Count - 1; i >= 0; i--)
        {
            if (statements[i] is EmptyStatementSyntax)
                continue;
            return statements[i] is BreakStatementSyntax;
        }

        return false;
    }

    private static bool EndsWithUnconditionalSwitchToFramework(
        SyntaxList<StatementSyntax> statements,
        SemanticModel semanticModel,
        AsyncCallbackSymbols symbols,
        CancellationToken ct)
    {
        var switched = false;
        foreach (var stmt in statements)
        {
            if (IsUnconditionalSwitchToFrameworkThread(stmt, semanticModel, symbols, ct))
                switched = true;
            else if (ContainsContextFreeAwait(stmt, semanticModel, symbols, ct))
                switched = false;
        }

        return switched;
    }

    private static bool ScanUsingHeaderForPostAwait(
        SyntaxNodeAnalysisContext context,
        UsingStatementSyntax usingStmt,
        SemanticModel semanticModel,
        AsyncCallbackSymbols symbols,
        string contextLabel)
    {
        var transitions = false;
        if (usingStmt.Declaration is not null)
            transitions |= ScanPostAwaitSubexpressions(context, usingStmt.Declaration, semanticModel, symbols, contextLabel);
        if (usingStmt.Expression is not null)
            transitions |= ScanPostAwaitSubexpressions(context, usingStmt.Expression, semanticModel, symbols, contextLabel);
        return transitions;
    }

    // 检查单条语句或表达式体内首个 context-free await 之后的同表达式续体（如 ImGui.Text((await Foo().ConfigureAwait(false)).ToString())）。
    private static bool ScanPostAwaitSubexpressions(
        SyntaxNodeAnalysisContext context,
        SyntaxNode root,
        SemanticModel semanticModel,
        AsyncCallbackSymbols symbols,
        string contextLabel)
    {
        var ct = context.CancellationToken;
        AwaitExpressionSyntax? firstAwait = FindFirstContextFreeAwait(root, semanticModel, symbols, ct);
        if (firstAwait is null)
            return false;

        // 仅检查依赖 await 结果的外层节点或位于该 await 之后执行的兄弟节点（跳过 await 自身的被等待子表达式）。
        ScanAncestorsAndFollowing(context, root, firstAwait, semanticModel, symbols, contextLabel);
        return true;
    }

    private static void ScanAncestorsAndFollowing(
        SyntaxNodeAnalysisContext context,
        SyntaxNode root,
        AwaitExpressionSyntax firstAwait,
        SemanticModel semanticModel,
        AsyncCallbackSymbols symbols,
        string contextLabel)
    {
        var ct = context.CancellationToken;
        var awaitEnd = firstAwait.Span.End;

        SyntaxNode child = firstAwait;
        for (var current = firstAwait.Parent; current is not null; current = current.Parent)
        {
            if (current is InvocationExpressionSyntax inv)
            {
                if (semanticModel.GetSymbolInfo(inv, ct).Symbol is IMethodSymbol invMethod)
                {
                    var target = invMethod.ReducedFrom ?? invMethod;
                    if (IsExemptFrameworkDispatch(target, symbols) || IsBackgroundEntryMethod(target, symbols))
                    {
                        if (ReferenceEquals(current, root))
                            return;
                        child = current;
                        continue;
                    }

                    if (symbols.TryDescribeForbiddenApi(target, out var apiName))
                    {
                        context.ReportDiagnostic(Diagnostic.Create(
                            AsyncCallbackSafetyAnalyzer.Rule,
                            inv.GetLocation(),
                            $"Forbidden cross-thread call to {apiName} inside {contextLabel}; dispatch via FrameworkDispatcher.Post or IFramework.RunOnFrameworkThread (AEAS0013)."));
                    }
                }
            }
            else if (current is MemberAccessExpressionSyntax access
                && !(access.Parent is InvocationExpressionSyntax parentInv && parentInv.Expression == access)
                && !AnalyzerHelpers.IsInsideNameOf(access, semanticModel, ct))
            {
                var symbol = semanticModel.GetSymbolInfo(access, ct).Symbol;
                if (symbol is not null && symbols.TryDescribeForbiddenApi(symbol, out var apiName))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        AsyncCallbackSafetyAnalyzer.Rule,
                        access.GetLocation(),
                        $"Forbidden cross-thread access to {apiName} inside {contextLabel}; dispatch via FrameworkDispatcher.Post or IFramework.RunOnFrameworkThread (AEAS0013)."));
                }
            }
            else if (current is BaseObjectCreationExpressionSyntax creation
                && !AnalyzerHelpers.IsInsideNameOf(creation, semanticModel, ct))
            {
                var createdType = semanticModel.GetTypeInfo(creation, ct).Type;
                if (createdType is not null
                    && !(createdType is INamedTypeSymbol named && (symbols.IsThread(named) || symbols.IsSystemThreadingTimer(named)))
                    && symbols.TryDescribeForbiddenType(createdType, out var typeName))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        AsyncCallbackSafetyAnalyzer.Rule,
                        creation.GetLocation(),
                        $"Forbidden cross-thread construction of {typeName} inside {contextLabel}; dispatch via FrameworkDispatcher.Post or IFramework.RunOnFrameworkThread (AEAS0013)."));
                }
            }

            foreach (var sibling in current.ChildNodes())
            {
                if (!ReferenceEquals(sibling, child) && sibling.SpanStart >= awaitEnd)
                    ScanExpressionOrSubtreeForForbiddenApis(context, sibling, semanticModel, symbols, contextLabel);
            }

            if (ReferenceEquals(current, root))
                return;

            child = current;
        }
    }

    private static void ScanExpressionOrSubtreeForForbiddenApis(
        SyntaxNodeAnalysisContext context,
        SyntaxNode root,
        SemanticModel semanticModel,
        AsyncCallbackSymbols symbols,
        string contextLabel)
    {
        var ct = context.CancellationToken;
        var stack = new Stack<SyntaxNode>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            var current = stack.Pop();

            // 跳过嵌套闭包与局部函数定义体（仅当其被传入后台入口或同步调用时独立分析），避免误报如 Task.Run(() => { void Draw() => ImGui.Text("x"); dispatcher.Post(Draw); })。
            if (!ReferenceEquals(current, root)
                && current is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax)
            {
                continue;
            }

            // 豁免：IFramework.RunOnFrameworkThread / RunOnTick / FrameworkDispatcher.Post 的委托实参运行在框架线程；但非委托实参仍在后台线程急切求值，继续扫描。
            if (current is InvocationExpressionSyntax inv)
            {
                if (semanticModel.GetSymbolInfo(inv, ct).Symbol is IMethodSymbol invMethod)
                {
                    var target = invMethod.ReducedFrom ?? invMethod;
                    if (IsExemptFrameworkDispatch(target, symbols) || IsBackgroundEntryMethod(target, symbols))
                    {
                        stack.Push(inv.Expression);
                        PushNonDelegateArguments(stack, invMethod, inv.ArgumentList, semanticModel, ct);
                        continue;
                    }

                    if (symbols.TryDescribeForbiddenApi(target, out var apiName))
                    {
                        context.ReportDiagnostic(Diagnostic.Create(
                            AsyncCallbackSafetyAnalyzer.Rule,
                            inv.GetLocation(),
                            $"Forbidden cross-thread call to {apiName} inside {contextLabel}; dispatch via FrameworkDispatcher.Post or IFramework.RunOnFrameworkThread (AEAS0013)."));
                    }
                }
            }
            else if (current is MemberAccessExpressionSyntax access
                && !(access.Parent is InvocationExpressionSyntax parentInv && parentInv.Expression == access)
                && !AnalyzerHelpers.IsInsideNameOf(access, semanticModel, ct))
            {
                var symbol = semanticModel.GetSymbolInfo(access, ct).Symbol;
                if (symbol is not null && symbols.TryDescribeForbiddenApi(symbol, out var apiName))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        AsyncCallbackSafetyAnalyzer.Rule,
                        access.GetLocation(),
                        $"Forbidden cross-thread access to {apiName} inside {contextLabel}; dispatch via FrameworkDispatcher.Post or IFramework.RunOnFrameworkThread (AEAS0013)."));
                }
            }
            else if (current is MemberBindingExpressionSyntax binding
                && !(binding.Parent is InvocationExpressionSyntax bindingParentInv && bindingParentInv.Expression == binding))
            {
                var symbol = semanticModel.GetSymbolInfo(binding, ct).Symbol;
                if (symbol is not null && symbols.TryDescribeForbiddenApi(symbol, out var apiName))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        AsyncCallbackSafetyAnalyzer.Rule,
                        binding.GetLocation(),
                        $"Forbidden cross-thread access to {apiName} inside {contextLabel}; dispatch via FrameworkDispatcher.Post or IFramework.RunOnFrameworkThread (AEAS0013)."));
                }
            }
            else if (current is BaseObjectCreationExpressionSyntax creation
                && !AnalyzerHelpers.IsInsideNameOf(creation, semanticModel, ct))
            {
                var createdType = semanticModel.GetTypeInfo(creation, ct).Type;
                if (createdType is INamedTypeSymbol namedCreated
                    && (symbols.IsThread(namedCreated) || symbols.IsSystemThreadingTimer(namedCreated)))
                {
                    // 嵌套 Thread/Timer 回调由 AnalyzeObjectCreation 独立扫描；仍扫描非委托实参。
                    if (creation.ArgumentList is not null
                        && semanticModel.GetSymbolInfo(creation, ct).Symbol is IMethodSymbol ctor)
                    {
                        PushNonDelegateArguments(stack, ctor, creation.ArgumentList, semanticModel, ct);
                    }

                    continue;
                }

                if (createdType is not null && symbols.TryDescribeForbiddenType(createdType, out var typeName))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        AsyncCallbackSafetyAnalyzer.Rule,
                        creation.GetLocation(),
                        $"Forbidden cross-thread construction of {typeName} inside {contextLabel}; dispatch via FrameworkDispatcher.Post or IFramework.RunOnFrameworkThread (AEAS0013)."));
                }
            }

            foreach (var child in current.ChildNodes())
                stack.Push(child);
        }
    }

    private static void PushNonDelegateArguments(
        Stack<SyntaxNode> stack,
        IMethodSymbol method,
        ArgumentListSyntax argumentList,
        SemanticModel semanticModel,
        CancellationToken ct)
    {
        var args = argumentList.Arguments;
        for (var i = 0; i < args.Count; i++)
        {
            var param = AsyncCallbackRules.GetParameterForArgument(method, args, i);
            // 委托参数若是直接 Lambda 或方法组，延迟执行；若是工厂调用（如 BuildAction(memApi.Read())），其本身会急切执行并必须扫描。
            if (param is not null && param.Type.TypeKind == TypeKind.Delegate)
            {
                var expr = AnalyzerHelpers.UnwrapDelegateExpression(args[i].Expression, semanticModel, ct);
                if (expr is AnonymousFunctionExpressionSyntax)
                    continue;
                if (expr is SimpleNameSyntax or MemberAccessExpressionSyntax
                    && semanticModel.GetSymbolInfo(expr, ct).Symbol is IMethodSymbol)
                {
                    continue;
                }
            }

            stack.Push(args[i].Expression);
        }
    }

    private static bool IsExemptFrameworkDispatch(IMethodSymbol method, AsyncCallbackSymbols symbols)
    {
        var owner = method.ContainingType;
        if (owner is null)
            return false;

        if (method.Name is "RunOnFrameworkThread" or "RunOnTick" && symbols.IsIFramework(owner))
            return true;

        if (method.Name == "Post" && symbols.IsFrameworkDispatcher(owner))
            return true;

        return false;
    }

    private static bool IsBackgroundEntryMethod(IMethodSymbol method, AsyncCallbackSymbols symbols)
    {
        var owner = method.ContainingType;
        if (owner is null)
            return false;

        return (method.Name == "Run" && symbols.IsTask(owner))
            || (method.Name == "ContinueWith" && symbols.IsTaskOrTaskOfT(owner))
            || (method.Name == "StartNew" && symbols.IsTaskFactory(owner))
            || (method.Name is "QueueUserWorkItem" or "UnsafeQueueUserWorkItem" && symbols.IsThreadPool(owner));
    }

    private static bool IsUnconditionalSwitchToFrameworkThread(
        StatementSyntax statement,
        SemanticModel semanticModel,
        AsyncCallbackSymbols symbols,
        CancellationToken ct)
    {
        if (statement is not ExpressionStatementSyntax { Expression: AwaitExpressionSyntax { Expression: InvocationExpressionSyntax inv } })
            return false;

        if (semanticModel.GetSymbolInfo(inv, ct).Symbol is not IMethodSymbol method)
            return false;

        var target = method.ReducedFrom ?? method;
        return target.Name == "SwitchToFrameworkThread"
            && target.ContainingType is not null
            && symbols.IsFrameworkDispatcher(target.ContainingType);
    }

    private static bool ContainsContextFreeAwait(
        SyntaxList<StatementSyntax> statements,
        SemanticModel semanticModel,
        AsyncCallbackSymbols symbols,
        CancellationToken ct)
    {
        foreach (var stmt in statements)
        {
            if (FindFirstContextFreeAwait(stmt, semanticModel, symbols, ct) is not null)
                return true;
        }

        return false;
    }

    private static bool ContainsContextFreeAwait(
        SyntaxNode node,
        SemanticModel semanticModel,
        AsyncCallbackSymbols symbols,
        CancellationToken ct)
        => FindFirstContextFreeAwait(node, semanticModel, symbols, ct) is not null;

    // 递归查找（避免每条语句分配 Stack<SyntaxNode>），不穿透嵌套 Lambda / 局部函数。
    private static AwaitExpressionSyntax? FindFirstContextFreeAwait(
        SyntaxNode node,
        SemanticModel semanticModel,
        AsyncCallbackSymbols symbols,
        CancellationToken ct)
    {
        if (node is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax)
            return null;

        if (node is AwaitExpressionSyntax awaitExpr)
        {
            var awaited = AnalyzerHelpers.UnwrapExpression(awaitExpr.Expression);
            if (IsConfigureAwaitFalse(awaited, semanticModel, ct))
                return awaitExpr;

            var type = semanticModel.GetTypeInfo(awaited, ct).Type;
            if (type is INamedTypeSymbol named && symbols.IsContextFreeTask(named))
                return awaitExpr;
        }

        foreach (var child in node.ChildNodes())
        {
            var found = FindFirstContextFreeAwait(child, semanticModel, symbols, ct);
            if (found is not null)
                return found;
        }

        return null;
    }

    private static bool IsConfigureAwaitFalse(ExpressionSyntax expression, SemanticModel semanticModel, CancellationToken ct)
    {
        if (expression is not InvocationExpressionSyntax inv)
            return false;

        if (AnalyzerHelpers.ExtractInvokedName(inv.Expression) != "ConfigureAwait")
            return false;

        if (inv.ArgumentList.Arguments.Count != 1)
            return false;

        var constant = semanticModel.GetConstantValue(inv.ArgumentList.Arguments[0].Expression, ct);
        return constant.HasValue && constant.Value is false;
    }
}
