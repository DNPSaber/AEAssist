using System;
using System.Collections.Immutable;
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
/// 5. 丢弃结果的 <c>Task.Run</c>/<c>RunOnFrameworkThread</c>/<c>RunOnTick</c> 必须含覆盖主体的无条件 broad <c>try/catch</c>（不含无条件裸 <c>throw;</c>）。
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class AsyncCallbackSafetyAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "AEAS0013";

    internal static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        title: "Unsafe async callback or background thread usage",
        messageFormat: "{0}",
        category: "Threading",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Prevents implicit async void lambdas, unsafe Task.ContinueWith, Progress<T> context capture, cross-thread UI/Dalamud/MemApi/Save calls, and unguarded discarded Task.Run/RunOnFrameworkThread/RunOnTick callbacks.");

    internal static readonly ImmutableHashSet<string> FileSystemWatcherEvents = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "Created",
        "Changed",
        "Deleted",
        "Renamed",
        "Error");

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
        var symbols = new AsyncCallbackSymbols(context.Compilation);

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
            ctx => AsyncCallbackFlowScanner.AnalyzeAsyncCallableContinuation(ctx, symbols),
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

    private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context, AsyncCallbackSymbols symbols)
    {
        var node = (InvocationExpressionSyntax)context.Node;
        var invokedName = AnalyzerHelpers.ExtractInvokedName(node.Expression);
        if (invokedName is null)
            return;

        if (invokedName is not ("ContinueWith" or "Run" or "StartNew" or "QueueUserWorkItem" or "UnsafeQueueUserWorkItem"
            or "RunOnFrameworkThread" or "RunOnTick" or "RunAsync" or "Stop" or "StopWithCleanup" or "StopAsync"))
            return;

        if (AnalyzerHelpers.IsInsideNameOf(node, context.SemanticModel, context.CancellationToken))
            return;

        if (context.SemanticModel.GetSymbolInfo(node, context.CancellationToken).Symbol is not IMethodSymbol method)
            return;

        var target = method.ReducedFrom ?? method;
        var owner = target.ContainingType;
        if (owner is null)
            return;

        // The host observes faults even when the caller discards its task.
        if (symbols.IsManagedWorkCallback(target))
        {
            AsyncCallbackFlowScanner.AnalyzeBackgroundDelegateArguments(
                context, method, node.ArgumentList, symbols, $"ManagedBackgroundWorkHost.{target.Name}");
            return;
        }

        // 子规则 2：Task.ContinueWith / Task<T>.ContinueWith
        if (target.Name == "ContinueWith" && symbols.IsTaskOrTaskOfT(owner))
        {
            AsyncCallbackRules.AnalyzeContinueWith(context, node, method, symbols);
            AsyncCallbackFlowScanner.AnalyzeBackgroundDelegateArguments(context, method, node.ArgumentList, symbols, "Task.ContinueWith");
            return;
        }

        // 子规则 5：丢弃结果的 Task.Run / RunOnFrameworkThread / RunOnTick 必须包含 broad try/catch
        var isTaskRun = target.Name == "Run" && symbols.IsTask(owner);
        var isRunOnFramework = target.Name is "RunOnFrameworkThread" or "RunOnTick" && symbols.IsIFramework(owner);
        if (isTaskRun || isRunOnFramework)
        {
            if (AsyncCallbackRules.IsResultDiscarded(node, context.SemanticModel, context.CancellationToken))
                AsyncCallbackRules.AnalyzeDiscardedCallbackTryCatch(context, node, method, symbols);

            if (isTaskRun)
                AsyncCallbackFlowScanner.AnalyzeBackgroundDelegateArguments(context, method, node.ArgumentList, symbols, "Task.Run");

            return;
        }

        // 子规则 4：Task.Factory.StartNew / ThreadPool.QueueUserWorkItem / UnsafeQueueUserWorkItem
        if (target.Name == "StartNew" && symbols.IsTaskFactory(owner))
        {
            AsyncCallbackFlowScanner.AnalyzeBackgroundDelegateArguments(context, method, node.ArgumentList, symbols, "TaskFactory.StartNew");
            return;
        }

        if (target.Name is "QueueUserWorkItem" or "UnsafeQueueUserWorkItem" && symbols.IsThreadPool(owner))
        {
            AsyncCallbackFlowScanner.AnalyzeBackgroundDelegateArguments(context, method, node.ArgumentList, symbols, $"ThreadPool.{target.Name}");
        }
    }

    // ── 子规则 3：禁用 new Progress<T>(...)；子规则 4：new Thread / new Timer ──

    private static void AnalyzeObjectCreation(SyntaxNodeAnalysisContext context, AsyncCallbackSymbols symbols)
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
            AsyncCallbackFlowScanner.AnalyzeBackgroundDelegateArguments(context, ctor, node.ArgumentList, symbols, sourceLabel);
        }
    }

    // ── 子规则 4：事件订阅（System.Timers.Timer.Elapsed、FileSystemWatcher 事件） ──

    private static void AnalyzeEventSubscription(SyntaxNodeAnalysisContext context, AsyncCallbackSymbols symbols)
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
        AsyncCallbackFlowScanner.AnalyzeBackgroundCallbackExpression(context, node.Right, symbols, label);
    }
}
