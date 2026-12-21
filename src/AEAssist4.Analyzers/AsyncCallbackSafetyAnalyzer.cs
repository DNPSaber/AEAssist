using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace AEAssist4.Analyzers;

/// <summary>
/// AEAS0013：异步回调与后台线程安全检查（独立 ID，不会被 AEAS0010/AEAS0011 豁免静默）：
/// 1. 禁止隐式 <c>async void</c> Lambda 或匿名方法；
/// 2. <c>Task.ContinueWith</c> 必须显式指定非 ambient <c>TaskScheduler</c>，且丢弃结果时必须观察 antecedent 异常；
/// 3. 生产代码禁止 <c>new Progress&lt;T&gt;(...)</c>（改用 <c>SyncProgress&lt;T&gt;</c> 或显式派发）；
/// 4. 后台回调及 <c>ConfigureAwait(false)</c>/<c>ContextFreeTask</c> 续体中禁止跨线程调用 UI、Dalamud 服务、MemApi、ClientStructs 与配置保存；
/// 5. 丢弃结果的 <c>Task.Run</c>/<c>RunOnFrameworkThread</c>/<c>RunOnTick</c> 必须含覆盖主体的无条件 broad <c>try/catch</c>。
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class AsyncCallbackSafetyAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "AEAS0013";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        title: "Unsafe async callback or background thread usage",
        messageFormat: "{0}",
        category: "Threading",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Prevents implicit async void lambdas, unsafe Task.ContinueWith, Progress<T> context capture, cross-thread UI/Dalamud/MemApi/Save calls, and unguarded discarded Task.Run/RunOnFrameworkThread/RunOnTick callbacks.");

    private static readonly ImmutableHashSet<string> FileSystemWatcherEvents = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "Created",
        "Changed",
        "Deleted",
        "Renamed",
        "Error");

    private static readonly ImmutableHashSet<string> ObservedTaskMembers = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "IsFaulted",
        "Exception",
        "Status",
        "GetAwaiter");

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

        context.RegisterSyntaxNodeAction(
            AnalyzeAsyncAnonymousFunction,
            SyntaxKind.ParenthesizedLambdaExpression,
            SyntaxKind.SimpleLambdaExpression,
            SyntaxKind.AnonymousMethodExpression);

        context.RegisterSyntaxNodeAction(
            ctx => AnalyzeInvocation(ctx, symbols),
            SyntaxKind.InvocationExpression);

        context.RegisterSyntaxNodeAction(
            ctx => AnalyzeObjectCreation(ctx, symbols),
            SyntaxKind.ObjectCreationExpression,
            SyntaxKind.ImplicitObjectCreationExpression);

        context.RegisterSyntaxNodeAction(
            ctx => AnalyzeEventSubscription(ctx, symbols),
            SyntaxKind.AddAssignmentExpression);

        context.RegisterSyntaxNodeAction(
            ctx => AnalyzeAsyncCallableContinuation(ctx, symbols),
            SyntaxKind.MethodDeclaration,
            SyntaxKind.LocalFunctionStatement,
            SyntaxKind.ParenthesizedLambdaExpression,
            SyntaxKind.SimpleLambdaExpression,
            SyntaxKind.AnonymousMethodExpression);
    }

    // ── 子规则 1：隐式 async void Lambda / 匿名方法 ──

    private static void AnalyzeAsyncAnonymousFunction(SyntaxNodeAnalysisContext context)
    {
        var node = (AnonymousFunctionExpressionSyntax)context.Node;
        if (!node.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword))
            return;

        if (AnalyzerHelpers.IsInsideNameOf(node, context.SemanticModel, context.CancellationToken))
            return;

        if (context.SemanticModel.GetSymbolInfo(node, context.CancellationToken).Symbol is IMethodSymbol { ReturnsVoid: true })
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rule,
                node.GetLocation(),
                "Implicit async void lambda or anonymous method is forbidden; bind to Func<Task>/Func<ContextFreeTask> instead (AEAS0013)."));
        }
    }

    // ── 子规则 2、4（调用入口）、5 ──

    private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context, WellKnownSymbols symbols)
    {
        var node = (InvocationExpressionSyntax)context.Node;
        var invokedName = ExtractInvokedName(node.Expression);
        if (invokedName is null)
            return;

        if (invokedName is not ("ContinueWith" or "Run" or "StartNew" or "QueueUserWorkItem" or "UnsafeQueueUserWorkItem" or "RunOnFrameworkThread" or "RunOnTick"))
            return;

        if (AnalyzerHelpers.IsInsideNameOf(node, context.SemanticModel, context.CancellationToken))
            return;

        if (context.SemanticModel.GetSymbolInfo(node, context.CancellationToken).Symbol is not IMethodSymbol method)
            return;

        var target = method.ReducedFrom ?? method;
        var owner = target.ContainingType;
        if (owner is null)
            return;

        // 子规则 2：Task.ContinueWith / Task<T>.ContinueWith
        if (target.Name == "ContinueWith" && symbols.IsTaskOrTaskOfT(owner))
        {
            AnalyzeContinueWith(context, node, method, symbols);
            AnalyzeBackgroundDelegateArguments(context, node, method, symbols, "Task.ContinueWith");
            return;
        }

        // 子规则 5：丢弃结果的 Task.Run / RunOnFrameworkThread / RunOnTick 必须包含 broad try/catch
        var isTaskRun = target.Name == "Run" && symbols.IsTask(owner);
        var isRunOnFramework = target.Name is "RunOnFrameworkThread" or "RunOnTick" && symbols.IsIFramework(owner);
        if (isTaskRun || isRunOnFramework)
        {
            if (IsResultDiscarded(node, context.SemanticModel, context.CancellationToken))
                AnalyzeDiscardedCallbackTryCatch(context, node, method, symbols);

            if (isTaskRun)
                AnalyzeBackgroundDelegateArguments(context, node, method, symbols, "Task.Run");

            return;
        }

        // 子规则 4：Task.Factory.StartNew / ThreadPool.QueueUserWorkItem / UnsafeQueueUserWorkItem
        if (target.Name == "StartNew" && symbols.IsTaskFactory(owner))
        {
            AnalyzeBackgroundDelegateArguments(context, node, method, symbols, "TaskFactory.StartNew");
            return;
        }

        if (target.Name is "QueueUserWorkItem" or "UnsafeQueueUserWorkItem" && symbols.IsThreadPool(owner))
        {
            AnalyzeBackgroundDelegateArguments(context, node, method, symbols, $"ThreadPool.{target.Name}");
        }
    }

    private static void AnalyzeContinueWith(
        SyntaxNodeAnalysisContext context,
        InvocationExpressionSyntax invocation,
        IMethodSymbol method,
        WellKnownSymbols symbols)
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
                Rule,
                invocation.GetLocation(),
                "Task.ContinueWith must explicitly pass a TaskScheduler (such as TaskScheduler.Default) (AEAS0013)."));
        }
        else if (IsAmbientTaskScheduler(schedulerArg.Expression, context.SemanticModel, symbols, ct))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rule,
                invocation.GetLocation(),
                "Task.ContinueWith must not use TaskScheduler.Current or TaskScheduler.FromCurrentSynchronizationContext(); pass TaskScheduler.Default explicitly (AEAS0013)."));
        }

        // 2b：丢弃结果时必须观察 antecedent Task 参数的异常或状态
        if (!IsResultDiscarded(invocation, context.SemanticModel, ct))
            return;

        var delegateArg = FindFirstDelegateArgument(method, args);
        if (delegateArg is null || !ContinuationObservesAntecedent(delegateArg.Expression, context.SemanticModel, ct))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rule,
                invocation.GetLocation(),
                "Discarded Task.ContinueWith continuation must inspect the antecedent Task via .IsFaulted, .Exception, .Status, or .GetAwaiter() (AEAS0013)."));
        }
    }

    private static bool IsAmbientTaskScheduler(
        ExpressionSyntax expression,
        SemanticModel semanticModel,
        WellKnownSymbols symbols,
        CancellationToken ct)
    {
        var expr = UnwrapExpression(expression);
        if (expr is InvocationExpressionSyntax inv
            && semanticModel.GetSymbolInfo(inv, ct).Symbol is IMethodSymbol method
            && method.Name == "FromCurrentSynchronizationContext"
            && method.ContainingType is not null
            && symbols.IsTaskScheduler(method.ContainingType))
        {
            return true;
        }

        var symbol = semanticModel.GetSymbolInfo(expr, ct).Symbol;
        if (symbol is IPropertySymbol prop
            && prop.Name == "Current"
            && prop.ContainingType is not null
            && symbols.IsTaskScheduler(prop.ContainingType))
        {
            return true;
        }

        return false;
    }

    private static bool ContinuationObservesAntecedent(
        ExpressionSyntax expression,
        SemanticModel semanticModel,
        CancellationToken ct)
    {
        var expr = UnwrapExpression(expression);
        if (expr is AnonymousFunctionExpressionSyntax anonymous)
        {
            if (semanticModel.GetSymbolInfo(anonymous, ct).Symbol is not IMethodSymbol lambdaSymbol)
                return false;
            if (lambdaSymbol.Parameters.Length == 0)
                return false;

            var param = lambdaSymbol.Parameters[0];
            if (param.IsDiscard)
                return false;

            return BodyObservesTaskParameter(anonymous.Body, param, semanticModel, ct);
        }

        if (TryResolveLocalMethodBody(expr, semanticModel, ct, out var targetMethod, out var targetBody, out var targetModel))
        {
            if (targetMethod.Parameters.Length == 0)
                return false;
            var param = targetMethod.Parameters[0];
            if (param.IsDiscard)
                return false;

            return BodyObservesTaskParameter(targetBody, param, targetModel, ct);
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
                && ObservedTaskMembers.Contains(memberAccess.Name.Identifier.ValueText)
                && cmp.Equals(semanticModel.GetSymbolInfo(UnwrapExpression(memberAccess.Expression), ct).Symbol, antecedentParam))
            {
                if (memberAccess.Name.Identifier.ValueText != "GetAwaiter"
                    || memberAccess.Parent is InvocationExpressionSyntax)
                {
                    return true;
                }
            }
            else if (current is ConditionalAccessExpressionSyntax conditional
                && cmp.Equals(semanticModel.GetSymbolInfo(UnwrapExpression(conditional.Expression), ct).Symbol, antecedentParam)
                && ConditionalObservesTaskMember(conditional.WhenNotNull))
            {
                return true;
            }

            foreach (var child in current.ChildNodes())
                stack.Push(child);
        }

        return false;
    }

    private static bool ConditionalObservesTaskMember(ExpressionSyntax whenNotNull)
    {
        if (whenNotNull is MemberBindingExpressionSyntax direct
            && ObservedTaskMembers.Contains(direct.Name.Identifier.ValueText))
        {
            return direct.Name.Identifier.ValueText != "GetAwaiter"
                || direct.Parent is InvocationExpressionSyntax;
        }

        if (whenNotNull is InvocationExpressionSyntax { Expression: MemberBindingExpressionSyntax invBinding }
            && ObservedTaskMembers.Contains(invBinding.Name.Identifier.ValueText))
        {
            return true;
        }

        if (whenNotNull is MemberAccessExpressionSyntax access)
            return ConditionalObservesTaskMember(access.Expression);

        if (whenNotNull is InvocationExpressionSyntax nestedInv)
            return ConditionalObservesTaskMember(nestedInv.Expression);

        return false;
    }

    // ── 子规则 3：禁用 new Progress<T>(...)；子规则 4：new Thread / new Timer ──

    private static void AnalyzeObjectCreation(SyntaxNodeAnalysisContext context, WellKnownSymbols symbols)
    {
        var node = (BaseObjectCreationExpressionSyntax)context.Node;
        if (AnalyzerHelpers.IsInsideNameOf(node, context.SemanticModel, context.CancellationToken))
            return;

        if (context.SemanticModel.GetTypeInfo(node, context.CancellationToken).Type is not INamedTypeSymbol createdType)
            return;

        if (symbols.IsSystemProgressOfT(createdType))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rule,
                node.GetLocation(),
                "Avoid new Progress<T>(...) in production code because it captures SynchronizationContext; use SyncProgress<T> or FrameworkDispatcher.Post instead (AEAS0013)."));
            return;
        }

        if ((symbols.IsThread(createdType) || symbols.IsSystemThreadingTimer(createdType))
            && node.ArgumentList is not null
            && context.SemanticModel.GetSymbolInfo(node, context.CancellationToken).Symbol is IMethodSymbol ctor)
        {
            var sourceLabel = symbols.IsThread(createdType) ? "new Thread" : "new System.Threading.Timer";
            AnalyzeBackgroundDelegateArguments(context, ctor, node.ArgumentList, symbols, sourceLabel);
        }
    }

    // ── 子规则 4：事件订阅（System.Timers.Timer.Elapsed、FileSystemWatcher 事件） ──

    private static void AnalyzeEventSubscription(SyntaxNodeAnalysisContext context, WellKnownSymbols symbols)
    {
        var node = (AssignmentExpressionSyntax)context.Node;
        if (AnalyzerHelpers.IsInsideNameOf(node, context.SemanticModel, context.CancellationToken))
            return;

        if (context.SemanticModel.GetSymbolInfo(node.Left, context.CancellationToken).Symbol is not IEventSymbol ev
            || ev.ContainingType is null)
        {
            return;
        }

        var isTimersElapsed = ev.Name == "Elapsed" && symbols.IsSystemTimersTimer(ev.ContainingType);
        var isWatcherEvent = FileSystemWatcherEvents.Contains(ev.Name) && symbols.IsFileSystemWatcher(ev.ContainingType);
        if (!isTimersElapsed && !isWatcherEvent)
            return;

        var label = isTimersElapsed ? "System.Timers.Timer.Elapsed" : $"FileSystemWatcher.{ev.Name}";
        AnalyzeBackgroundCallbackExpression(context, node.Right, symbols, label);
    }

    // ── 子规则 4：async 方法 / 局部函数 / 匿名函数中 ConfigureAwait(false) / ContextFreeTask 之后的语句 ──

    private static void AnalyzeAsyncCallableContinuation(SyntaxNodeAnalysisContext context, WellKnownSymbols symbols)
    {
        BlockSyntax? block = null;
        var isAsync = false;

        switch (context.Node)
        {
            case MethodDeclarationSyntax method:
                isAsync = method.Modifiers.Any(SyntaxKind.AsyncKeyword);
                block = method.Body;
                break;

            case LocalFunctionStatementSyntax local:
                isAsync = local.Modifiers.Any(SyntaxKind.AsyncKeyword);
                block = local.Body;
                break;

            case AnonymousFunctionExpressionSyntax anonymous:
                isAsync = anonymous.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword);
                block = anonymous.Block;
                // 若已是后台回调入口（如 Task.Run(async () => ...)）的直接参数，由入口调用处统一扫描，避免重复告警。
                if (isAsync && IsDirectBackgroundCallbackArgument(anonymous, context.SemanticModel, symbols, context.CancellationToken))
                    return;
                break;
        }

        if (!isAsync || block is null)
            return;

        if (AnalyzerHelpers.IsInsideNameOf(context.Node, context.SemanticModel, context.CancellationToken))
            return;

        ScanBlockForForbiddenApis(
            context,
            block,
            context.SemanticModel,
            symbols,
            initialBackground: false,
            contextLabel: "async continuation after ConfigureAwait(false)/ContextFreeTask");
    }

    private static bool IsDirectBackgroundCallbackArgument(
        AnonymousFunctionExpressionSyntax anonymous,
        SemanticModel semanticModel,
        WellKnownSymbols symbols,
        CancellationToken ct)
    {
        if (anonymous.Parent is ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax inv } })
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

        if (anonymous.Parent is ArgumentSyntax { Parent: ArgumentListSyntax { Parent: BaseObjectCreationExpressionSyntax creation } })
        {
            if (semanticModel.GetTypeInfo(creation, ct).Type is INamedTypeSymbol createdType
                && (symbols.IsThread(createdType) || symbols.IsSystemThreadingTimer(createdType)))
            {
                return true;
            }
        }

        if (anonymous.Parent is AssignmentExpressionSyntax assign
            && assign.IsKind(SyntaxKind.AddAssignmentExpression)
            && assign.Right == anonymous
            && semanticModel.GetSymbolInfo(assign.Left, ct).Symbol is IEventSymbol ev
            && ev.ContainingType is { } evOwner)
        {
            return (ev.Name == "Elapsed" && symbols.IsSystemTimersTimer(evOwner))
                || (FileSystemWatcherEvents.Contains(ev.Name) && symbols.IsFileSystemWatcher(evOwner));
        }

        return false;
    }

    private static void AnalyzeBackgroundDelegateArguments(
        SyntaxNodeAnalysisContext context,
        InvocationExpressionSyntax invocation,
        IMethodSymbol method,
        WellKnownSymbols symbols,
        string sourceLabel)
        => AnalyzeBackgroundDelegateArguments(context, method, invocation.ArgumentList, symbols, sourceLabel);

    private static void AnalyzeBackgroundDelegateArguments(
        SyntaxNodeAnalysisContext context,
        IMethodSymbol method,
        ArgumentListSyntax argumentList,
        WellKnownSymbols symbols,
        string sourceLabel)
    {
        var args = argumentList.Arguments;
        for (var i = 0; i < args.Count; i++)
        {
            var param = GetParameterForArgument(method, args, i);
            if (param is null || param.Type.TypeKind != TypeKind.Delegate)
                continue;

            AnalyzeBackgroundCallbackExpression(context, args[i].Expression, symbols, sourceLabel);
        }
    }

    private static void AnalyzeBackgroundCallbackExpression(
        SyntaxNodeAnalysisContext context,
        ExpressionSyntax expression,
        WellKnownSymbols symbols,
        string sourceLabel)
    {
        var expr = UnwrapExpression(expression);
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

        if (TryResolveLocalMethodBody(expr, context.SemanticModel, context.CancellationToken, out _, out var targetBody, out var targetModel))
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

    private static void ScanBlockForForbiddenApis(
        SyntaxNodeAnalysisContext context,
        BlockSyntax block,
        SemanticModel semanticModel,
        WellKnownSymbols symbols,
        bool initialBackground,
        string contextLabel)
    {
        var isBackground = initialBackground;
        var ct = context.CancellationToken;

        foreach (var statement in block.Statements)
        {
            if (IsUnconditionalSwitchToFrameworkThread(statement, semanticModel, symbols, ct))
            {
                isBackground = false;
                continue;
            }

            // 当前语句本身若是 await ...ConfigureAwait(false) 或 ContextFreeTask，仅标记后续语句为后台。
            var transitionsToBackground = ContainsContextFreeAwait(statement, semanticModel, symbols, ct);

            if (isBackground)
            {
                ScanStatementForForbiddenApis(context, statement, semanticModel, symbols, contextLabel);
            }
            else if (statement is BlockSyntax nestedBlock)
            {
                ScanBlockForForbiddenApis(context, nestedBlock, semanticModel, symbols, initialBackground: false, contextLabel);
            }
            else if (statement is IfStatementSyntax ifStmt)
            {
                ScanChildStatement(context, ifStmt.Statement, semanticModel, symbols, initialBackground: false, contextLabel);
                if (ifStmt.Else is not null)
                    ScanChildStatement(context, ifStmt.Else.Statement, semanticModel, symbols, initialBackground: false, contextLabel);
            }
            else if (statement is TryStatementSyntax tryStmt)
            {
                ScanBlockForForbiddenApis(context, tryStmt.Block, semanticModel, symbols, initialBackground: false, contextLabel);
                foreach (var catchClause in tryStmt.Catches)
                    ScanBlockForForbiddenApis(context, catchClause.Block, semanticModel, symbols, initialBackground: false, contextLabel);
                if (tryStmt.Finally is not null)
                    ScanBlockForForbiddenApis(context, tryStmt.Finally.Block, semanticModel, symbols, initialBackground: false, contextLabel);
            }
            else if (statement is UsingStatementSyntax usingStmt)
            {
                ScanChildStatement(context, usingStmt.Statement, semanticModel, symbols, initialBackground: false, contextLabel);
            }
            else if (statement is LockStatementSyntax lockStmt)
            {
                ScanChildStatement(context, lockStmt.Statement, semanticModel, symbols, initialBackground: false, contextLabel);
            }
            else if (statement is ForEachStatementSyntax forEachStmt)
            {
                ScanChildStatement(context, forEachStmt.Statement, semanticModel, symbols, initialBackground: false, contextLabel);
            }
            else if (statement is ForStatementSyntax forStmt)
            {
                ScanChildStatement(context, forStmt.Statement, semanticModel, symbols, initialBackground: false, contextLabel);
            }
            else if (statement is WhileStatementSyntax whileStmt)
            {
                ScanChildStatement(context, whileStmt.Statement, semanticModel, symbols, initialBackground: false, contextLabel);
            }
            else if (statement is DoStatementSyntax doStmt)
            {
                ScanChildStatement(context, doStmt.Statement, semanticModel, symbols, initialBackground: false, contextLabel);
            }

            if (transitionsToBackground)
                isBackground = true;
        }
    }

    private static void ScanChildStatement(
        SyntaxNodeAnalysisContext context,
        StatementSyntax statement,
        SemanticModel semanticModel,
        WellKnownSymbols symbols,
        bool initialBackground,
        string contextLabel)
    {
        if (statement is BlockSyntax block)
        {
            ScanBlockForForbiddenApis(context, block, semanticModel, symbols, initialBackground, contextLabel);
        }
        else if (initialBackground)
        {
            ScanStatementForForbiddenApis(context, statement, semanticModel, symbols, contextLabel);
        }
    }

    private static void ScanStatementForForbiddenApis(
        SyntaxNodeAnalysisContext context,
        StatementSyntax statement,
        SemanticModel semanticModel,
        WellKnownSymbols symbols,
        string contextLabel)
    {
        if (statement is BlockSyntax block)
        {
            ScanBlockForForbiddenApis(context, block, semanticModel, symbols, initialBackground: true, contextLabel);
            return;
        }

        if (statement is IfStatementSyntax ifStmt)
        {
            ScanExpressionOrSubtreeForForbiddenApis(context, ifStmt.Condition, semanticModel, symbols, contextLabel);
            ScanStatementForForbiddenApis(context, ifStmt.Statement, semanticModel, symbols, contextLabel);
            if (ifStmt.Else is not null)
                ScanStatementForForbiddenApis(context, ifStmt.Else.Statement, semanticModel, symbols, contextLabel);
            return;
        }

        if (statement is TryStatementSyntax tryStmt)
        {
            ScanBlockForForbiddenApis(context, tryStmt.Block, semanticModel, symbols, initialBackground: true, contextLabel);
            foreach (var catchClause in tryStmt.Catches)
                ScanBlockForForbiddenApis(context, catchClause.Block, semanticModel, symbols, initialBackground: true, contextLabel);
            if (tryStmt.Finally is not null)
                ScanBlockForForbiddenApis(context, tryStmt.Finally.Block, semanticModel, symbols, initialBackground: true, contextLabel);
            return;
        }

        ScanExpressionOrSubtreeForForbiddenApis(context, statement, semanticModel, symbols, contextLabel);
    }

    private static void ScanExpressionOrSubtreeForForbiddenApis(
        SyntaxNodeAnalysisContext context,
        SyntaxNode root,
        SemanticModel semanticModel,
        WellKnownSymbols symbols,
        string contextLabel)
    {
        var ct = context.CancellationToken;
        var stack = new Stack<SyntaxNode>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            var current = stack.Pop();

            // 豁免：IFramework.RunOnFrameworkThread / RunOnTick / FrameworkDispatcher.Post 的实参委托运行在框架线程。
            if (current is InvocationExpressionSyntax inv)
            {
                if (semanticModel.GetSymbolInfo(inv, ct).Symbol is IMethodSymbol invMethod)
                {
                    var target = invMethod.ReducedFrom ?? invMethod;
                    if (IsExemptFrameworkDispatch(target, symbols))
                    {
                        stack.Push(inv.Expression);
                        continue;
                    }

                    // 嵌套后台入口由 AnalyzeInvocation 独立扫描，避免重复告警。
                    if (IsBackgroundEntryMethod(target, symbols))
                    {
                        stack.Push(inv.Expression);
                        continue;
                    }

                    if (symbols.TryDescribeForbiddenApi(target, out var apiName))
                    {
                        context.ReportDiagnostic(Diagnostic.Create(
                            Rule,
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
                        Rule,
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
                        Rule,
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
                    // 嵌套 Thread/Timer 回调由 AnalyzeObjectCreation 独立扫描，避免重复告警。
                    continue;
                }

                if (createdType is not null && symbols.TryDescribeForbiddenType(createdType, out var typeName))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        Rule,
                        creation.GetLocation(),
                        $"Forbidden cross-thread construction of {typeName} inside {contextLabel}; dispatch via FrameworkDispatcher.Post or IFramework.RunOnFrameworkThread (AEAS0013)."));
                }
            }

            foreach (var child in current.ChildNodes())
                stack.Push(child);
        }
    }

    private static bool IsExemptFrameworkDispatch(IMethodSymbol method, WellKnownSymbols symbols)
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

    private static bool IsBackgroundEntryMethod(IMethodSymbol method, WellKnownSymbols symbols)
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
        WellKnownSymbols symbols,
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
        StatementSyntax statement,
        SemanticModel semanticModel,
        WellKnownSymbols symbols,
        CancellationToken ct)
    {
        // 不穿透嵌套 Lambda / 局部函数。
        var stack = new Stack<SyntaxNode>();
        stack.Push(statement);

        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (current is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax)
                continue;

            if (current is AwaitExpressionSyntax awaitExpr)
            {
                var awaited = UnwrapExpression(awaitExpr.Expression);
                if (IsConfigureAwaitFalse(awaited, semanticModel, ct))
                    return true;

                var type = semanticModel.GetTypeInfo(awaited, ct).Type;
                if (type is INamedTypeSymbol named && symbols.IsContextFreeTask(named))
                    return true;
            }

            foreach (var child in current.ChildNodes())
                stack.Push(child);
        }

        return false;
    }

    private static bool IsConfigureAwaitFalse(ExpressionSyntax expression, SemanticModel semanticModel, CancellationToken ct)
    {
        if (expression is not InvocationExpressionSyntax inv)
            return false;

        if (ExtractInvokedName(inv.Expression) != "ConfigureAwait")
            return false;

        if (inv.ArgumentList.Arguments.Count != 1)
            return false;

        var constant = semanticModel.GetConstantValue(inv.ArgumentList.Arguments[0].Expression, ct);
        return constant.HasValue && constant.Value is false;
    }

    // ── 子规则 5：丢弃结果的 Task.Run / RunOnFrameworkThread / RunOnTick 须含 broad try/catch ──

    private static void AnalyzeDiscardedCallbackTryCatch(
        SyntaxNodeAnalysisContext context,
        InvocationExpressionSyntax invocation,
        IMethodSymbol method,
        WellKnownSymbols symbols)
    {
        var delegateArg = FindFirstDelegateArgument(method, invocation.ArgumentList.Arguments);
        if (delegateArg is null)
            return;

        var ct = context.CancellationToken;
        var expr = UnwrapExpression(delegateArg.Expression);

        if (expr is AnonymousFunctionExpressionSyntax anonymous)
        {
            if (anonymous.Block is null || !BlockHasBroadTryCatch(anonymous.Block, context.SemanticModel, symbols, ct))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    Rule,
                    invocation.GetLocation(),
                    $"Discarded {ExtractInvokedName(invocation.Expression) ?? "callback"} delegate must wrap its body in an unconditional broad try/catch (AEAS0013)."));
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
            Rule,
            invocation.GetLocation(),
            $"Discarded {ExtractInvokedName(invocation.Expression) ?? "callback"} method group must provably wrap its body in an unconditional broad try/catch (AEAS0013)."));
    }

    private static bool BlockHasBroadTryCatch(
        BlockSyntax block,
        SemanticModel semanticModel,
        WellKnownSymbols symbols,
        CancellationToken ct)
    {
        var statements = block.Statements;
        var idx = 0;

        // 允许前置简单早退 guard（如 if (_disposed) return;）
        while (idx < statements.Count && IsSimpleEarlyReturnGuard(statements[idx]))
            idx++;

        if (idx >= statements.Count)
            return false;

        if (statements[idx] is not TryStatementSyntax tryStmt)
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

            if (catchClause.Declaration is null)
                return true;

            var catchType = semanticModel.GetTypeInfo(catchClause.Declaration.Type, ct).Type;
            if (catchType is INamedTypeSymbol named && symbols.IsSystemException(named))
                return true;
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

    private static bool IsResultDiscarded(InvocationExpressionSyntax invocation, SemanticModel semanticModel, CancellationToken ct)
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
            if (assign.Left is DeclarationExpressionSyntax { Designation: DiscardDesignationSyntax })
                return true;

            if (semanticModel.GetSymbolInfo(assign.Left, ct).Symbol is IDiscardSymbol)
                return true;
        }

        return false;
    }

    private static ArgumentSyntax? FindFirstDelegateArgument(IMethodSymbol method, SeparatedSyntaxList<ArgumentSyntax> args)
    {
        for (var i = 0; i < args.Count; i++)
        {
            var param = GetParameterForArgument(method, args, i);
            if (param is not null && param.Type.TypeKind == TypeKind.Delegate)
                return args[i];
        }

        return null;
    }

    private static IParameterSymbol? GetParameterForArgument(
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

        if (argIndex < method.Parameters.Length)
            return method.Parameters[argIndex];

        return null;
    }

    private static bool TryResolveLocalMethodBody(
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
        if (!ReferenceEquals(tree, semanticModel.SyntaxTree))
            return false;

        bodyModel = semanticModel;
        method = resolved;
        body = resolvedBody;
        return true;
    }

    private static ExpressionSyntax UnwrapExpression(ExpressionSyntax expression)
    {
        var current = expression;
        while (true)
        {
            switch (current)
            {
                case ParenthesizedExpressionSyntax paren:
                    current = paren.Expression;
                    break;
                case CastExpressionSyntax cast:
                    current = cast.Expression;
                    break;
                default:
                    return current;
            }
        }
    }

    private static string? ExtractInvokedName(ExpressionSyntax expression) => expression switch
    {
        MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
        _ => null,
    };

    // 缓存单次编译内用到的类型符号与命名空间判定，避免热路径分配 ToDisplayString()。
    private sealed class WellKnownSymbols
    {
        private readonly INamedTypeSymbol? _task;
        private readonly INamedTypeSymbol? _taskOfT;
        private readonly INamedTypeSymbol? _taskFactory;
        private readonly INamedTypeSymbol? _taskFactoryOfT;
        private readonly INamedTypeSymbol? _taskScheduler;
        private readonly INamedTypeSymbol? _threadPool;
        private readonly INamedTypeSymbol? _thread;
        private readonly INamedTypeSymbol? _threadingTimer;
        private readonly INamedTypeSymbol? _timersTimer;
        private readonly INamedTypeSymbol? _fileSystemWatcher;
        private readonly INamedTypeSymbol? _progressOfT;
        private readonly INamedTypeSymbol? _exception;
        private readonly INamedTypeSymbol? _contextFreeTask;
        private readonly INamedTypeSymbol? _contextFreeTaskOfT;
        private readonly INamedTypeSymbol? _frameworkDispatcher;
        private readonly INamedTypeSymbol? _iFramework;
        private readonly INamedTypeSymbol? _iPluginLog;
        private readonly INamedTypeSymbol? _iPluginInterface;
        private readonly INamedTypeSymbol? _configuration;

        public WellKnownSymbols(Compilation compilation)
        {
            _task = compilation.GetTypeByMetadataName("System.Threading.Tasks.Task");
            _taskOfT = compilation.GetTypeByMetadataName("System.Threading.Tasks.Task`1");
            _taskFactory = compilation.GetTypeByMetadataName("System.Threading.Tasks.TaskFactory");
            _taskFactoryOfT = compilation.GetTypeByMetadataName("System.Threading.Tasks.TaskFactory`1");
            _taskScheduler = compilation.GetTypeByMetadataName("System.Threading.Tasks.TaskScheduler");
            _threadPool = compilation.GetTypeByMetadataName("System.Threading.ThreadPool");
            _thread = compilation.GetTypeByMetadataName("System.Threading.Thread");
            _threadingTimer = compilation.GetTypeByMetadataName("System.Threading.Timer");
            _timersTimer = compilation.GetTypeByMetadataName("System.Timers.Timer");
            _fileSystemWatcher = compilation.GetTypeByMetadataName("System.IO.FileSystemWatcher");
            _progressOfT = compilation.GetTypeByMetadataName("System.Progress`1");
            _exception = compilation.GetTypeByMetadataName("System.Exception");
            _contextFreeTask = compilation.GetTypeByMetadataName("AEAssist4.Framework.Async.ContextFreeTask");
            _contextFreeTaskOfT = compilation.GetTypeByMetadataName("AEAssist4.Framework.Async.ContextFreeTask`1");
            _frameworkDispatcher = compilation.GetTypeByMetadataName("AEAssist4.Framework.Services.FrameworkDispatcher");
            _iFramework = compilation.GetTypeByMetadataName("Dalamud.Plugin.Services.IFramework");
            _iPluginLog = compilation.GetTypeByMetadataName("Dalamud.Plugin.Services.IPluginLog");
            _iPluginInterface = compilation.GetTypeByMetadataName("Dalamud.Plugin.IDalamudPluginInterface");
            _configuration = compilation.GetTypeByMetadataName("AEAssist4.Config.Configuration");
        }

        public bool IsTask(INamedTypeSymbol type)
            => _task is not null && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _task);

        public bool IsTaskOrTaskOfT(INamedTypeSymbol type)
        {
            var def = type.OriginalDefinition;
            var cmp = SymbolEqualityComparer.Default;
            return (_task is not null && cmp.Equals(def, _task))
                || (_taskOfT is not null && cmp.Equals(def, _taskOfT));
        }

        public bool IsTaskFactory(INamedTypeSymbol type)
        {
            var def = type.OriginalDefinition;
            var cmp = SymbolEqualityComparer.Default;
            return (_taskFactory is not null && cmp.Equals(def, _taskFactory))
                || (_taskFactoryOfT is not null && cmp.Equals(def, _taskFactoryOfT));
        }

        public bool IsTaskScheduler(ITypeSymbol type)
            => _taskScheduler is not null && SymbolEqualityComparer.Default.Equals(type, _taskScheduler);

        public bool IsThreadPool(INamedTypeSymbol type)
            => _threadPool is not null && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _threadPool);

        public bool IsThread(INamedTypeSymbol type)
            => _thread is not null && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _thread);

        public bool IsSystemThreadingTimer(INamedTypeSymbol type)
            => _threadingTimer is not null && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _threadingTimer);

        public bool IsSystemTimersTimer(INamedTypeSymbol type)
            => _timersTimer is not null && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _timersTimer);

        public bool IsFileSystemWatcher(INamedTypeSymbol type)
            => _fileSystemWatcher is not null && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _fileSystemWatcher);

        public bool IsSystemProgressOfT(INamedTypeSymbol type)
            => _progressOfT is not null && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _progressOfT);

        public bool IsSystemException(INamedTypeSymbol type)
            => _exception is not null && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _exception);

        public bool IsContextFreeTask(INamedTypeSymbol type)
        {
            var def = type.OriginalDefinition;
            var cmp = SymbolEqualityComparer.Default;
            return (_contextFreeTask is not null && cmp.Equals(def, _contextFreeTask))
                || (_contextFreeTaskOfT is not null && cmp.Equals(def, _contextFreeTaskOfT));
        }

        public bool IsFrameworkDispatcher(INamedTypeSymbol type)
            => _frameworkDispatcher is not null && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _frameworkDispatcher);

        public bool IsIFramework(INamedTypeSymbol type)
            => _iFramework is not null && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _iFramework);

        public bool TryDescribeForbiddenApi(ISymbol symbol, out string description)
        {
            var owner = symbol.ContainingType;
            if (owner is null)
            {
                description = string.Empty;
                return false;
            }

            var cmp = SymbolEqualityComparer.Default;
            var ownerDef = owner.OriginalDefinition;

            // 配置保存：AEAssist4.Config.Configuration.Save / IDalamudPluginInterface.SavePluginConfig
            if (symbol.Name == "Save" && _configuration is not null && cmp.Equals(ownerDef, _configuration))
            {
                description = "Configuration.Save";
                return true;
            }

            if (symbol.Name == "SavePluginConfig" && _iPluginInterface is not null && cmp.Equals(ownerDef, _iPluginInterface))
            {
                description = "IDalamudPluginInterface.SavePluginConfig";
                return true;
            }

            // Dalamud.Plugin.Services.*（白名单：IPluginLog、IFramework.RunOnFrameworkThread/RunOnTick/IsInFrameworkUpdateThread）
            var ns = owner.ContainingNamespace;
            if (AnalyzerHelpers.IsNamespaceOrChild(ns, "Dalamud", "Plugin", "Services"))
            {
                if (_iPluginLog is not null && cmp.Equals(ownerDef, _iPluginLog))
                {
                    description = string.Empty;
                    return false;
                }

                if (_iFramework is not null && cmp.Equals(ownerDef, _iFramework)
                    && symbol.Name is "RunOnFrameworkThread" or "RunOnTick" or "IsInFrameworkUpdateThread")
                {
                    description = string.Empty;
                    return false;
                }

                description = $"{owner.Name}.{symbol.Name}";
                return true;
            }

            if (TryDescribeForbiddenType(owner, out var typeDesc))
            {
                description = $"{typeDesc}.{symbol.Name}";
                return true;
            }

            description = string.Empty;
            return false;
        }

        public bool TryDescribeForbiddenType(ITypeSymbol type, out string description)
        {
            var ns = type.ContainingNamespace;
            if (ns is null || ns.IsGlobalNamespace)
            {
                description = string.Empty;
                return false;
            }

            // ImGuiNET.ImGui / Dalamud.Bindings.ImGui / Dalamud.Bindings.ImPlot
            if ((ns.Name == "ImGuiNET" && ns.ContainingNamespace.IsGlobalNamespace && type.Name == "ImGui")
                || AnalyzerHelpers.IsNamespaceOrChild(ns, "Dalamud", "Bindings", "ImGui")
                || AnalyzerHelpers.IsNamespaceOrChild(ns, "Dalamud", "Bindings", "ImPlot"))
            {
                description = type.Name;
                return true;
            }

            // AEAssist4.ImGuiEx.*
            if (AnalyzerHelpers.IsNamespaceOrChild(ns, "AEAssist4", "ImGuiEx"))
            {
                description = type.Name;
                return true;
            }

            // AEAssist4.Framework.MemApi.IMemApi* / MemApi*
            if (AnalyzerHelpers.IsNamespaceOrChild(ns, "AEAssist4", "Framework", "MemApi")
                && (type.Name.StartsWith("IMemApi", StringComparison.Ordinal)
                    || type.Name.StartsWith("MemApi", StringComparison.Ordinal)))
            {
                description = type.Name;
                return true;
            }

            // FFXIVClientStructs.*
            if (AnalyzerHelpers.IsNamespaceOrChild(ns, "FFXIVClientStructs"))
            {
                description = type.Name;
                return true;
            }

            description = string.Empty;
            return false;
        }
    }
}
