using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace AEAssist4.Analyzers;

/// <summary>
/// AEAS0014：宿主架构与边界不变量编译期门禁，整合自原 <c>StaticInvariantsTests</c>：
/// 1. 禁止所有生产程序集按路径加载程序集（<c>AssemblyLoadContext.LoadFromAssemblyPath</c>、<c>Assembly.LoadFrom</c>、<c>Assembly.LoadFile</c>、<c>Assembly.UnsafeLoadFrom</c>，含方法组）；
/// 2. <c>AEAssist4</c> 中 <c>FFXIVClientStructs</c> 引用限定在 <c>Framework/MemApi/</c>（含 <c>global using</c> 穿透检测，特例须显式 <c>[SuppressMessage]</c>）；
/// 3. <c>AEAssist4</c> 中 <c>IDalamudPluginInterface.GetIpcSubscriber</c> 仅允许在 <c>Framework/MemApi/</c> IPC 网关中调用；
/// 4. <c>AEAssist4.ImGuiEx</c> 中返回 <c>*Scope</c> 的方法在 <c>ImGui.Begin/Push*</c> 与 <c>return new(...) / new *Scope(...)</c> 之间的语句须包进带对应清理与裸 <c>throw;</c> 的无条件 broad <c>try/catch</c>；
/// 5. 编译 <c>AEAssist4</c> 时校验每个 <c>HostPreferenceKey</c> 枚举项（白名单除外）均在 <c>RotationPanel</c>/<c>RotationUiStore</c> 之外有运行时引用。
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class HostBoundaryInvariantsAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "AEAS0014";

    private const string CoreAssemblyName = "AEAssist4";
    private const string ImGuiExAssemblyName = "AEAssist4.ImGuiEx";
    private const string AssemblyTypeFqn = "System.Reflection.Assembly";
    private const string AssemblyLoadContextTypeFqn = "System.Runtime.Loader.AssemblyLoadContext";
    private const string HostPreferenceKeyTypeFqn = "AEAssist4.CombatRoutine.Contracts.HostPreferenceKey";
    private const string PluginInterfaceTypeFqn = "Dalamud.Plugin.IDalamudPluginInterface";
    private const string SystemExceptionTypeFqn = "System.Exception";
    private const string ImGuiTypeFqn = "Dalamud.Bindings.ImGui.ImGui";
    private const string ImGuiPTypeFqn = "Dalamud.Bindings.ImGui.ImGuiP";
    private const string ImDrawListPtrTypeFqn = "Dalamud.Bindings.ImGui.ImDrawListPtr";
    private const string ImPlotTypeFqn = "Dalamud.Bindings.ImPlot.ImPlot";

    // 明确登记尚未接线的宿主偏好键，防止无意新增悬空枚举项。
    private static readonly ImmutableHashSet<string> AllowlistedUnwiredPreferences = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "AllowMovementActions",
        "TargetSwitchDelayMs");

    private static readonly ImmutableHashSet<string> AssemblyLoadMethodNames = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "LoadFromAssemblyPath",
        "LoadFrom",
        "LoadFile",
        "UnsafeLoadFrom");

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        title: "Host boundary invariant violation",
        messageFormat: "{0}",
        category: "Architecture",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Enforces assembly loading, FFXIVClientStructs isolation, centralized IPC subscription, and ImGuiEx Scope exception safety.");

    private static readonly DiagnosticDescriptor CompilationEndRule = new(
        DiagnosticId,
        title: "Host preference key wiring invariant violation",
        messageFormat: "{0}",
        category: "Architecture",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Enforces that every HostPreferenceKey enum member has a runtime reference in AEAssist4 outside RotationPanel/RotationUiStore.",
        customTags: new[] { WellKnownDiagnosticTags.CompilationEnd });

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
        => ImmutableArray.Create(Rule, CompilationEndRule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(OnCompilationStart);
    }

    private static void OnCompilationStart(CompilationStartAnalysisContext context)
    {
        var compilation = context.Compilation;
        var assemblyName = compilation.AssemblyName;
        var isCoreAssembly = string.Equals(assemblyName, CoreAssemblyName, StringComparison.Ordinal);
        var isImGuiExAssembly = string.Equals(assemblyName, ImGuiExAssemblyName, StringComparison.Ordinal);

        var assemblyType = compilation.GetTypeByMetadataName(AssemblyTypeFqn);
        var alcType = compilation.GetTypeByMetadataName(AssemblyLoadContextTypeFqn);
        var pluginInterfaceType = isCoreAssembly ? compilation.GetTypeByMetadataName(PluginInterfaceTypeFqn) : null;

        // 规则 1（全部生产程序集）与规则 3（仅 AEAssist4 且解析到 IDalamudPluginInterface）
        if (assemblyType is not null || alcType is not null || pluginInterfaceType is not null)
        {
            context.RegisterSyntaxNodeAction(
                ctx => AnalyzeInvocation(ctx, assemblyType, alcType, pluginInterfaceType),
                SyntaxKind.InvocationExpression);
            context.RegisterSyntaxNodeAction(
                ctx => AnalyzeAssemblyLoadMethodGroup(ctx, assemblyType, alcType),
                SyntaxKind.SimpleMemberAccessExpression,
                SyntaxKind.MemberBindingExpression,
                SyntaxKind.IdentifierName);
        }

        if (isCoreAssembly)
        {
            context.RegisterSyntaxNodeAction(AnalyzeSingletonDereference, SyntaxKind.PointerMemberAccessExpression);
            // 规则 2：FFXIVClientStructs 限定在 Framework/MemApi/（含 global using 穿透检测）。
            var hasClientStructs = HasRootNamespace(compilation.GlobalNamespace, "FFXIVClientStructs");
            if (hasClientStructs)
            {
                context.RegisterSyntaxNodeAction(
                    AnalyzeClientStructsReference,
                    SyntaxKind.IdentifierName,
                    SyntaxKind.GenericName);
            }

            // 规则 5：HostPreferenceKey 运行时接线检查。
            var hostPrefType = compilation.GetTypeByMetadataName(HostPreferenceKeyTypeFqn);
            if (hostPrefType is { TypeKind: TypeKind.Enum })
            {
                var enumMembers = hostPrefType.GetMembers()
                    .OfType<IFieldSymbol>()
                    .Where(f => f.HasConstantValue && !string.IsNullOrEmpty(f.Name))
                    .Select(f => f.Name)
                    .ToImmutableHashSet(StringComparer.Ordinal);

                if (enumMembers.Count > 0)
                {
                    var referencedKeys = new ConcurrentDictionary<string, byte>(StringComparer.Ordinal);

                    context.RegisterSyntaxNodeAction(
                        ctx => RecordHostPreferenceKeyAccess(ctx, hostPrefType, enumMembers, referencedKeys),
                        SyntaxKind.SimpleMemberAccessExpression,
                        SyntaxKind.IdentifierName);

                    context.RegisterCompilationEndAction(
                        ctx => ReportUnwiredHostPreferences(ctx, enumMembers, referencedKeys));
                }
            }
        }

        if (isImGuiExAssembly)
        {
            // 规则 4：AEAssist4.ImGuiEx 的 Scope 工厂异常安全检查。
            var scopeSymbols = new ImGuiScopeSymbols(compilation);
            if (scopeSymbols.HasAnyImGuiType)
            {
                context.RegisterSyntaxNodeAction(
                    ctx => AnalyzeImGuiExScopeMethod(ctx, scopeSymbols),
                    SyntaxKind.MethodDeclaration);
            }
        }
    }

    private static void AnalyzeSingletonDereference(SyntaxNodeAnalysisContext context)
    {
        var access = (MemberAccessExpressionSyntax)context.Node;
        ExpressionSyntax receiver = access.Expression;
        while (receiver is ParenthesizedExpressionSyntax parens)
            receiver = parens.Expression;
        if (receiver is not InvocationExpressionSyntax call || call.ArgumentList.Arguments.Count != 0)
            return;

        if (context.SemanticModel.GetSymbolInfo(call, context.CancellationToken).Symbol is IMethodSymbol
            { Name: "Instance", ReturnType: IPointerTypeSymbol, IsStatic: true })
        {
            context.ReportDiagnostic(Diagnostic.Create(Rule, access.GetLocation(),
                "Store the Instance() pointer in a local and null-check it before dereferencing."));
        }
    }

    private static bool HasRootNamespace(INamespaceSymbol root, string name)
    {
        foreach (var child in root.GetNamespaceMembers())
        {
            if (string.Equals(child.Name, name, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static void AnalyzeInvocation(
        SyntaxNodeAnalysisContext context,
        INamedTypeSymbol? assemblyType,
        INamedTypeSymbol? alcType,
        INamedTypeSymbol? pluginInterfaceType)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        var methodName = AnalyzerHelpers.ExtractInvokedName(invocation.Expression);
        if (methodName is null)
            return;

        // 规则 3：集中式 IPC 订阅检查（语义校验 IDalamudPluginInterface）。
        if (pluginInterfaceType is not null && string.Equals(methodName, "GetIpcSubscriber", StringComparison.Ordinal))
        {
            var info = context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken);
            if ((info.Symbol ?? info.CandidateSymbols.FirstOrDefault()) is IMethodSymbol ipcMethod
                && ipcMethod.ContainingType is { } ipcOwner
                && IsOrImplements(ipcOwner, pluginInterfaceType)
                && !IsAllowedIpcGateway(context))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    Rule,
                    invocation.GetLocation(),
                    "IDalamudPluginInterface.GetIpcSubscriber must only be called in a Framework/MemApi/ IPC gateway (e.g., MemApiNavigation.cs)."));
            }

            return;
        }

        // 规则 1：禁用按路径加载程序集。
        if (!AssemblyLoadMethodNames.Contains(methodName))
            return;

        var loadInfo = context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken);
        if ((loadInfo.Symbol ?? loadInfo.CandidateSymbols.FirstOrDefault()) is not IMethodSymbol methodSymbol)
            return;

        ReportIfForbiddenAssemblyLoad(context, invocation.GetLocation(), methodSymbol, assemblyType, alcType);
    }

    private static void AnalyzeAssemblyLoadMethodGroup(
        SyntaxNodeAnalysisContext context,
        INamedTypeSymbol? assemblyType,
        INamedTypeSymbol? alcType)
    {
        if (assemblyType is null && alcType is null)
            return;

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

        var methodName = node switch
        {
            MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
            MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
            IdentifierNameSyntax ident => ident.Identifier.ValueText,
            _ => null,
        };
        if (methodName is null || !AssemblyLoadMethodNames.Contains(methodName))
            return;

        if (AnalyzerHelpers.IsInsideCref(node)
            || AnalyzerHelpers.IsInsideNameOf(node, context.SemanticModel, context.CancellationToken))
            return;

        var info = context.SemanticModel.GetSymbolInfo(node, context.CancellationToken);
        if ((info.Symbol ?? info.CandidateSymbols.FirstOrDefault()) is not IMethodSymbol methodSymbol)
            return;

        ReportIfForbiddenAssemblyLoad(context, node.GetLocation(), methodSymbol, assemblyType, alcType);
    }

    private static void ReportIfForbiddenAssemblyLoad(
        SyntaxNodeAnalysisContext context,
        Location location,
        IMethodSymbol methodSymbol,
        INamedTypeSymbol? assemblyType,
        INamedTypeSymbol? alcType)
    {
        var containingType = methodSymbol.ContainingType;
        if (containingType is null)
            return;

        var isLoadFromAssemblyPath = string.Equals(methodSymbol.Name, "LoadFromAssemblyPath", StringComparison.Ordinal);
        if (isLoadFromAssemblyPath && alcType is not null && IsOrDerivedFrom(containingType, alcType))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rule,
                location,
                "Forbidden AssemblyLoadContext.LoadFromAssemblyPath call; use LoadFromStream to avoid locking DLL files on disk."));
        }
        else if (!isLoadFromAssemblyPath
            && AssemblyLoadMethodNames.Contains(methodSymbol.Name)
            && assemblyType is not null
            && SymbolEqualityComparer.Default.Equals(containingType, assemblyType))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rule,
                location,
                $"Forbidden Assembly.{methodSymbol.Name} call; use LoadFromStream to avoid path-based assembly loads."));
        }
    }

    private static void AnalyzeClientStructsReference(SyntaxNodeAnalysisContext context)
    {
        var node = (SimpleNameSyntax)context.Node;
        if (IsInsideFrameworkMemApi(node.SyntaxTree.FilePath))
            return;

        // 对成员访问右侧（非命名空间根）、标签/参数名跳过重复检测。
        if (node.Parent is NameColonSyntax)
            return;

        // 若是显式 `FFXIVClientStructs.X.Y`，在根标识符上报告一次即可，避免整条限定名逐段重复告警。
        if (node.Parent is MemberAccessExpressionSyntax ma && ma.Name == node)
            return;
        if (node.Parent is QualifiedNameSyntax q && q.Right == node)
            return;

        var isExplicitRoot = string.Equals(node.Identifier.ValueText, "FFXIVClientStructs", StringComparison.Ordinal);
        var info = context.SemanticModel.GetSymbolInfo(node, context.CancellationToken);
        var symbol = info.Symbol ?? info.CandidateSymbols.FirstOrDefault();
        if (symbol is null)
            return;

        if (isExplicitRoot && symbol is INamespaceSymbol { Name: "FFXIVClientStructs", ContainingNamespace.IsGlobalNamespace: true })
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rule,
                node.GetLocation(),
                "FFXIVClientStructs reference outside src/AEAssist4/Framework/MemApi/ is forbidden (use IMemApiXxx or add an explicit [SuppressMessage] justification)."));
            return;
        }

        // 捕获通过 `global using FFXIVClientStructs...` 在 MemApi 之外裸引用的类型或成员。
        var ns = symbol is INamespaceSymbol nsSym ? nsSym : symbol.ContainingNamespace;
        if (symbol is not INamespaceSymbol && AnalyzerHelpers.IsNamespaceOrChild(ns, "FFXIVClientStructs"))
        {
            if (IsPartOfExplicitClientStructsChain(node) || FileHasLocalClientStructsUsing(node.SyntaxTree))
                return;

            context.ReportDiagnostic(Diagnostic.Create(
                Rule,
                node.GetLocation(),
                "FFXIVClientStructs reference outside src/AEAssist4/Framework/MemApi/ is forbidden (use IMemApiXxx or add an explicit [SuppressMessage] justification)."));
        }
    }

    private static bool IsPartOfExplicitClientStructsChain(SimpleNameSyntax node)
    {
        SyntaxNode current = node;
        while (current.Parent is MemberAccessExpressionSyntax or QualifiedNameSyntax)
            current = current.Parent;

        var leftmost = current switch
        {
            MemberAccessExpressionSyntax ma => GetLeftmostIdentifier(ma.Expression),
            QualifiedNameSyntax q => GetLeftmostIdentifier(q.Left),
            _ => null,
        };
        return leftmost is not null && string.Equals(leftmost.Identifier.ValueText, "FFXIVClientStructs", StringComparison.Ordinal);
    }

    private static IdentifierNameSyntax? GetLeftmostIdentifier(SyntaxNode node)
    {
        var current = node;
        while (true)
        {
            switch (current)
            {
                case IdentifierNameSyntax id:
                    return id;
                case MemberAccessExpressionSyntax ma:
                    current = ma.Expression;
                    break;
                case QualifiedNameSyntax q:
                    current = q.Left;
                    break;
                default:
                    return null;
            }
        }
    }

    private static bool FileHasLocalClientStructsUsing(SyntaxTree tree)
    {
        if (!tree.TryGetRoot(out var root) || root is not CompilationUnitSyntax unit)
            return false;

        foreach (var usingDir in unit.Usings)
        {
            if (!usingDir.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword)
                && usingDir.Name is not null
                && string.Equals(GetLeftmostIdentifier(usingDir.Name)?.Identifier.ValueText, "FFXIVClientStructs", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static void RecordHostPreferenceKeyAccess(
        SyntaxNodeAnalysisContext context,
        INamedTypeSymbol hostPrefType,
        ImmutableHashSet<string> enumMembers,
        ConcurrentDictionary<string, byte> referencedKeys)
    {
        var node = context.Node;
        string memberName;
        if (node is MemberAccessExpressionSyntax memberAccess)
        {
            memberName = memberAccess.Name.Identifier.ValueText;
        }
        else if (node is IdentifierNameSyntax ident)
        {
            if ((ident.Parent is MemberAccessExpressionSyntax ma && ma.Name == ident)
                || (ident.Parent is QualifiedNameSyntax q && q.Right == ident)
                || ident.Parent is NameColonSyntax)
            {
                return;
            }

            memberName = ident.Identifier.ValueText;
        }
        else
        {
            return;
        }

        if (!enumMembers.Contains(memberName))
            return;

        if (AnalyzerHelpers.IsInsideCref(node)
            || AnalyzerHelpers.IsInsideNameOf(node, context.SemanticModel, context.CancellationToken))
            return;

        if (IsRotationPanelOrUiStore(context))
            return;

        var symbol = context.SemanticModel.GetSymbolInfo(node, context.CancellationToken).Symbol;
        if (symbol is IFieldSymbol { HasConstantValue: true } field
            && SymbolEqualityComparer.Default.Equals(field.ContainingType, hostPrefType))
        {
            referencedKeys.TryAdd(field.Name, 0);
        }
    }

    private static void ReportUnwiredHostPreferences(
        CompilationAnalysisContext context,
        ImmutableHashSet<string> enumMembers,
        ConcurrentDictionary<string, byte> referencedKeys)
    {
        foreach (var member in enumMembers.OrderBy(static m => m, StringComparer.Ordinal))
        {
            if (AllowlistedUnwiredPreferences.Contains(member))
                continue;

            if (!referencedKeys.ContainsKey(member))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    CompilationEndRule,
                    Location.None,
                    $"HostPreferenceKey.{member} has no runtime reference in AEAssist4 (excluding RotationPanel / RotationUiStore)."));
            }
        }
    }

    private static void AnalyzeImGuiExScopeMethod(SyntaxNodeAnalysisContext context, ImGuiScopeSymbols symbols)
    {
        var method = (MethodDeclarationSyntax)context.Node;
        if (method.Body is null)
            return;

        var methodSymbol = context.SemanticModel.GetDeclaredSymbol(method, context.CancellationToken);
        if (methodSymbol is null || !methodSymbol.ReturnType.Name.EndsWith("Scope", StringComparison.Ordinal))
            return;

        ScanScopeBlock(context, method, method.Body, symbols);
    }

    private static void ScanScopeBlock(
        SyntaxNodeAnalysisContext context,
        MethodDeclarationSyntax method,
        BlockSyntax block,
        ImGuiScopeSymbols symbols)
    {
        var statements = block.Statements;
        var ct = context.CancellationToken;

        var openedKinds = ImGuiOpenKinds.None;
        var seenOpen = false;
        var seenReturnAfterOpen = false;
        var firstReturnIndex = -1;

        for (var i = 0; i < statements.Count; i++)
        {
            if (IsScopeReturnStatement(statements[i], out _))
            {
                firstReturnIndex = i;
                break;
            }
        }

        if (firstReturnIndex >= 0)
        {
            for (var i = 0; i < firstReturnIndex; i++)
            {
                var kinds = CollectOpenedImGuiKinds(statements[i], context.SemanticModel, symbols, ct);
                if (kinds != ImGuiOpenKinds.None)
                {
                    openedKinds |= kinds;
                    seenOpen = true;
                    // 若开栈语句本身是 try，则其内部逻辑已受该 try 保护，检查后续语句是否另行开栈即可。
                    for (var j = i + 1; j < firstReturnIndex; j++)
                    {
                        var stmt = statements[j];
                        if (stmt is not TryStatementSyntax tryStmt
                            || !HasBroadImGuiCleanupAndRethrow(tryStmt, openedKinds, context.SemanticModel, symbols, ct))
                        {
                            context.ReportDiagnostic(Diagnostic.Create(
                                Rule,
                                stmt.GetLocation(),
                                $"Method '{method.Identifier.ValueText}' executes unguarded statement between ImGui Begin/Push and return Scope."));
                        }
                    }

                    seenReturnAfterOpen = true;
                    break;
                }
            }
        }

        // 递归检查嵌套语句块（if/else/using/try/switch），覆盖嵌套与多返回路径。
        for (var i = 0; i < statements.Count; i++)
        {
            if (seenOpen && seenReturnAfterOpen && i < firstReturnIndex)
                continue;

            switch (statements[i])
            {
                case BlockSyntax nestedBlock:
                    ScanScopeBlock(context, method, nestedBlock, symbols);
                    break;
                case IfStatementSyntax ifStmt:
                    ScanScopeChild(context, method, ifStmt.Statement, symbols);
                    if (ifStmt.Else is not null)
                        ScanScopeChild(context, method, ifStmt.Else.Statement, symbols);
                    break;
                case UsingStatementSyntax usingStmt:
                    ScanScopeChild(context, method, usingStmt.Statement, symbols);
                    break;
                case SwitchStatementSyntax switchStmt:
                    foreach (var section in switchStmt.Sections)
                    {
                        var sectionKinds = ImGuiOpenKinds.None;
                        var retIdx = -1;
                        for (var s = 0; s < section.Statements.Count; s++)
                        {
                            if (IsScopeReturnStatement(section.Statements[s], out _))
                            {
                                retIdx = s;
                                break;
                            }
                        }

                        if (retIdx >= 0)
                        {
                            for (var s = 0; s < retIdx; s++)
                            {
                                var k = CollectOpenedImGuiKinds(section.Statements[s], context.SemanticModel, symbols, ct);
                                if (k != ImGuiOpenKinds.None)
                                {
                                    sectionKinds |= k;
                                    for (var j = s + 1; j < retIdx; j++)
                                    {
                                        var st = section.Statements[j];
                                        if (st is not TryStatementSyntax t
                                            || !HasBroadImGuiCleanupAndRethrow(t, sectionKinds, context.SemanticModel, symbols, ct))
                                        {
                                            context.ReportDiagnostic(Diagnostic.Create(
                                                Rule,
                                                st.GetLocation(),
                                                $"Method '{method.Identifier.ValueText}' executes unguarded statement between ImGui Begin/Push and return Scope."));
                                        }
                                    }

                                    break;
                                }
                            }
                        }
                    }

                    break;
                case TryStatementSyntax tryStmt:
                    // 若 try { Begin(); DoWork(); return new(...); } 没有保护 return 之前的逻辑，同样检查其内部。
                    var tryKinds = CollectOpenedImGuiKinds(tryStmt.Block, context.SemanticModel, symbols, ct);
                    var hasDirectReturn = tryStmt.Block.Statements.Any(s => IsScopeReturnStatement(s, out _));
                    if (tryKinds != ImGuiOpenKinds.None
                        && hasDirectReturn
                        && !HasBroadImGuiCleanupAndRethrow(tryStmt, tryKinds, context.SemanticModel, symbols, ct))
                    {
                        context.ReportDiagnostic(Diagnostic.Create(
                            Rule,
                            tryStmt.GetLocation(),
                            $"Method '{method.Identifier.ValueText}' returns Scope from a try block containing ImGui Begin/Push without matching cleanup and bare rethrow."));
                    }

                    break;
            }
        }
    }

    private static void ScanScopeChild(
        SyntaxNodeAnalysisContext context,
        MethodDeclarationSyntax method,
        StatementSyntax statement,
        ImGuiScopeSymbols symbols)
    {
        if (statement is BlockSyntax block)
            ScanScopeBlock(context, method, block, symbols);
    }

    private static bool IsScopeReturnStatement(StatementSyntax statement, out ExpressionSyntax? creationExpr)
    {
        creationExpr = null;
        if (statement is not ReturnStatementSyntax { Expression: { } expr })
            return false;

        var unwrapped = AnalyzerHelpers.UnwrapExpression(expr);
        if (unwrapped is ObjectCreationExpressionSyntax oc && oc.Type.ToString().EndsWith("Scope", StringComparison.Ordinal))
        {
            creationExpr = oc;
            return true;
        }

        if (unwrapped is ImplicitObjectCreationExpressionSyntax ioc)
        {
            creationExpr = ioc;
            return true;
        }

        return false;
    }

    private static ImGuiOpenKinds CollectOpenedImGuiKinds(
        SyntaxNode root,
        SemanticModel semanticModel,
        ImGuiScopeSymbols symbols,
        CancellationToken ct)
    {
        var kinds = ImGuiOpenKinds.None;
        CollectOpenedImGuiKindsCore(root, semanticModel, symbols, ct, ref kinds);
        return kinds;
    }

    private static void CollectOpenedImGuiKindsCore(
        SyntaxNode node,
        SemanticModel semanticModel,
        ImGuiScopeSymbols symbols,
        CancellationToken ct,
        ref ImGuiOpenKinds kinds)
    {
        if (node is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax)
            return;

        if (node is InvocationExpressionSyntax inv)
        {
            var name = AnalyzerHelpers.ExtractInvokedName(inv.Expression);
            if (name is not null && AnalyzerHelpers.AllImGuiPairedCallNames.Contains(name))
            {
                var info = semanticModel.GetSymbolInfo(inv, ct);
                if ((info.Symbol ?? info.CandidateSymbols.FirstOrDefault()) is IMethodSymbol method
                    && method.ContainingType is { } owner
                    && symbols.TryGetOpenKind(owner, method.Name, out var kind))
                {
                    kinds |= kind;
                }
            }
        }

        foreach (var child in node.ChildNodes())
            CollectOpenedImGuiKindsCore(child, semanticModel, symbols, ct, ref kinds);
    }

    private static bool HasBroadImGuiCleanupAndRethrow(
        TryStatementSyntax tryStmt,
        ImGuiOpenKinds openedKinds,
        SemanticModel semanticModel,
        ImGuiScopeSymbols symbols,
        CancellationToken ct)
    {
        foreach (var catchClause in tryStmt.Catches)
        {
            if (catchClause.Block is null || catchClause.Filter is not null)
                continue;

            var isBroad = catchClause.Declaration is null
                || (semanticModel.GetTypeInfo(catchClause.Declaration.Type, ct).Type is INamedTypeSymbol catchType
                    && symbols.IsSystemException(catchType));
            if (!isBroad)
                continue;

            var cleanupKinds = CollectCleanupImGuiKinds(catchClause.Block, semanticModel, symbols, ct);
            var hasMatchingCleanup = (cleanupKinds & openedKinds) == openedKinds;
            if (hasMatchingCleanup && BlockHasTopLevelOrUnconditionalBareRethrow(catchClause.Block))
                return true;
        }

        return false;
    }

    private static ImGuiOpenKinds CollectCleanupImGuiKinds(
        SyntaxNode root,
        SemanticModel semanticModel,
        ImGuiScopeSymbols symbols,
        CancellationToken ct)
    {
        var kinds = ImGuiOpenKinds.None;
        CollectCleanupImGuiKindsCore(root, semanticModel, symbols, ct, ref kinds);
        return kinds;
    }

    private static void CollectCleanupImGuiKindsCore(
        SyntaxNode node,
        SemanticModel semanticModel,
        ImGuiScopeSymbols symbols,
        CancellationToken ct,
        ref ImGuiOpenKinds kinds)
    {
        if (node is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax)
            return;

        if (node is InvocationExpressionSyntax inv)
        {
            var name = AnalyzerHelpers.ExtractInvokedName(inv.Expression);
            if (name is not null && AnalyzerHelpers.AllImGuiPairedCallNames.Contains(name))
            {
                var info = semanticModel.GetSymbolInfo(inv, ct);
                if ((info.Symbol ?? info.CandidateSymbols.FirstOrDefault()) is IMethodSymbol method
                    && method.ContainingType is { } owner
                    && symbols.TryGetCleanupKind(owner, method.Name, out var kind))
                {
                    kinds |= kind;
                }
            }
        }

        foreach (var child in node.ChildNodes())
            CollectCleanupImGuiKindsCore(child, semanticModel, symbols, ct, ref kinds);
    }

    private static bool BlockHasTopLevelOrUnconditionalBareRethrow(BlockSyntax block)
    {
        foreach (var stmt in block.Statements)
        {
            if (stmt is ThrowStatementSyntax { Expression: null })
                return true;
            if (stmt is BlockSyntax nested && BlockHasTopLevelOrUnconditionalBareRethrow(nested))
                return true;
        }

        return false;
    }

    private static bool IsInsideFrameworkMemApi(string? filePath)
    {
        if (string.IsNullOrEmpty(filePath))
            return false;

        var normalized = filePath!.Replace('\\', '/');
        if (normalized.IndexOf("/test/", StringComparison.OrdinalIgnoreCase) >= 0
            || normalized.IndexOf("/tests/", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return false;
        }

        return normalized.IndexOf("/src/AEAssist4/Framework/MemApi/", StringComparison.OrdinalIgnoreCase) >= 0
            || normalized.StartsWith("src/AEAssist4/Framework/MemApi/", StringComparison.OrdinalIgnoreCase)
            || normalized.StartsWith("Framework/MemApi/", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsAllowedIpcGateway(SyntaxNodeAnalysisContext context)
        => IsInsideFrameworkMemApi(context.Node.SyntaxTree.FilePath);

    private static bool IsRotationPanelOrUiStore(SyntaxNodeAnalysisContext context)
    {
        var filePath = context.Node.SyntaxTree.FilePath;
        if (!string.IsNullOrEmpty(filePath))
        {
            var normalized = filePath!.Replace('\\', '/');
            if (normalized.EndsWith("/Modules/CombatRoutine/Ui/RotationUiStore.cs", StringComparison.OrdinalIgnoreCase)
                || normalized.EndsWith("/Modules/CombatRoutine/RotationPanel.cs", StringComparison.OrdinalIgnoreCase)
                || (normalized.IndexOf("/Modules/CombatRoutine/RotationPanel.", StringComparison.OrdinalIgnoreCase) >= 0
                    && normalized.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        var currentType = context.ContainingSymbol as INamedTypeSymbol ?? context.ContainingSymbol?.ContainingType;
        for (var type = currentType; type is not null; type = type.ContainingType)
        {
            if (string.Equals(type.Name, "RotationPanel", StringComparison.Ordinal)
                && AnalyzerHelpers.IsExactNamespace(type.ContainingNamespace, "AEAssist4", "CombatRoutine"))
            {
                return true;
            }

            if (string.Equals(type.Name, "RotationUiStore", StringComparison.Ordinal)
                && (AnalyzerHelpers.IsExactNamespace(type.ContainingNamespace, "AEAssist4", "CombatRoutine")
                    || AnalyzerHelpers.IsExactNamespace(type.ContainingNamespace, "AEAssist4", "CombatRoutine", "Ui")))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsOrDerivedFrom(INamedTypeSymbol type, INamedTypeSymbol baseType)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, baseType))
                return true;
        }

        return false;
    }

    private static bool IsOrImplements(INamedTypeSymbol type, INamedTypeSymbol targetInterface)
    {
        var cmp = SymbolEqualityComparer.Default;
        if (cmp.Equals(type.OriginalDefinition, targetInterface))
            return true;

        foreach (var iface in type.AllInterfaces)
        {
            if (cmp.Equals(iface.OriginalDefinition, targetInterface))
                return true;
        }

        return false;
    }

    [Flags]
    private enum ImGuiOpenKinds
    {
        None = 0,
        BeginEnd = 1 << 0,
        PushPop = 1 << 1,
        Tree = 1 << 2,
        Indent = 1 << 3,
        Channels = 1 << 4,
    }

    private sealed class ImGuiScopeSymbols
    {
        private readonly INamedTypeSymbol? _imGui;
        private readonly INamedTypeSymbol? _imGuiP;
        private readonly INamedTypeSymbol? _imDrawListPtr;
        private readonly INamedTypeSymbol? _imPlot;
        private readonly INamedTypeSymbol? _exception;

        public ImGuiScopeSymbols(Compilation compilation)
        {
            _imGui = compilation.GetTypeByMetadataName(ImGuiTypeFqn);
            _imGuiP = compilation.GetTypeByMetadataName(ImGuiPTypeFqn);
            _imDrawListPtr = compilation.GetTypeByMetadataName(ImDrawListPtrTypeFqn);
            _imPlot = compilation.GetTypeByMetadataName(ImPlotTypeFqn);
            _exception = compilation.GetTypeByMetadataName(SystemExceptionTypeFqn);
        }

        public bool HasAnyImGuiType =>
            _imGui is not null || _imGuiP is not null || _imDrawListPtr is not null || _imPlot is not null;

        public bool IsSystemException(INamedTypeSymbol type)
            => _exception is not null && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _exception);

        private bool IsImGuiFamily(INamedTypeSymbol owner)
        {
            var cmp = SymbolEqualityComparer.Default;
            return cmp.Equals(owner, _imGui)
                || cmp.Equals(owner, _imGuiP)
                || cmp.Equals(owner, _imDrawListPtr)
                || cmp.Equals(owner, _imPlot);
        }

        public bool TryGetOpenKind(INamedTypeSymbol owner, string methodName, out ImGuiOpenKinds kind)
        {
            kind = ImGuiOpenKinds.None;
            if (!IsImGuiFamily(owner))
                return false;

            if (methodName.StartsWith("Begin", StringComparison.Ordinal))
            {
                kind = ImGuiOpenKinds.BeginEnd;
                return true;
            }

            if (methodName.StartsWith("Push", StringComparison.Ordinal))
            {
                kind = ImGuiOpenKinds.PushPop;
                return true;
            }

            if (methodName is "TreeNode" or "TreeNodeEx" or "TreeNodeBehavior" or "TreePush")
            {
                kind = ImGuiOpenKinds.Tree;
                return true;
            }

            if (methodName == "Indent")
            {
                kind = ImGuiOpenKinds.Indent;
                return true;
            }

            if (methodName == "ChannelsSplit")
            {
                kind = ImGuiOpenKinds.Channels;
                return true;
            }

            return false;
        }

        public bool TryGetCleanupKind(INamedTypeSymbol owner, string methodName, out ImGuiOpenKinds kind)
        {
            kind = ImGuiOpenKinds.None;
            if (!IsImGuiFamily(owner))
                return false;

            if (methodName.StartsWith("End", StringComparison.Ordinal))
            {
                kind = ImGuiOpenKinds.BeginEnd;
                return true;
            }

            if (methodName.StartsWith("Pop", StringComparison.Ordinal))
            {
                kind = ImGuiOpenKinds.PushPop;
                return true;
            }

            if (methodName == "TreePop")
            {
                kind = ImGuiOpenKinds.Tree;
                return true;
            }

            if (methodName == "Unindent")
            {
                kind = ImGuiOpenKinds.Indent;
                return true;
            }

            if (methodName == "ChannelsMerge")
            {
                kind = ImGuiOpenKinds.Channels;
                return true;
            }

            return false;
        }
    }
}
