using System.Globalization;
using AEAssist4.CombatRoutine.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AEAssist4.Scripting;

/// <summary>
/// 受控职业时间轴脚本的编译期形状与静态效果分析器（<c>TLSC001</c>–<c>TLSC004</c>）：
/// <list type="bullet">
/// <item><c>TLSC001</c>：约束 <c>Configure(ITimelineJobPlan)</c> 仅包含 <c>const</c> 局部声明与基于 <c>plan</c> 参数的平坦表达式语句，禁止分支/循环/异常/条件表达式与非 <c>plan</c> 调用。</item>
/// <item><c>TLSC002</c>：约束所有 <c>plan.On*</c> / <c>plan.AtPhaseTime</c> 监听链必须以终端动作（<c>UseCommand</c>/<c>ApplyMutation</c>/<c>UseHotkey</c>/<c>HoldBurst</c>/<c>ReleaseBurst</c>/<c>Run</c>/<c>Poll</c>/<c>Confirm</c>）收尾。</item>
/// <item><c>TLSC003</c>：约束 <c>.Run(...)</c> 与 <c>.Poll(...)</c> 必须传入编译程序集内部的方法组，禁止 Lambda、匿名方法与显式委托构造。</item>
/// <item><c>TLSC004</c>：约束全部阶段/事件/命令/参数/设置变更/热键/确认键/事实/标志/整数名称为编译期非空常量字符串。</item>
/// </list>
/// 同时提取每个脚本类的顺序注册源码范围与每个回调处理方法的传递副作用摘要。
/// </summary>
public static class TimelineScriptShapeAnalyzer
{
    /// <summary>形状规则版本（参与编译缓存哈希键计算）。</summary>
    public const string ShapeRuleVersion = "shape-v6";

    private static readonly HashSet<string> WatchStarterMethods = new(StringComparer.Ordinal)
    {
        nameof(ITimelineJobPlan.OnMechanic),
        nameof(ITimelineJobPlan.OnPhaseEnter),
        nameof(ITimelineJobPlan.AtPhaseTime),
        nameof(ITimelineJobPlan.OnCountdown),
        nameof(ITimelineJobPlan.OnPullInit),
        nameof(ITimelineJobPlan.OnStatusApplied),
        nameof(ITimelineJobPlan.OnStatusRemoved),
        nameof(ITimelineJobPlan.OnBossCast),
        nameof(ITimelineJobPlan.OnCombatEvent),
        nameof(ITimelineJobPlan.OnPhaseFrame),
    };

    private static readonly HashSet<string> TerminalWatchMethods = new(StringComparer.Ordinal)
    {
        nameof(ITimelineWatchBuilder.UseCommand),
        nameof(ITimelineWatchBuilder.ApplyMutation),
        nameof(ITimelineWatchBuilder.UseHotkey),
        nameof(ITimelineWatchBuilder.HoldBurst),
        nameof(ITimelineWatchBuilder.ReleaseBurst),
        nameof(ITimelineWatchBuilder.Run),
        nameof(ITimelineWatchBuilder.Poll),
        nameof(ITimelineCommandConfirmBuilder.RetryUntilWindowEnd),
        nameof(ITimelineCommandConfirmBuilder.Confirm),
    };

    private static readonly HashSet<string> EncounterWatchStarterMethods = new(StringComparer.Ordinal)
    {
        nameof(ITimelineEncounterPlan.OnPhaseEnter),
        nameof(ITimelineEncounterPlan.OnBossCast),
        nameof(ITimelineEncounterPlan.OnStatusApplied),
        nameof(ITimelineEncounterPlan.OnCombatEvent),
        nameof(ITimelineEncounterPlan.OnPhaseFrame),
    };

    private static readonly HashSet<string> EncounterTerminalMethods = new(StringComparer.Ordinal)
    {
        nameof(ITimelineEncounterSensorBuilder.SetVariable),
        nameof(ITimelineEncounterSensorBuilder.Observe),
    };

    private static readonly HashSet<string> TimelineValueFactoryMethods = new(StringComparer.Ordinal)
    {
        nameof(TimelineValue.FromBool),
        nameof(TimelineValue.FromInt64),
        nameof(TimelineValue.FromFiniteDouble),
        nameof(TimelineValue.FromUtf8String),
        nameof(TimelineValue.FromDurationMs),
    };

    /// <summary>分析编译单元并输出 <c>TLSC001</c>–<c>TLSC004</c> 诊断及静态形状/副作用元数据。</summary>
    public static (IReadOnlyList<TimelineScriptDiagnostic> Diagnostics, TimelineScriptStaticMetadata StaticMetadata) Analyze(
        CSharpCompilation compilation,
        IReadOnlyList<string> scriptClassNames,
        IReadOnlyDictionary<string, string>? fullPathToRelativePath = null,
        CancellationToken cancellationToken = default)
        => Analyze(compilation, scriptClassNames, TimelineScriptKind.Job, fullPathToRelativePath, cancellationToken);

    /// <summary>按指定脚本种类分析编译单元并输出 <c>TLSC001</c>–<c>TLSC004</c> 诊断及静态形状/副作用元数据。</summary>
    public static (IReadOnlyList<TimelineScriptDiagnostic> Diagnostics, TimelineScriptStaticMetadata StaticMetadata) Analyze(
        CSharpCompilation compilation,
        IReadOnlyList<string> scriptClassNames,
        TimelineScriptKind kind,
        IReadOnlyDictionary<string, string>? fullPathToRelativePath = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(scriptClassNames);
        cancellationToken.ThrowIfCancellationRequested();

        var symbols = ContractSymbols.Resolve(compilation);
        var diagnostics = new List<TimelineScriptDiagnostic>();
        var seenLocations = new HashSet<(string FilePath, int Start, string Code)>();
        var classMetadataMap = new Dictionary<string, TimelineScriptClassStaticMetadata>(StringComparer.Ordinal);
        var discoveredHandlers = new Dictionary<string, IMethodSymbol>(StringComparer.Ordinal);

        // 1. 全程序集扫描 TLSC003（Run/Poll/Observe 方法组）与 TLSC004（全部受控标识符须为编译期非空常量字符串）。
        foreach (var tree in compilation.SyntaxTrees)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var semanticModel = compilation.GetSemanticModel(tree);
            var root = tree.GetRoot(cancellationToken);

            foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                cancellationToken.ThrowIfCancellationRequested();
                InspectInvocationCallSites(
                    compilation,
                    semanticModel,
                    invocation,
                    kind,
                    symbols,
                    discoveredHandlers,
                    diagnostics,
                    seenLocations);
            }
        }

        // 2. 分析每个脚本实现类的 Configure 形状（TLSC001/TLSC002）并提取顺序注册范围。
        var sortedClassNames = scriptClassNames.Distinct(StringComparer.Ordinal).OrderBy(static c => c, StringComparer.Ordinal).ToArray();
        foreach (var className in sortedClassNames)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var typeSymbol = compilation.GetTypeByMetadataName(className);
            if (typeSymbol is null)
                continue;

            var meta = AnalyzeScriptClass(
                compilation,
                typeSymbol,
                className,
                kind,
                symbols,
                fullPathToRelativePath,
                diagnostics,
                seenLocations,
                cancellationToken);
            classMetadataMap[className] = meta;
        }

        // 3. 对每个发现的处理方法传递提取副作用摘要与方法源码范围。
        var handlerMetas = new List<TimelineHandlerStaticMetadata>(discoveredHandlers.Count);
        foreach (var (handlerKey, handlerSymbol) in discoveredHandlers.OrderBy(static kv => kv.Key, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var handlerMeta = ExtractHandlerMetadata(
                compilation,
                handlerKey,
                handlerSymbol,
                symbols,
                fullPathToRelativePath,
                cancellationToken);
            handlerMetas.Add(handlerMeta);
        }

        var orderedClasses = sortedClassNames
            .Where(classMetadataMap.ContainsKey)
            .Select(c => classMetadataMap[c])
            .ToArray();

        return (diagnostics, new TimelineScriptStaticMetadata(orderedClasses, handlerMetas));
    }

    internal static string BuildHandlerKey(IMethodSymbol method)
        => ScriptSharedHelpers.BuildHandlerKey(method);

    internal static string GetClrMetadataName(INamedTypeSymbol symbol)
        => ScriptSharedHelpers.GetClrMetadataName(symbol);

    private static TimelineScriptClassStaticMetadata AnalyzeScriptClass(
        CSharpCompilation compilation,
        INamedTypeSymbol typeSymbol,
        string className,
        TimelineScriptKind kind,
        ContractSymbols symbols,
        IReadOnlyDictionary<string, string>? fullPathToRelativePath,
        List<TimelineScriptDiagnostic> diagnostics,
        HashSet<(string FilePath, int Start, string Code)> seenLocations,
        CancellationToken cancellationToken)
    {
        var targetConfigureMethod = kind == TimelineScriptKind.Encounter
            ? symbols.EncounterConfigureMethod
            : symbols.ConfigureMethod;
        var targetPlanInterface = kind == TimelineScriptKind.Encounter
            ? symbols.EncounterPlanInterface
            : symbols.JobPlanInterface;
        var planDisplayName = kind == TimelineScriptKind.Encounter
            ? "ITimelineEncounterPlan"
            : "ITimelineJobPlan";

        IMethodSymbol? configureImpl = null;
        if (targetConfigureMethod is not null)
            configureImpl = typeSymbol.FindImplementationForInterfaceMember(targetConfigureMethod) as IMethodSymbol;

        configureImpl ??= typeSymbol.GetMembers("Configure")
            .OfType<IMethodSymbol>()
            .FirstOrDefault(m => m.Parameters.Length == 1
                && SymbolEqualityComparer.Default.Equals(m.Parameters[0].Type, targetPlanInterface));

        if (configureImpl is null || configureImpl.DeclaringSyntaxReferences.Length == 0)
            return new TimelineScriptClassStaticMetadata(className, null, [], [], [], [], kind == TimelineScriptKind.Encounter ? [] : null, kind == TimelineScriptKind.Job ? [] : null);

        var syntaxRef = configureImpl.DeclaringSyntaxReferences[0];
        if (syntaxRef.GetSyntax(cancellationToken) is not MethodDeclarationSyntax methodDecl)
            return new TimelineScriptClassStaticMetadata(className, null, [], [], [], [], kind == TimelineScriptKind.Encounter ? [] : null, kind == TimelineScriptKind.Job ? [] : null);

        var semanticModel = compilation.GetSemanticModel(methodDecl.SyntaxTree);
        var planParamSymbol = configureImpl.Parameters[0];

        TimelineSourceSpan? phasesSpan = null;
        var flagSpans = new List<TimelineSourceSpan>();
        var intSpans = new List<TimelineSourceSpan>();
        var burstSpans = new List<TimelineSourceSpan>();
        var registrationSpans = new List<TimelineSourceSpan>();
        var variableSpans = kind == TimelineScriptKind.Encounter ? new List<TimelineSourceSpan>() : null;
        var optionSpans = kind == TimelineScriptKind.Job ? new List<TimelineSourceSpan>() : null;

        if (methodDecl.ExpressionBody is { } exprBody)
        {
            AnalyzeConfigureExpression(
                exprBody.Expression,
                exprBody.Expression,
                semanticModel,
                planParamSymbol,
                kind,
                planDisplayName,
                symbols,
                fullPathToRelativePath,
                ref phasesSpan,
                flagSpans,
                intSpans,
                burstSpans,
                registrationSpans,
                variableSpans,
                optionSpans,
                diagnostics,
                seenLocations);
        }
        else if (methodDecl.Body is { } body)
        {
            foreach (var stmt in body.Statements)
            {
                cancellationToken.ThrowIfCancellationRequested();
                switch (stmt)
                {
                    case LocalDeclarationStatementSyntax localDecl when localDecl.IsConst:
                        ValidateConstDeclaration(localDecl, planDisplayName, semanticModel, diagnostics, seenLocations);
                        break;

                    case ExpressionStatementSyntax exprStmt:
                        AnalyzeConfigureExpression(
                            exprStmt.Expression,
                            exprStmt,
                            semanticModel,
                            planParamSymbol,
                            kind,
                            planDisplayName,
                            symbols,
                            fullPathToRelativePath,
                            ref phasesSpan,
                            flagSpans,
                            intSpans,
                            burstSpans,
                            registrationSpans,
                            variableSpans,
                            optionSpans,
                            diagnostics,
                            seenLocations);
                        break;

                    default:
                        Report(
                            stmt.GetLocation(),
                            "TLSC001",
                            $"Configure({planDisplayName}) may contain only const local declarations and expression statements rooted on the 'plan' parameter.",
                            diagnostics,
                            seenLocations);
                        break;
                }
            }
        }

        return new TimelineScriptClassStaticMetadata(
            className,
            phasesSpan,
            flagSpans,
            intSpans,
            burstSpans,
            registrationSpans,
            variableSpans,
            optionSpans);
    }

    private static void ValidateConstDeclaration(
        LocalDeclarationStatementSyntax localDecl,
        string planDisplayName,
        SemanticModel semanticModel,
        List<TimelineScriptDiagnostic> diagnostics,
        HashSet<(string FilePath, int Start, string Code)> seenLocations)
    {
        foreach (var variable in localDecl.Declaration.Variables)
        {
            if (variable.Initializer is null)
                continue;

            foreach (var node in variable.Initializer.Value.DescendantNodesAndSelf())
            {
                if (node is InvocationExpressionSyntax or ConditionalExpressionSyntax or SwitchExpressionSyntax or AnonymousFunctionExpressionSyntax)
                {
                    Report(
                        node.GetLocation(),
                        "TLSC001",
                        $"Constant declarations in Configure({planDisplayName}) must not contain invocations, conditionals, or lambdas.",
                        diagnostics,
                        seenLocations);
                    return;
                }
            }

            if (!semanticModel.GetConstantValue(variable.Initializer.Value).HasValue)
            {
                Report(
                    variable.Initializer.Value.GetLocation(),
                    "TLSC001",
                    $"Local declarations in Configure({planDisplayName}) must evaluate to compile-time constants.",
                    diagnostics,
                    seenLocations);
            }
        }
    }

    private static void AnalyzeConfigureExpression(
        ExpressionSyntax expr,
        SyntaxNode statementNode,
        SemanticModel semanticModel,
        IParameterSymbol planParamSymbol,
        TimelineScriptKind kind,
        string planDisplayName,
        ContractSymbols symbols,
        IReadOnlyDictionary<string, string>? fullPathToRelativePath,
        ref TimelineSourceSpan? phasesSpan,
        List<TimelineSourceSpan> flagSpans,
        List<TimelineSourceSpan> intSpans,
        List<TimelineSourceSpan> burstSpans,
        List<TimelineSourceSpan> registrationSpans,
        List<TimelineSourceSpan>? variableSpans,
        List<TimelineSourceSpan>? optionSpans,
        List<TimelineScriptDiagnostic> diagnostics,
        HashSet<(string FilePath, int Start, string Code)> seenLocations)
    {
        // 从最外层调用往根部回溯流式调用链：inv_k -> ... -> inv_0 -> plan。
        var chain = new List<(InvocationExpressionSyntax Invocation, IMethodSymbol? Method)>();
        ExpressionSyntax current = expr;
        while (current is InvocationExpressionSyntax inv && inv.Expression is MemberAccessExpressionSyntax ma)
        {
            var method = ResolveMethodSymbol(semanticModel, inv);
            chain.Add((inv, method));
            current = ma.Expression;
        }

        if (chain.Count == 0
            || current is not IdentifierNameSyntax rootIdent
            || !SymbolEqualityComparer.Default.Equals(semanticModel.GetSymbolInfo(rootIdent).Symbol, planParamSymbol))
        {
            Report(
                expr.GetLocation(),
                "TLSC001",
                $"Statements in Configure({planDisplayName}) must be fluent call chains rooted directly on the 'plan' parameter.",
                diagnostics,
                seenLocations);
            return;
        }

        chain.Reverse(); // 转为从根到外层的执行顺序。

        // 检查链中每个调用的参数表达式是否满足 TLSC001（禁止 ?: / switch / 赋值 / 非白名单调用）。
        for (var i = 0; i < chain.Count; i++)
        {
            var (inv, method) = chain[i];
            var isMethodGroupArg = method is not null
                && ((kind == TimelineScriptKind.Job
                        && SymbolEqualityComparer.Default.Equals(method.ContainingType, symbols.WatchBuilderInterface)
                        && method.Name is nameof(ITimelineWatchBuilder.Run) or nameof(ITimelineWatchBuilder.Poll))
                    || (kind == TimelineScriptKind.Encounter
                        && SymbolEqualityComparer.Default.Equals(method.ContainingType, symbols.EncounterSensorBuilderInterface)
                        && method.Name == nameof(ITimelineEncounterSensorBuilder.Observe)));

            foreach (var arg in inv.ArgumentList.Arguments)
            {
                if (isMethodGroupArg)
                    continue; // Run/Poll/Observe 参数交给 TLSC003 专项校验。

                ValidateConfigureArgumentExpression(arg.Expression, planDisplayName, semanticModel, symbols, diagnostics, seenLocations);
            }
        }

        var statementSpan = ToSourceSpan(statementNode.GetLocation(), fullPathToRelativePath);
        var hasWatchStarter = false;
        for (var i = 0; i < chain.Count; i++)
        {
            var (inv, method) = chain[i];
            if (method is null)
                continue;

            var invSpan = ToSourceSpan(inv.GetLocation(), fullPathToRelativePath);
            if (kind == TimelineScriptKind.Job && SymbolEqualityComparer.Default.Equals(method.ContainingType, symbols.JobPlanInterface))
            {
                switch (method.Name)
                {
                    case nameof(ITimelineJobPlan.Phases):
                        phasesSpan ??= invSpan;
                        break;
                    case nameof(ITimelineJobPlan.DeclareFlag):
                        flagSpans.Add(invSpan);
                        break;
                    case nameof(ITimelineJobPlan.DeclareInt):
                        intSpans.Add(invSpan);
                        break;
                    case nameof(ITimelineJobPlan.DeclareOption):
                        optionSpans?.Add(invSpan);
                        break;
                    case nameof(ITimelineJobPlan.AllowBurstWindow):
                    case nameof(ITimelineJobPlan.HoldBurstWindow):
                        burstSpans.Add(invSpan);
                        break;
                    default:
                        if (WatchStarterMethods.Contains(method.Name))
                            hasWatchStarter = true;
                        break;
                }
            }
            else if (kind == TimelineScriptKind.Encounter && SymbolEqualityComparer.Default.Equals(method.ContainingType, symbols.EncounterPlanInterface))
            {
                switch (method.Name)
                {
                    case nameof(ITimelineEncounterPlan.Phases):
                        phasesSpan ??= invSpan;
                        break;
                    case nameof(ITimelineEncounterPlan.DeclareVariable):
                        variableSpans?.Add(invSpan);
                        break;
                    case nameof(ITimelineEncounterPlan.DeclareFlag):
                        flagSpans.Add(invSpan);
                        break;
                    case nameof(ITimelineEncounterPlan.DeclareInt):
                        intSpans.Add(invSpan);
                        break;
                    default:
                        if (EncounterWatchStarterMethods.Contains(method.Name))
                            hasWatchStarter = true;
                        break;
                }
            }
        }

        if (hasWatchStarter)
        {
            var outer = chain[^1];
            var outerMethod = outer.Method;
            if (kind == TimelineScriptKind.Encounter)
            {
                var isTerminated = outerMethod is not null
                    && SymbolEqualityComparer.Default.Equals(outerMethod.ContainingType, symbols.EncounterSensorBuilderInterface)
                    && EncounterTerminalMethods.Contains(outerMethod.Name);

                if (!isTerminated)
                {
                    Report(
                        outer.Invocation.GetLocation(),
                        "TLSC002",
                        "Every plan.On* encounter sensor chain must terminate with SetVariable or Observe.",
                        diagnostics,
                        seenLocations);
                    return;
                }
            }
            else
            {
                var isTerminated = outerMethod is not null
                    && (SymbolEqualityComparer.Default.Equals(outerMethod.ContainingType, symbols.WatchBuilderInterface)
                        || SymbolEqualityComparer.Default.Equals(outerMethod.ContainingType, symbols.ConfirmBuilderInterface))
                    && TerminalWatchMethods.Contains(outerMethod.Name);

                if (!isTerminated)
                {
                    Report(
                        outer.Invocation.GetLocation(),
                        "TLSC002",
                        "Every plan.On* or plan.AtPhaseTime watch chain must terminate with a terminal action (UseCommand, ApplyMutation, UseHotkey, HoldBurst, ReleaseBurst, Run, Poll, or Confirm).",
                        diagnostics,
                        seenLocations);
                    return;
                }
            }

            registrationSpans.Add(statementSpan);
        }
    }

    private static void ValidateConfigureArgumentExpression(
        ExpressionSyntax argExpr,
        string planDisplayName,
        SemanticModel semanticModel,
        ContractSymbols symbols,
        List<TimelineScriptDiagnostic> diagnostics,
        HashSet<(string FilePath, int Start, string Code)> seenLocations)
    {
        foreach (var node in argExpr.DescendantNodesAndSelf())
        {
            switch (node)
            {
                case ConditionalExpressionSyntax:
                    Report(node.GetLocation(), "TLSC001", $"Conditional expressions (?:) are forbidden in Configure({planDisplayName}).", diagnostics, seenLocations);
                    return;

                case SwitchExpressionSyntax:
                    Report(node.GetLocation(), "TLSC001", $"Switch expressions are forbidden in Configure({planDisplayName}).", diagnostics, seenLocations);
                    return;

                case AssignmentExpressionSyntax:
                    Report(node.GetLocation(), "TLSC001", $"Assignments are forbidden in Configure({planDisplayName}).", diagnostics, seenLocations);
                    return;

                case AnonymousFunctionExpressionSyntax:
                    Report(node.GetLocation(), "TLSC001", $"Lambdas and anonymous methods are forbidden in Configure({planDisplayName}).", diagnostics, seenLocations);
                    return;

                case ObjectCreationExpressionSyntax:
                case ImplicitObjectCreationExpressionSyntax:
                    Report(node.GetLocation(), "TLSC001", $"Object construction ('new') is forbidden in Configure({planDisplayName}).", diagnostics, seenLocations);
                    return;

                case ThrowExpressionSyntax:
                    Report(node.GetLocation(), "TLSC001", $"Throw expressions are forbidden in Configure({planDisplayName}).", diagnostics, seenLocations);
                    return;

                case ConditionalAccessExpressionSyntax:
                    Report(node.GetLocation(), "TLSC001", $"Conditional access ('?.') is forbidden in Configure({planDisplayName}).", diagnostics, seenLocations);
                    return;

                case InvocationExpressionSyntax nestedInv:
                    var nestedMethod = ResolveMethodSymbol(semanticModel, nestedInv);
                    var isAllowedTimelineValueFactory = nestedMethod is not null
                        && SymbolEqualityComparer.Default.Equals(nestedMethod.ContainingType, symbols.TimelineValueType)
                        && TimelineValueFactoryMethods.Contains(nestedMethod.Name);
                    if (!isAllowedTimelineValueFactory)
                    {
                        Report(
                            nestedInv.GetLocation(),
                            "TLSC001",
                            $"Non-'plan' method invocations (other than TimelineValue.From* factories) are forbidden in Configure({planDisplayName}).",
                            diagnostics,
                            seenLocations);
                        return;
                    }
                    break;
            }
        }
    }

    private static void InspectInvocationCallSites(
        CSharpCompilation compilation,
        SemanticModel semanticModel,
        InvocationExpressionSyntax invocation,
        TimelineScriptKind kind,
        ContractSymbols symbols,
        Dictionary<string, IMethodSymbol> discoveredHandlers,
        List<TimelineScriptDiagnostic> diagnostics,
        HashSet<(string FilePath, int Start, string Code)> seenLocations)
    {
        var method = ResolveMethodSymbol(semanticModel, invocation);
        if (method is null)
            return;

        var owner = method.ContainingType;
        if (owner is null)
            return;

        if (kind == TimelineScriptKind.Encounter)
        {
            var isEncounterPlan = SymbolEqualityComparer.Default.Equals(owner, symbols.EncounterPlanInterface);
            var isEncounterSensorBuilder = SymbolEqualityComparer.Default.Equals(owner, symbols.EncounterSensorBuilderInterface);
            var isEncounterContext = SymbolEqualityComparer.Default.Equals(owner, symbols.EncounterContextInterface);

            if (!isEncounterPlan && !isEncounterSensorBuilder && !isEncounterContext)
                return;

            // TLSC003: Observe 方法组检查。
            if (isEncounterSensorBuilder && method.Name == nameof(ITimelineEncounterSensorBuilder.Observe))
            {
                InspectMethodGroupArgument(compilation, semanticModel, invocation, method, discoveredHandlers, diagnostics, seenLocations);
                return;
            }

            // TLSC004: 校验副本感知脚本受控标识符与变量值参数为编译期非空常量。
            if (isEncounterPlan)
            {
                switch (method.Name)
                {
                    case nameof(ITimelineEncounterPlan.Phases):
                        ValidateStringParamsArray(invocation, method, "phaseIds", semanticModel, diagnostics, seenLocations);
                        break;

                    case nameof(ITimelineEncounterPlan.DeclareVariable):
                        ValidateConstantStringParameter(invocation, method, "name", semanticModel, diagnostics, seenLocations);
                        ValidateConstantStringParameter(invocation, method, "defaultValue", semanticModel, diagnostics, seenLocations);
                        ValidateOptionalConstantStringParamsArray(invocation, method, "allowedValues", semanticModel, diagnostics, seenLocations);
                        break;

                    case nameof(ITimelineEncounterPlan.DeclareFlag):
                    case nameof(ITimelineEncounterPlan.DeclareInt):
                        ValidateConstantStringParameter(invocation, method, "name", semanticModel, diagnostics, seenLocations);
                        break;

                    case nameof(ITimelineEncounterPlan.OnPhaseEnter):
                    case nameof(ITimelineEncounterPlan.OnBossCast):
                    case nameof(ITimelineEncounterPlan.OnStatusApplied):
                    case nameof(ITimelineEncounterPlan.OnCombatEvent):
                    case nameof(ITimelineEncounterPlan.OnPhaseFrame):
                        ValidateConstantStringParameter(invocation, method, "phaseId", semanticModel, diagnostics, seenLocations);
                        break;
                }
            }
            else if (isEncounterSensorBuilder)
            {
                if (method.Name == nameof(ITimelineEncounterSensorBuilder.SetVariable))
                {
                    ValidateConstantStringParameter(invocation, method, "variableName", semanticModel, diagnostics, seenLocations);
                    ValidateConstantStringParameter(invocation, method, "value", semanticModel, diagnostics, seenLocations);
                }
            }
            else if (isEncounterContext)
            {
                switch (method.Name)
                {
                    case nameof(ITimelineEncounterContext.GetVariable):
                    case nameof(ITimelineEncounterContext.GetFlag):
                    case nameof(ITimelineEncounterContext.SetFlag):
                    case nameof(ITimelineEncounterContext.GetInt):
                    case nameof(ITimelineEncounterContext.SetInt):
                        ValidateConstantStringParameter(invocation, method, "name", semanticModel, diagnostics, seenLocations);
                        break;

                    case nameof(ITimelineEncounterContext.SetVariable):
                        ValidateConstantStringParameter(invocation, method, "name", semanticModel, diagnostics, seenLocations);
                        ValidateConstantStringParameter(invocation, method, "value", semanticModel, diagnostics, seenLocations);
                        break;
                }
            }

            return;
        }

        var isJobPlan = SymbolEqualityComparer.Default.Equals(owner, symbols.JobPlanInterface);
        var isWatchBuilder = SymbolEqualityComparer.Default.Equals(owner, symbols.WatchBuilderInterface);
        var isConfirmBuilder = SymbolEqualityComparer.Default.Equals(owner, symbols.ConfirmBuilderInterface);
        var isJobContext = SymbolEqualityComparer.Default.Equals(owner, symbols.JobContextInterface);

        if (!isJobPlan && !isWatchBuilder && !isConfirmBuilder && !isJobContext)
            return;

        // TLSC003: Run / Poll 方法组检查。
        if (isWatchBuilder && method.Name is nameof(ITimelineWatchBuilder.Run) or nameof(ITimelineWatchBuilder.Poll))
        {
            InspectMethodGroupArgument(compilation, semanticModel, invocation, method, discoveredHandlers, diagnostics, seenLocations);
            return;
        }

        // TLSC004: 校验所有标识性字符串参数为编译期非空常量。
        if (isJobPlan)
        {
            switch (method.Name)
            {
                case nameof(ITimelineJobPlan.Phases):
                    ValidateStringParamsArray(invocation, method, "phaseIds", semanticModel, diagnostics, seenLocations);
                    break;

                case nameof(ITimelineJobPlan.DeclareFlag):
                case nameof(ITimelineJobPlan.DeclareInt):
                    ValidateConstantStringParameter(invocation, method, "name", semanticModel, diagnostics, seenLocations);
                    break;

                case nameof(ITimelineJobPlan.DeclareOption):
                    ValidateConstantStringParameter(invocation, method, "key", semanticModel, diagnostics, seenLocations);
                    ValidateConstantStringParameter(invocation, method, "label", semanticModel, diagnostics, seenLocations);
                    ValidateConstantStringParameterIfPresent(invocation, method, "description", semanticModel, diagnostics, seenLocations);
                    ValidateConstantStringParameter(invocation, method, "defaultValue", semanticModel, diagnostics, seenLocations);
                    ValidateStringParamsArray(invocation, method, "allowedValues", semanticModel, diagnostics, seenLocations);
                    break;

                case nameof(ITimelineJobPlan.AllowBurstWindow):
                case nameof(ITimelineJobPlan.HoldBurstWindow):
                case nameof(ITimelineJobPlan.OnPhaseEnter):
                case nameof(ITimelineJobPlan.AtPhaseTime):
                case nameof(ITimelineJobPlan.OnStatusApplied):
                case nameof(ITimelineJobPlan.OnBossCast):
                case nameof(ITimelineJobPlan.OnCombatEvent):
                case nameof(ITimelineJobPlan.OnPhaseFrame):
                    ValidateConstantStringParameter(invocation, method, "phaseId", semanticModel, diagnostics, seenLocations);
                    break;

                case nameof(ITimelineJobPlan.OnStatusRemoved):
                    ValidateConstantStringParameterIfPresent(invocation, method, "phaseId", semanticModel, diagnostics, seenLocations);
                    break;

                case nameof(ITimelineJobPlan.OnMechanic):
                    ValidateConstantStringParameterIfPresent(invocation, method, "phaseId", semanticModel, diagnostics, seenLocations);
                    ValidateConstantStringParameterIfPresent(invocation, method, "eventId", semanticModel, diagnostics, seenLocations);
                    break;
            }
        }
        else if (isWatchBuilder)
        {
            switch (method.Name)
            {
                case nameof(ITimelineWatchBuilder.UseCommand):
                    ValidateCommandCallIdentifiers(invocation, method, "commandName", semanticModel, diagnostics, seenLocations);
                    break;

                case nameof(ITimelineWatchBuilder.ApplyMutation):
                    ValidateConstantStringParameter(invocation, method, "mutationKey", semanticModel, diagnostics, seenLocations);
                    break;

                case nameof(ITimelineWatchBuilder.UseHotkey):
                    ValidateConstantStringParameter(invocation, method, "hotkeyKey", semanticModel, diagnostics, seenLocations);
                    break;
            }
        }
        else if (isConfirmBuilder && method.Name == nameof(ITimelineCommandConfirmBuilder.Confirm))
        {
            ValidateConstantStringParameter(invocation, method, "actionKey", semanticModel, diagnostics, seenLocations);
        }
        else if (isJobContext)
        {
            switch (method.Name)
            {
                case nameof(ITimelineJobContext.InvokeCommand):
                    ValidateCommandCallIdentifiers(invocation, method, "commandName", semanticModel, diagnostics, seenLocations);
                    break;

                case nameof(ITimelineJobContext.ApplyMutation):
                    ValidateConstantStringParameter(invocation, method, "mutationKey", semanticModel, diagnostics, seenLocations);
                    break;

                case nameof(ITimelineJobContext.InvokeHotkey):
                    ValidateConstantStringParameter(invocation, method, "hotkeyKey", semanticModel, diagnostics, seenLocations);
                    break;

                case nameof(ITimelineJobContext.TryGetFact):
                case nameof(ITimelineJobContext.GetFlag):
                case nameof(ITimelineJobContext.SetFlag):
                case nameof(ITimelineJobContext.GetInt):
                case nameof(ITimelineJobContext.SetInt):
                    ValidateConstantStringParameter(invocation, method, "name", semanticModel, diagnostics, seenLocations);
                    break;

                case nameof(ITimelineJobContext.GetOption):
                    ValidateConstantStringParameter(invocation, method, "key", semanticModel, diagnostics, seenLocations);
                    break;

                case nameof(ITimelineJobContext.GetOptionEquals):
                    ValidateConstantStringParameter(invocation, method, "key", semanticModel, diagnostics, seenLocations);
                    ValidateConstantStringParameter(invocation, method, "value", semanticModel, diagnostics, seenLocations);
                    break;
            }
        }
    }

    private static void InspectMethodGroupArgument(
        CSharpCompilation compilation,
        SemanticModel semanticModel,
        InvocationExpressionSyntax invocation,
        IMethodSymbol method,
        Dictionary<string, IMethodSymbol> discoveredHandlers,
        List<TimelineScriptDiagnostic> diagnostics,
        HashSet<(string FilePath, int Start, string Code)> seenLocations)
    {
        if (invocation.ArgumentList.Arguments.Count != 1)
            return;

        var argExpr = invocation.ArgumentList.Arguments[0].Expression;
        if (argExpr is not (IdentifierNameSyntax or MemberAccessExpressionSyntax))
        {
            Report(
                argExpr.GetLocation(),
                "TLSC003",
                $"{method.Name}(...) requires a method group declared in the timeline script assembly; inline lambdas, anonymous methods, and delegate creations are forbidden.",
                diagnostics,
                seenLocations);
            return;
        }

        var targetSymbol = semanticModel.GetSymbolInfo(argExpr).Symbol as IMethodSymbol;
        if (targetSymbol is null
            || !SymbolEqualityComparer.Default.Equals(targetSymbol.ContainingAssembly, compilation.Assembly)
            || targetSymbol.DeclaringSyntaxReferences.Length == 0)
        {
            Report(
                argExpr.GetLocation(),
                "TLSC003",
                $"{method.Name}(...) must reference a method declared inside the compiled timeline script assembly.",
                diagnostics,
                seenLocations);
            return;
        }

        var key = BuildHandlerKey(targetSymbol.OriginalDefinition);
        discoveredHandlers.TryAdd(key, targetSymbol.OriginalDefinition);
    }

    private static void ValidateCommandCallIdentifiers(
        InvocationExpressionSyntax invocation,
        IMethodSymbol method,
        string commandParamName,
        SemanticModel semanticModel,
        List<TimelineScriptDiagnostic> diagnostics,
        HashSet<(string FilePath, int Start, string Code)> seenLocations)
    {
        ValidateConstantStringParameter(invocation, method, commandParamName, semanticModel, diagnostics, seenLocations);
        ValidateConstantStringParameterIfPresent(invocation, method, "argName", semanticModel, diagnostics, seenLocations);

        var argsParamIndex = FindParameterIndex(method, "args");
        if (argsParamIndex < 0)
            return;

        foreach (var expr in EnumerateParamsElements(invocation, method, argsParamIndex))
        {
            if (expr is TupleExpressionSyntax tuple && tuple.Arguments.Count >= 1)
            {
                CheckConstantNonEmptyString(tuple.Arguments[0].Expression, "argName", semanticModel, diagnostics, seenLocations);
            }
            else
            {
                Report(
                    expr.GetLocation(),
                    "TLSC004",
                    "Command argument tuple names must be inline tuple literals with compile-time constant non-empty string names.",
                    diagnostics,
                    seenLocations);
            }
        }
    }

    private static void ValidateOptionalConstantStringParamsArray(
        InvocationExpressionSyntax invocation,
        IMethodSymbol method,
        string paramName,
        SemanticModel semanticModel,
        List<TimelineScriptDiagnostic> diagnostics,
        HashSet<(string FilePath, int Start, string Code)> seenLocations)
    {
        var paramIndex = FindParameterIndex(method, paramName);
        if (paramIndex < 0)
            return;

        foreach (var elem in EnumerateParamsElements(invocation, method, paramIndex))
            CheckConstantNonEmptyString(elem, paramName, semanticModel, diagnostics, seenLocations);
    }

    private static void ValidateStringParamsArray(
        InvocationExpressionSyntax invocation,
        IMethodSymbol method,
        string paramName,
        SemanticModel semanticModel,
        List<TimelineScriptDiagnostic> diagnostics,
        HashSet<(string FilePath, int Start, string Code)> seenLocations)
    {
        var paramIndex = FindParameterIndex(method, paramName);
        if (paramIndex < 0)
            return;

        var elements = EnumerateParamsElements(invocation, method, paramIndex).ToList();
        if (elements.Count == 0)
        {
            Report(
                invocation.GetLocation(),
                "TLSC004",
                $"{method.Name} requires at least one compile-time constant non-empty string.",
                diagnostics,
                seenLocations);
            return;
        }

        foreach (var elem in elements)
            CheckConstantNonEmptyString(elem, paramName, semanticModel, diagnostics, seenLocations);
    }

    private static void ValidateConstantStringParameterIfPresent(
        InvocationExpressionSyntax invocation,
        IMethodSymbol method,
        string paramName,
        SemanticModel semanticModel,
        List<TimelineScriptDiagnostic> diagnostics,
        HashSet<(string FilePath, int Start, string Code)> seenLocations)
    {
        if (FindParameterIndex(method, paramName) >= 0)
            ValidateConstantStringParameter(invocation, method, paramName, semanticModel, diagnostics, seenLocations);
    }

    private static void ValidateConstantStringParameter(
        InvocationExpressionSyntax invocation,
        IMethodSymbol method,
        string paramName,
        SemanticModel semanticModel,
        List<TimelineScriptDiagnostic> diagnostics,
        HashSet<(string FilePath, int Start, string Code)> seenLocations)
    {
        var argExpr = FindArgumentExpression(invocation, method, paramName);
        if (argExpr is null)
        {
            Report(
                invocation.GetLocation(),
                "TLSC004",
                $"Argument '{paramName}' on '{method.Name}' must be a compile-time constant non-empty string.",
                diagnostics,
                seenLocations);
            return;
        }

        CheckConstantNonEmptyString(argExpr, paramName, semanticModel, diagnostics, seenLocations);
    }

    private static void CheckConstantNonEmptyString(
        ExpressionSyntax expr,
        string paramName,
        SemanticModel semanticModel,
        List<TimelineScriptDiagnostic> diagnostics,
        HashSet<(string FilePath, int Start, string Code)> seenLocations)
    {
        var constant = semanticModel.GetConstantValue(expr);
        if (!constant.HasValue || constant.Value is not string s || string.IsNullOrWhiteSpace(s))
        {
            Report(
                expr.GetLocation(),
                "TLSC004",
                $"Identifier argument '{paramName}' must be a compile-time constant non-empty string.",
                diagnostics,
                seenLocations);
        }
    }

    private static TimelineHandlerStaticMetadata ExtractHandlerMetadata(
        CSharpCompilation compilation,
        string handlerKey,
        IMethodSymbol handlerSymbol,
        ContractSymbols symbols,
        IReadOnlyDictionary<string, string>? fullPathToRelativePath,
        CancellationToken cancellationToken)
    {
        var handlerDecl = handlerSymbol.DeclaringSyntaxReferences[0].GetSyntax(cancellationToken);
        var handlerSpan = ToSourceSpan(handlerDecl.GetLocation(), fullPathToRelativePath);

        var commands = new Dictionary<string, List<ExtractedCommandArg>>(StringComparer.Ordinal);
        var mutations = new HashSet<string>(StringComparer.Ordinal);
        var hotkeys = new HashSet<string>(StringComparer.Ordinal);
        var factsRead = new HashSet<string>(StringComparer.Ordinal);
        var flagsRead = new HashSet<string>(StringComparer.Ordinal);
        var flagsWritten = new HashSet<string>(StringComparer.Ordinal);
        var intsRead = new HashSet<string>(StringComparer.Ordinal);
        var intsWritten = new HashSet<string>(StringComparer.Ordinal);
        var flagsCleared = new HashSet<string>(StringComparer.Ordinal);
        var variablesRead = new HashSet<string>(StringComparer.Ordinal);
        var variablesWritten = new HashSet<ExtractedVariableWrite>();
        var optionsRead = new HashSet<string>(StringComparer.Ordinal);
        var callsHoldBurst = false;
        var callsReleaseBurst = false;

        var visited = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
        var queue = new Queue<IMethodSymbol>();
        visited.Add(handlerSymbol);
        queue.Enqueue(handlerSymbol);

        while (queue.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var currentMethod = queue.Dequeue();
            foreach (var syntaxRef in currentMethod.DeclaringSyntaxReferences)
            {
                var methodNode = syntaxRef.GetSyntax(cancellationToken);
                var semanticModel = compilation.GetSemanticModel(methodNode.SyntaxTree);

                // 遍历当前方法体及其内联 Lambda/匿名方法（跳过独立局部函数声明体，被调用或以委托引用时入队遍历）。
                foreach (var node in EnumerateBodyNodes(methodNode, includeAnonymousFunctions: true))
                {
                    if (node is InvocationExpressionSyntax invocation)
                    {
                        var called = ResolveMethodSymbol(semanticModel, invocation);
                        if (called is null)
                            continue;

                        if (SymbolEqualityComparer.Default.Equals(called.ContainingType, symbols.JobContextInterface)
                            || SymbolEqualityComparer.Default.Equals(called.ContainingType, symbols.EncounterContextInterface))
                        {
                            CollectContextEffect(
                                invocation,
                                called,
                                semanticModel,
                                symbols,
                                commands,
                                mutations,
                                hotkeys,
                                factsRead,
                                flagsRead,
                                flagsWritten,
                                flagsCleared,
                                intsRead,
                                intsWritten,
                                variablesRead,
                                variablesWritten,
                                optionsRead,
                                ref callsHoldBurst,
                                ref callsReleaseBurst);
                        }
                        else if (SymbolEqualityComparer.Default.Equals(called.ContainingAssembly, compilation.Assembly))
                        {
                            EnqueueLocalMethod(called, compilation.Assembly, visited, queue);
                        }
                    }
                    else if (node is ObjectCreationExpressionSyntax or ImplicitObjectCreationExpressionSyntax)
                    {
                        if (semanticModel.GetSymbolInfo(node, cancellationToken).Symbol is IMethodSymbol ctor)
                            EnqueueLocalMethod(ctor, compilation.Assembly, visited, queue);
                    }
                    else if (node is IdentifierNameSyntax or MemberAccessExpressionSyntax or MemberBindingExpressionSyntax)
                    {
                        var referenced = semanticModel.GetSymbolInfo(node, cancellationToken).Symbol;
                        if (referenced is IMethodSymbol methodRef && methodRef.MethodKind == MethodKind.LocalFunction)
                        {
                            EnqueueLocalMethod(methodRef, compilation.Assembly, visited, queue);
                        }
                        else if (referenced is IPropertySymbol propRef
                                 && SymbolEqualityComparer.Default.Equals(propRef.ContainingAssembly, compilation.Assembly))
                        {
                            if (propRef.GetMethod is not null)
                                EnqueueLocalMethod(propRef.GetMethod, compilation.Assembly, visited, queue);
                            if (propRef.SetMethod is not null)
                                EnqueueLocalMethod(propRef.SetMethod, compilation.Assembly, visited, queue);
                        }
                    }
                }
            }
        }

        var handlerModel = compilation.GetSemanticModel(handlerDecl.SyntaxTree);
        var onceGuardFlags = DetectOnceGuardFlags(handlerDecl, handlerModel, symbols, flagsCleared);

        var commandList = commands
            .OrderBy(static kv => kv.Key, StringComparer.Ordinal)
            .Select(static kv => new ExtractedCommandInvocation(
                kv.Key,
                kv.Value
                    .Distinct()
                    .OrderBy(static a => a.Name, StringComparer.Ordinal)
                    .ToArray()))
            .ToArray();

        var variableWriteList = variablesWritten
            .OrderBy(static v => v.Name, StringComparer.Ordinal)
            .ThenBy(static v => v.Value, StringComparer.Ordinal)
            .ToArray();

        var effects = new ExtractedHandlerEffects(
            commandList,
            SortSet(mutations),
            SortSet(hotkeys),
            SortSet(factsRead),
            SortSet(flagsRead),
            SortSet(flagsWritten),
            SortSet(intsRead),
            SortSet(intsWritten),
            callsHoldBurst,
            callsReleaseBurst,
            SortSet(onceGuardFlags),
            SortSet(flagsCleared),
            SortSet(variablesRead),
            variableWriteList,
            SortSet(optionsRead));

        return new TimelineHandlerStaticMetadata(handlerKey, handlerSpan, effects);
    }

    private static void EnqueueLocalMethod(
        IMethodSymbol method,
        IAssemblySymbol scriptAssembly,
        HashSet<IMethodSymbol> visited,
        Queue<IMethodSymbol> queue)
    {
        if (!SymbolEqualityComparer.Default.Equals(method.ContainingAssembly, scriptAssembly))
            return;

        var target = method.OriginalDefinition;
        if (target.DeclaringSyntaxReferences.Length > 0 && visited.Add(target))
            queue.Enqueue(target);
    }

    private static IEnumerable<SyntaxNode> EnumerateBodyNodes(SyntaxNode methodNode, bool includeAnonymousFunctions)
    {
        var stack = new Stack<SyntaxNode>();
        foreach (var child in methodNode.ChildNodes())
        {
            if (child is not LocalFunctionStatementSyntax)
                stack.Push(child);
        }

        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (current is LocalFunctionStatementSyntax)
                continue;
            if (!includeAnonymousFunctions && current is AnonymousFunctionExpressionSyntax)
                continue;

            yield return current;

            foreach (var child in current.ChildNodes())
                stack.Push(child);
        }
    }

    private static IEnumerable<InvocationExpressionSyntax> EnumerateInvocationsInMethodBody(SyntaxNode methodNode)
    {
        foreach (var node in EnumerateBodyNodes(methodNode, includeAnonymousFunctions: true))
        {
            if (node is InvocationExpressionSyntax inv)
                yield return inv;
        }
    }

    private static void CollectContextEffect(
        InvocationExpressionSyntax invocation,
        IMethodSymbol called,
        SemanticModel semanticModel,
        ContractSymbols symbols,
        Dictionary<string, List<ExtractedCommandArg>> commands,
        HashSet<string> mutations,
        HashSet<string> hotkeys,
        HashSet<string> factsRead,
        HashSet<string> flagsRead,
        HashSet<string> flagsWritten,
        HashSet<string> flagsCleared,
        HashSet<string> intsRead,
        HashSet<string> intsWritten,
        HashSet<string> variablesRead,
        HashSet<ExtractedVariableWrite> variablesWritten,
        HashSet<string> optionsRead,
        ref bool callsHoldBurst,
        ref bool callsReleaseBurst)
    {
        if (SymbolEqualityComparer.Default.Equals(called.ContainingType, symbols.EncounterContextInterface))
        {
            switch (called.Name)
            {
                case nameof(ITimelineEncounterContext.GetVariable):
                    if (TryGetConstantStringParam(invocation, called, "name", semanticModel, out var varR))
                        variablesRead.Add(varR);
                    break;

                case nameof(ITimelineEncounterContext.SetVariable):
                    if (TryGetConstantStringParam(invocation, called, "name", semanticModel, out var varW)
                        && TryGetConstantStringParam(invocation, called, "value", semanticModel, out var varVal))
                    {
                        variablesWritten.Add(new ExtractedVariableWrite(varW, varVal));
                    }
                    break;

                case nameof(ITimelineEncounterContext.GetFlag):
                    if (TryGetConstantStringParam(invocation, called, "name", semanticModel, out var encFlagR))
                        flagsRead.Add(encFlagR);
                    break;

                case nameof(ITimelineEncounterContext.SetFlag):
                    if (TryGetConstantStringParam(invocation, called, "name", semanticModel, out var encFlagW))
                    {
                        flagsWritten.Add(encFlagW);
                        var valueExpr = FindArgumentExpression(invocation, called, "value");
                        var constVal = valueExpr is not null ? semanticModel.GetConstantValue(valueExpr) : default;
                        if (!constVal.HasValue || constVal.Value is not true)
                            flagsCleared.Add(encFlagW);
                    }
                    break;

                case nameof(ITimelineEncounterContext.GetInt):
                    if (TryGetConstantStringParam(invocation, called, "name", semanticModel, out var encIntR))
                        intsRead.Add(encIntR);
                    break;

                case nameof(ITimelineEncounterContext.SetInt):
                    if (TryGetConstantStringParam(invocation, called, "name", semanticModel, out var encIntW))
                        intsWritten.Add(encIntW);
                    break;
            }
            return;
        }

        switch (called.Name)
        {
            case nameof(ITimelineJobContext.InvokeCommand):
            {
                if (!TryGetConstantStringParam(invocation, called, "commandName", semanticModel, out var cmdName))
                    return;

                if (!commands.TryGetValue(cmdName, out var argList))
                {
                    argList = [];
                    commands[cmdName] = argList;
                }

                if (TryGetConstantStringParam(invocation, called, "argName", semanticModel, out var singleArgName))
                {
                    var valExpr = FindArgumentExpression(invocation, called, "argValue");
                    argList.Add(ExtractArgInfo(singleArgName, valExpr, semanticModel, symbols));
                }

                var argsIdx = FindParameterIndex(called, "args");
                if (argsIdx >= 0)
                {
                    foreach (var elem in EnumerateParamsElements(invocation, called, argsIdx))
                    {
                        if (elem is TupleExpressionSyntax tuple && tuple.Arguments.Count >= 2)
                        {
                            var nameConst = semanticModel.GetConstantValue(tuple.Arguments[0].Expression);
                            if (nameConst.HasValue && nameConst.Value is string argName && !string.IsNullOrWhiteSpace(argName))
                                argList.Add(ExtractArgInfo(argName, tuple.Arguments[1].Expression, semanticModel, symbols));
                        }
                    }
                }
                break;
            }

            case nameof(ITimelineJobContext.ApplyMutation):
                if (TryGetConstantStringParam(invocation, called, "mutationKey", semanticModel, out var mut))
                    mutations.Add(mut);
                break;

            case nameof(ITimelineJobContext.InvokeHotkey):
                if (TryGetConstantStringParam(invocation, called, "hotkeyKey", semanticModel, out var hk))
                    hotkeys.Add(hk);
                break;

            case nameof(ITimelineJobContext.TryGetFact):
                if (TryGetConstantStringParam(invocation, called, "name", semanticModel, out var fact))
                    factsRead.Add(fact);
                break;

            case nameof(ITimelineJobContext.GetFlag):
                if (TryGetConstantStringParam(invocation, called, "name", semanticModel, out var flagR))
                    flagsRead.Add(flagR);
                break;

            case nameof(ITimelineJobContext.SetFlag):
                if (TryGetConstantStringParam(invocation, called, "name", semanticModel, out var flagW))
                {
                    flagsWritten.Add(flagW);
                    var valueExpr = FindArgumentExpression(invocation, called, "value");
                    var constVal = valueExpr is not null ? semanticModel.GetConstantValue(valueExpr) : default;
                    if (!constVal.HasValue || constVal.Value is not true)
                        flagsCleared.Add(flagW);
                }
                break;

            case nameof(ITimelineJobContext.GetInt):
                if (TryGetConstantStringParam(invocation, called, "name", semanticModel, out var intR))
                    intsRead.Add(intR);
                break;

            case nameof(ITimelineJobContext.SetInt):
                if (TryGetConstantStringParam(invocation, called, "name", semanticModel, out var intW))
                    intsWritten.Add(intW);
                break;

            case nameof(ITimelineJobContext.HoldBurst):
                callsHoldBurst = true;
                break;

            case nameof(ITimelineJobContext.ReleaseBurst):
                callsReleaseBurst = true;
                break;

            case nameof(ITimelineJobContext.GetOption):
            case nameof(ITimelineJobContext.GetOptionEquals):
                if (TryGetConstantStringParam(invocation, called, "key", semanticModel, out var optKey))
                    optionsRead.Add(optKey);
                break;
        }
    }

    private static HashSet<string> DetectOnceGuardFlags(
        SyntaxNode handlerDecl,
        SemanticModel semanticModel,
        ContractSymbols symbols,
        HashSet<string> flagsCleared)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        if (handlerDecl is not MethodDeclarationSyntax { Body: { } body })
            return result;

        var earlyReturnGuards = new HashSet<string>(StringComparer.Ordinal);
        var setTrueTopLevel = new HashSet<string>(StringComparer.Ordinal);
        var seenSideEffect = false;

        foreach (var stmt in body.Statements)
        {
            if (stmt is IfStatementSyntax ifStmt && ifStmt.Else is null)
            {
                if (!seenSideEffect
                    && IsSingleReturnStatement(ifStmt.Statement)
                    && TryExtractGetFlagCall(ifStmt.Condition, semanticModel, symbols, out var guardFlag)
                    && !flagsCleared.Contains(guardFlag))
                {
                    earlyReturnGuards.Add(guardFlag);
                    continue;
                }

                if (!seenSideEffect
                    && TryExtractNegatedGetFlagCall(ifStmt.Condition, semanticModel, symbols, out var negFlag)
                    && !flagsCleared.Contains(negFlag)
                    && BlockContainsUnconditionalSetFlagTrue(ifStmt.Statement, negFlag, semanticModel, symbols))
                {
                    result.Add(negFlag);
                }
            }

            if (stmt is ExpressionStatementSyntax exprStmt
                && TryExtractSetFlagTrueCall(exprStmt.Expression, semanticModel, symbols, out var setFlagName)
                && !flagsCleared.Contains(setFlagName))
            {
                setTrueTopLevel.Add(setFlagName);
                continue;
            }

            if (StatementHasActionSideEffect(stmt, semanticModel, symbols))
                seenSideEffect = true;
        }

        foreach (var flag in earlyReturnGuards)
        {
            if (setTrueTopLevel.Contains(flag))
                result.Add(flag);
        }

        return result;
    }

    private static bool IsSingleReturnStatement(StatementSyntax stmt)
        => stmt switch
        {
            ReturnStatementSyntax => true,
            BlockSyntax { Statements.Count: 1 } block => block.Statements[0] is ReturnStatementSyntax,
            _ => false,
        };

    private static bool BlockContainsUnconditionalSetFlagTrue(
        StatementSyntax stmt,
        string expectedFlag,
        SemanticModel semanticModel,
        ContractSymbols symbols)
    {
        if (stmt is ExpressionStatementSyntax singleExpr)
            return TryExtractSetFlagTrueCall(singleExpr.Expression, semanticModel, symbols, out var name)
                && string.Equals(name, expectedFlag, StringComparison.Ordinal);

        if (stmt is not BlockSyntax block)
            return false;

        foreach (var inner in block.Statements)
        {
            if (inner is ExpressionStatementSyntax exprStmt
                && TryExtractSetFlagTrueCall(exprStmt.Expression, semanticModel, symbols, out var name)
                && string.Equals(name, expectedFlag, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool StatementHasActionSideEffect(
        StatementSyntax stmt,
        SemanticModel semanticModel,
        ContractSymbols symbols)
    {
        foreach (var inv in EnumerateInvocationsInMethodBody(stmt))
        {
            var called = ResolveMethodSymbol(semanticModel, inv);
            if (called is null)
                continue;

            if (SymbolEqualityComparer.Default.Equals(called.ContainingType, symbols.JobContextInterface))
            {
                if (called.Name is nameof(ITimelineJobContext.InvokeCommand)
                    or nameof(ITimelineJobContext.ApplyMutation)
                    or nameof(ITimelineJobContext.InvokeHotkey)
                    or nameof(ITimelineJobContext.HoldBurst)
                    or nameof(ITimelineJobContext.ReleaseBurst)
                    or nameof(ITimelineJobContext.SuspendAutoTarget)
                    or nameof(ITimelineJobContext.ResumeAutoTarget)
                    or nameof(ITimelineJobContext.SetTargetSelectorPriority)
                    or nameof(ITimelineJobContext.RequestTarget)
                    or nameof(ITimelineJobContext.FaceAway)
                    or nameof(ITimelineJobContext.StopFaceAway)
                    or nameof(ITimelineJobContext.Notify)
                    or nameof(ITimelineJobContext.SetTurretPrePosition)
                    or nameof(ITimelineJobContext.ClearTurretPrePosition)
                    or nameof(ITimelineJobContext.SetTurretHoldPolicy)
                    or nameof(ITimelineJobContext.GrantMobilityLease)
                    or nameof(ITimelineJobContext.RevokeMobilityLease)
                    or nameof(ITimelineJobContext.SetPreferredAmAllies)
                    or nameof(ITimelineJobContext.SetTargetSwitchPolicy)
                    or nameof(ITimelineJobContext.ReserveTrueNorth)
                    or nameof(ITimelineJobContext.PlanTrueNorthWindow)
                    or nameof(ITimelineJobContext.SetTrueNorthPolicy))
                {
                    return true;
                }
            }
            else if (SymbolEqualityComparer.Default.Equals(called.ContainingType, symbols.EncounterContextInterface))
            {
                if (called.Name is nameof(ITimelineEncounterContext.SetVariable))
                    return true;
            }
            else if (called.ContainingType is not null && !IsPureBclNamespace(called.ContainingType.ContainingNamespace))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsPureBclNamespace(INamespaceSymbol? nsSymbol)
    {
        if (nsSymbol is null || nsSymbol.IsGlobalNamespace)
            return false;

        var ns = nsSymbol.ToDisplayString();
        if (string.Equals(ns, "System", StringComparison.Ordinal))
            return true;

        if (!ns.StartsWith("System.", StringComparison.Ordinal))
            return false;

        return !ns.StartsWith("System.IO", StringComparison.Ordinal)
               && !ns.StartsWith("System.Net", StringComparison.Ordinal)
               && !ns.StartsWith("System.Diagnostics", StringComparison.Ordinal)
               && !ns.StartsWith("System.Threading", StringComparison.Ordinal);
    }

    private static bool TryExtractNegatedGetFlagCall(
        ExpressionSyntax expr,
        SemanticModel semanticModel,
        ContractSymbols symbols,
        out string flagName)
    {
        flagName = string.Empty;
        while (expr is ParenthesizedExpressionSyntax paren)
            expr = paren.Expression;

        if (expr is not PrefixUnaryExpressionSyntax prefix || prefix.Kind() != SyntaxKind.LogicalNotExpression)
            return false;

        return TryExtractGetFlagCall(prefix.Operand, semanticModel, symbols, out flagName);
    }

    private static bool TryExtractGetFlagCall(
        ExpressionSyntax expr,
        SemanticModel semanticModel,
        ContractSymbols symbols,
        out string flagName)
    {
        flagName = string.Empty;
        while (expr is ParenthesizedExpressionSyntax paren)
            expr = paren.Expression;

        if (expr is not InvocationExpressionSyntax inv)
            return false;

        var called = ResolveMethodSymbol(semanticModel, inv);
        if (called is null
            || (!SymbolEqualityComparer.Default.Equals(called.ContainingType, symbols.JobContextInterface)
                && !SymbolEqualityComparer.Default.Equals(called.ContainingType, symbols.EncounterContextInterface))
            || !string.Equals(called.Name, nameof(ITimelineJobContext.GetFlag), StringComparison.Ordinal))
        {
            return false;
        }

        return TryGetConstantStringParam(inv, called, "name", semanticModel, out flagName);
    }

    private static bool TryExtractSetFlagTrueCall(
        ExpressionSyntax expr,
        SemanticModel semanticModel,
        ContractSymbols symbols,
        out string flagName)
    {
        flagName = string.Empty;
        while (expr is ParenthesizedExpressionSyntax paren)
            expr = paren.Expression;

        if (expr is not InvocationExpressionSyntax inv)
            return false;

        var called = ResolveMethodSymbol(semanticModel, inv);
        if (called is null
            || (!SymbolEqualityComparer.Default.Equals(called.ContainingType, symbols.JobContextInterface)
                && !SymbolEqualityComparer.Default.Equals(called.ContainingType, symbols.EncounterContextInterface))
            || !string.Equals(called.Name, nameof(ITimelineJobContext.SetFlag), StringComparison.Ordinal))
        {
            return false;
        }

        if (!TryGetConstantStringParam(inv, called, "name", semanticModel, out flagName))
            return false;

        var valueExpr = FindArgumentExpression(inv, called, "value");
        var constVal = valueExpr is not null ? semanticModel.GetConstantValue(valueExpr) : default;
        return constVal.HasValue && constVal.Value is true;
    }

    private static ExtractedCommandArg ExtractArgInfo(
        string argName,
        ExpressionSyntax? valueExpr,
        SemanticModel semanticModel,
        ContractSymbols symbols)
    {
        if (valueExpr is InvocationExpressionSyntax inv)
        {
            var m = ResolveMethodSymbol(semanticModel, inv);
            if (m is not null && SymbolEqualityComparer.Default.Equals(m.ContainingType, symbols.TimelineValueType))
            {
                TimelineValueKind? kind = m.Name switch
                {
                    nameof(TimelineValue.FromBool) => TimelineValueKind.Bool,
                    nameof(TimelineValue.FromInt64) => TimelineValueKind.Int64,
                    nameof(TimelineValue.FromFiniteDouble) => TimelineValueKind.FiniteDouble,
                    nameof(TimelineValue.FromUtf8String) => TimelineValueKind.Utf8String,
                    nameof(TimelineValue.FromDurationMs) => TimelineValueKind.DurationMs,
                    _ => null,
                };

                string? display = null;
                if (inv.ArgumentList.Arguments.Count == 1)
                {
                    var constVal = semanticModel.GetConstantValue(inv.ArgumentList.Arguments[0].Expression);
                    if (constVal.HasValue && constVal.Value is not null)
                    {
                        display = constVal.Value switch
                        {
                            bool b => b ? "true" : "false",
                            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
                            _ => constVal.Value.ToString(),
                        };
                    }
                }

                return new ExtractedCommandArg(argName, kind, display);
            }
        }

        return new ExtractedCommandArg(argName);
    }

    private static bool TryGetConstantStringParam(
        InvocationExpressionSyntax invocation,
        IMethodSymbol method,
        string paramName,
        SemanticModel semanticModel,
        out string value)
    {
        value = string.Empty;
        var expr = FindArgumentExpression(invocation, method, paramName);
        if (expr is null)
            return false;

        var c = semanticModel.GetConstantValue(expr);
        if (!c.HasValue || c.Value is not string s || string.IsNullOrWhiteSpace(s))
            return false;

        value = s;
        return true;
    }

    private static ExpressionSyntax? FindArgumentExpression(
        InvocationExpressionSyntax invocation,
        IMethodSymbol method,
        string paramName)
    {
        var paramIndex = FindParameterIndex(method, paramName);
        if (paramIndex < 0)
            return null;

        var args = invocation.ArgumentList.Arguments;
        for (var i = 0; i < args.Count; i++)
        {
            if (args[i].NameColon is { } nc && string.Equals(nc.Name.Identifier.ValueText, paramName, StringComparison.Ordinal))
                return args[i].Expression;
        }

        if (paramIndex < args.Count && args[paramIndex].NameColon is null)
            return args[paramIndex].Expression;

        return null;
    }

    private static IEnumerable<ExpressionSyntax> EnumerateParamsElements(
        InvocationExpressionSyntax invocation,
        IMethodSymbol method,
        int paramsParamIndex)
    {
        var args = invocation.ArgumentList.Arguments;
        var paramName = method.Parameters[paramsParamIndex].Name;

        for (var i = 0; i < args.Count; i++)
        {
            if (args[i].NameColon is { } nc)
            {
                if (string.Equals(nc.Name.Identifier.ValueText, paramName, StringComparison.Ordinal))
                {
                    foreach (var elem in UnwrapCollectionOrSingle(args[i].Expression))
                        yield return elem;
                    yield break;
                }
            }
        }

        if (paramsParamIndex == args.Count - 1 && args[paramsParamIndex].NameColon is null)
        {
            var single = args[paramsParamIndex].Expression;
            if (single is ArrayCreationExpressionSyntax or ImplicitArrayCreationExpressionSyntax or CollectionExpressionSyntax)
            {
                foreach (var elem in UnwrapCollectionOrSingle(single))
                    yield return elem;
                yield break;
            }
        }

        for (var i = paramsParamIndex; i < args.Count; i++)
        {
            if (args[i].NameColon is null)
                yield return args[i].Expression;
        }
    }

    private static IEnumerable<ExpressionSyntax> UnwrapCollectionOrSingle(ExpressionSyntax expr)
    {
        switch (expr)
        {
            case ArrayCreationExpressionSyntax { Initializer: { } init }:
                foreach (var e in init.Expressions)
                    yield return e;
                break;

            case ImplicitArrayCreationExpressionSyntax { Initializer: { } init }:
                foreach (var e in init.Expressions)
                    yield return e;
                break;

            case CollectionExpressionSyntax coll:
                foreach (var elem in coll.Elements)
                {
                    if (elem is ExpressionElementSyntax exprElem)
                        yield return exprElem.Expression;
                    else
                        yield return expr; // 无法静态展开（如 spread），交由外层报错。
                }
                break;

            default:
                yield return expr;
                break;
        }
    }

    private static int FindParameterIndex(IMethodSymbol method, string paramName)
    {
        for (var i = 0; i < method.Parameters.Length; i++)
        {
            if (string.Equals(method.Parameters[i].Name, paramName, StringComparison.Ordinal))
                return i;
        }
        return -1;
    }

    private static IMethodSymbol? ResolveMethodSymbol(SemanticModel semanticModel, InvocationExpressionSyntax invocation)
    {
        var info = semanticModel.GetSymbolInfo(invocation);
        if (info.Symbol is IMethodSymbol method)
            return method;
        if (info.CandidateSymbols.Length == 1 && info.CandidateSymbols[0] is IMethodSymbol candidate)
            return candidate;
        return null;
    }

    private static TimelineSourceSpan ToSourceSpan(
        Location location,
        IReadOnlyDictionary<string, string>? fullPathToRelativePath)
    {
        var lineSpan = location.GetLineSpan();
        var rawPath = string.IsNullOrEmpty(lineSpan.Path) ? "<script>" : lineSpan.Path;
        var relPath = fullPathToRelativePath is not null && fullPathToRelativePath.TryGetValue(rawPath, out var mapped)
            ? mapped
            : rawPath.Replace('\\', '/');
        var startLine = lineSpan.StartLinePosition.Line + 1;
        var endLine = Math.Max(startLine, lineSpan.EndLinePosition.Line + 1);
        return new TimelineSourceSpan(relPath, startLine, endLine);
    }

    private static string[] SortSet(HashSet<string> set)
    {
        if (set.Count == 0)
            return [];
        var arr = set.ToArray();
        Array.Sort(arr, StringComparer.Ordinal);
        return arr;
    }

    private static void Report(
        Location location,
        string code,
        string message,
        List<TimelineScriptDiagnostic> diagnostics,
        HashSet<(string FilePath, int Start, string Code)> seenLocations)
    {
        var lineSpan = location.GetLineSpan();
        var filePath = string.IsNullOrEmpty(lineSpan.Path) ? "<script>" : lineSpan.Path;
        var start = location.SourceSpan.Start;
        if (!seenLocations.Add((filePath, start, code)))
            return;

        var line = lineSpan.StartLinePosition.Line + 1;
        var col = lineSpan.StartLinePosition.Character + 1;
        diagnostics.Add(new TimelineScriptDiagnostic(TimelineScriptDiagnosticSeverity.Error, code, message, filePath, line, col));
    }

    private sealed record ContractSymbols(
        INamedTypeSymbol? JobScriptInterface,
        IMethodSymbol? ConfigureMethod,
        INamedTypeSymbol? JobPlanInterface,
        INamedTypeSymbol? WatchBuilderInterface,
        INamedTypeSymbol? ConfirmBuilderInterface,
        INamedTypeSymbol? JobContextInterface,
        INamedTypeSymbol? EncounterScriptInterface,
        IMethodSymbol? EncounterConfigureMethod,
        INamedTypeSymbol? EncounterPlanInterface,
        INamedTypeSymbol? EncounterSensorBuilderInterface,
        INamedTypeSymbol? EncounterContextInterface,
        INamedTypeSymbol? TimelineValueType)
    {
        public static ContractSymbols Resolve(CSharpCompilation compilation)
        {
            var jobScript = compilation.GetTypeByMetadataName(typeof(ITimelineJobScript).FullName!);
            var configure = jobScript?.GetMembers(nameof(ITimelineJobScript.Configure)).OfType<IMethodSymbol>().FirstOrDefault();
            var encounterScript = compilation.GetTypeByMetadataName(typeof(ITimelineEncounterScript).FullName!);
            var encounterConfigure = encounterScript?.GetMembers(nameof(ITimelineEncounterScript.Configure)).OfType<IMethodSymbol>().FirstOrDefault();
            return new ContractSymbols(
                jobScript,
                configure,
                compilation.GetTypeByMetadataName(typeof(ITimelineJobPlan).FullName!),
                compilation.GetTypeByMetadataName(typeof(ITimelineWatchBuilder).FullName!),
                compilation.GetTypeByMetadataName(typeof(ITimelineCommandConfirmBuilder).FullName!),
                compilation.GetTypeByMetadataName(typeof(ITimelineJobContext).FullName!),
                encounterScript,
                encounterConfigure,
                compilation.GetTypeByMetadataName(typeof(ITimelineEncounterPlan).FullName!),
                compilation.GetTypeByMetadataName(typeof(ITimelineEncounterSensorBuilder).FullName!),
                compilation.GetTypeByMetadataName(typeof(ITimelineEncounterContext).FullName!),
                compilation.GetTypeByMetadataName(typeof(TimelineValue).FullName!));
        }
    }
}
