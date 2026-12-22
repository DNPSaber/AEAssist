using System;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace AEAssist4.Analyzers;

/// <summary>
/// AEAS0014：宿主架构与边界不变量编译期门禁，整合自原 <c>StaticInvariantsTests</c>：
/// 1. 禁止所有生产程序集按路径加载程序集（<c>AssemblyLoadContext.LoadFromAssemblyPath</c>、<c>Assembly.LoadFrom</c>、<c>Assembly.LoadFile</c>）；
/// 2. <c>AEAssist4</c> 中 <c>FFXIVClientStructs</c> 引用限定在 <c>Framework/MemApi/</c>（特例须显式 <c>[SuppressMessage]</c>）；
/// 3. <c>AEAssist4</c> 中 <c>GetIpcSubscriber</c> 仅允许在 <c>BossModRebornIpc</c> 或 <c>Framework/MemApi/</c>（如 <c>MemApiNavigation</c>）IPC 网关中调用；
/// 4. <c>AEAssist4.ImGuiEx</c> 中返回 <c>*Scope</c> 的方法在 <c>ImGui.Begin/Push*</c> 与 <c>return new *Scope(...)</c> 之间的语句须包进带清理与裸 <c>throw;</c> 的 <c>try/catch</c>；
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

    // 明确登记尚未接线的宿主偏好键，防止无意新增悬空枚举项。
    private static readonly ImmutableHashSet<string> AllowlistedUnwiredPreferences = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "AllowMovementActions",
        "TargetSwitchDelayMs");

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        title: "Host boundary invariant violation",
        messageFormat: "{0}",
        category: "Architecture",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Enforces assembly loading, FFXIVClientStructs isolation, centralized IPC subscription, ImGuiEx Scope exception safety, and HostPreferenceKey runtime wiring.",
        customTags: new[] { WellKnownDiagnosticTags.CompilationEnd });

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
        var assemblyName = compilation.AssemblyName;
        var isCoreAssembly = string.Equals(assemblyName, CoreAssemblyName, StringComparison.Ordinal);
        var isImGuiExAssembly = string.Equals(assemblyName, ImGuiExAssemblyName, StringComparison.Ordinal);

        var assemblyType = compilation.GetTypeByMetadataName(AssemblyTypeFqn);
        var alcType = compilation.GetTypeByMetadataName(AssemblyLoadContextTypeFqn);

        // 规则 1（全部生产程序集）与规则 3（仅 AEAssist4）共用 InvocationExpression 回调。
        if (assemblyType is not null || alcType is not null || isCoreAssembly)
        {
            context.RegisterSyntaxNodeAction(
                ctx => AnalyzeInvocation(ctx, assemblyType, alcType, isCoreAssembly),
                SyntaxKind.InvocationExpression);
        }

        if (isCoreAssembly)
        {
            // 规则 2：FFXIVClientStructs 限定在 Framework/MemApi/。
            context.RegisterSyntaxNodeAction(
                AnalyzeClientStructsIdentifier,
                SyntaxKind.IdentifierName);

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
                        SyntaxKind.SimpleMemberAccessExpression);

                    context.RegisterCompilationEndAction(
                        ctx => ReportUnwiredHostPreferences(ctx, enumMembers, referencedKeys));
                }
            }
        }

        if (isImGuiExAssembly)
        {
            // 规则 4：AEAssist4.ImGuiEx 的 Scope 工厂异常安全检查。
            context.RegisterSyntaxNodeAction(
                AnalyzeImGuiExScopeMethod,
                SyntaxKind.MethodDeclaration);
        }
    }

    private static void AnalyzeInvocation(
        SyntaxNodeAnalysisContext context,
        INamedTypeSymbol? assemblyType,
        INamedTypeSymbol? alcType,
        bool isCoreAssembly)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        var methodName = ExtractInvokedMethodName(invocation.Expression);
        if (methodName.Length == 0)
            return;

        // 规则 3：集中式 IPC 订阅检查。
        if (isCoreAssembly && string.Equals(methodName, "GetIpcSubscriber", StringComparison.Ordinal))
        {
            if (!IsAllowedIpcGateway(context))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    Rule,
                    invocation.GetLocation(),
                    "GetIpcSubscriber must only be called in BossModRebornIpc (src/AEAssist4/Modules/CombatRoutine/Scheduling/BossModRebornIpc.cs) or a Framework/MemApi/ IPC gateway (e.g., MemApiNavigation.cs)."));
            }

            return;
        }

        // 规则 1：禁用按路径加载程序集。
        var isLoadFromAssemblyPath = string.Equals(methodName, "LoadFromAssemblyPath", StringComparison.Ordinal);
        var isAssemblyPathLoad = string.Equals(methodName, "LoadFrom", StringComparison.Ordinal)
            || string.Equals(methodName, "LoadFile", StringComparison.Ordinal);
        if (!isLoadFromAssemblyPath && !isAssemblyPathLoad)
            return;

        if (context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol is not IMethodSymbol methodSymbol)
            return;

        var containingType = methodSymbol.ContainingType;
        if (containingType is null)
            return;

        if (isLoadFromAssemblyPath && alcType is not null && IsOrDerivedFrom(containingType, alcType))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rule,
                invocation.GetLocation(),
                "Forbidden AssemblyLoadContext.LoadFromAssemblyPath call; use LoadFromStream to avoid locking DLL files on disk."));
        }
        else if (isAssemblyPathLoad && assemblyType is not null && SymbolEqualityComparer.Default.Equals(containingType, assemblyType))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rule,
                invocation.GetLocation(),
                $"Forbidden Assembly.{methodSymbol.Name} call; use LoadFromStream to avoid path-based assembly loads."));
        }
    }

    private static void AnalyzeClientStructsIdentifier(SyntaxNodeAnalysisContext context)
    {
        var id = (IdentifierNameSyntax)context.Node;
        if (!string.Equals(id.Identifier.ValueText, "FFXIVClientStructs", StringComparison.Ordinal))
            return;

        if (IsInsideFrameworkMemApi(id.SyntaxTree.FilePath))
            return;

        var symbol = context.SemanticModel.GetSymbolInfo(id, context.CancellationToken).Symbol;
        if (symbol is not INamespaceSymbol { Name: "FFXIVClientStructs", ContainingNamespace.IsGlobalNamespace: true })
            return;

        context.ReportDiagnostic(Diagnostic.Create(
            Rule,
            id.GetLocation(),
            "FFXIVClientStructs reference outside src/AEAssist4/Framework/MemApi/ is forbidden (use IMemApiXxx or add an explicit [SuppressMessage] justification)."));
    }

    private static void RecordHostPreferenceKeyAccess(
        SyntaxNodeAnalysisContext context,
        INamedTypeSymbol hostPrefType,
        ImmutableHashSet<string> enumMembers,
        ConcurrentDictionary<string, byte> referencedKeys)
    {
        var memberAccess = (MemberAccessExpressionSyntax)context.Node;
        var memberName = memberAccess.Name.Identifier.ValueText;
        if (!enumMembers.Contains(memberName))
            return;

        if (IsRotationPanelOrUiStore(context))
            return;

        var symbol = context.SemanticModel.GetSymbolInfo(memberAccess, context.CancellationToken).Symbol;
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
                    Rule,
                    Location.None,
                    $"HostPreferenceKey.{member} has no runtime reference in AEAssist4 (excluding RotationPanel / RotationUiStore)."));
            }
        }
    }

    private static void AnalyzeImGuiExScopeMethod(SyntaxNodeAnalysisContext context)
    {
        var method = (MethodDeclarationSyntax)context.Node;
        if (method.Body is null)
            return;

        var returnsScope = method.Body.Statements
            .OfType<ReturnStatementSyntax>()
            .FirstOrDefault(r => r.Expression is ObjectCreationExpressionSyntax oc
                && oc.Type.ToString().EndsWith("Scope", StringComparison.Ordinal));
        if (returnsScope is null)
            return;

        var statements = method.Body.Statements;
        var returnIndex = statements.IndexOf(returnsScope);

        var beginOrPushIndex = -1;
        for (var i = 0; i < returnIndex; i++)
        {
            if (ContainsImGuiBeginOrPush(statements[i]))
            {
                beginOrPushIndex = i;
                break;
            }
        }

        if (beginOrPushIndex < 0)
            return;

        // Begin/Push 后若紧接着就是 return new Scope(...)，中间没有会抛异常的逻辑；否则必须包进 try/catch 清理再重抛。
        for (var i = beginOrPushIndex + 1; i < returnIndex; i++)
        {
            var stmt = statements[i];
            if (stmt is not TryStatementSyntax tryStmt || !HasImGuiCleanupAndRethrow(tryStmt))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    Rule,
                    stmt.GetLocation(),
                    $"Method '{method.Identifier.ValueText}' executes unguarded statement between ImGui.Begin/Push and return new Scope(...)."));
            }
        }
    }

    private static bool ContainsImGuiBeginOrPush(StatementSyntax statement) =>
        statement.DescendantNodesAndSelf()
            .OfType<InvocationExpressionSyntax>()
            .Any(inv => inv.Expression is MemberAccessExpressionSyntax ma
                && string.Equals(ma.Expression.ToString(), "ImGui", StringComparison.Ordinal)
                && (ma.Name.Identifier.ValueText.StartsWith("Begin", StringComparison.Ordinal)
                    || ma.Name.Identifier.ValueText.StartsWith("Push", StringComparison.Ordinal)));

    private static bool HasImGuiCleanupAndRethrow(TryStatementSyntax tryStmt)
    {
        foreach (var catchClause in tryStmt.Catches)
        {
            if (catchClause.Block is null)
                continue;

            var hasImGuiCleanup = catchClause.Block.DescendantNodes()
                .OfType<InvocationExpressionSyntax>()
                .Any(inv => inv.Expression is MemberAccessExpressionSyntax ma
                    && string.Equals(ma.Expression.ToString(), "ImGui", StringComparison.Ordinal)
                    && (ma.Name.Identifier.ValueText.StartsWith("End", StringComparison.Ordinal)
                        || ma.Name.Identifier.ValueText.StartsWith("Pop", StringComparison.Ordinal)));

            var hasRethrow = catchClause.Block.Statements.OfType<ThrowStatementSyntax>().Any(t => t.Expression is null);
            if (hasImGuiCleanup && hasRethrow)
                return true;
        }

        return false;
    }

    private static bool IsInsideFrameworkMemApi(string? filePath)
    {
        if (string.IsNullOrEmpty(filePath))
            return false;

        var normalized = filePath!.Replace('\\', '/');
        return normalized.IndexOf("/Framework/MemApi/", StringComparison.OrdinalIgnoreCase) >= 0
            || normalized.StartsWith("Framework/MemApi/", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsAllowedIpcGateway(SyntaxNodeAnalysisContext context)
    {
        if (IsBossModRebornIpc(context))
            return true;

        var filePath = context.Node.SyntaxTree.FilePath;
        if (IsInsideFrameworkMemApi(filePath))
            return true;

        var currentType = context.ContainingSymbol as INamedTypeSymbol ?? context.ContainingSymbol?.ContainingType;
        for (var type = currentType; type is not null; type = type.ContainingType)
        {
            if (string.Equals(type.Name, "MemApiNavigation", StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static bool IsBossModRebornIpc(SyntaxNodeAnalysisContext context)
    {
        var filePath = context.Node.SyntaxTree.FilePath;
        if (!string.IsNullOrEmpty(filePath))
        {
            var normalized = filePath.Replace('\\', '/');
            if (normalized.EndsWith("/BossModRebornIpc.cs", StringComparison.OrdinalIgnoreCase)
                || string.Equals(normalized, "BossModRebornIpc.cs", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        var currentType = context.ContainingSymbol as INamedTypeSymbol ?? context.ContainingSymbol?.ContainingType;
        for (var type = currentType; type is not null; type = type.ContainingType)
        {
            if (string.Equals(type.Name, "BossModRebornIpc", StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static bool IsRotationPanelOrUiStore(SyntaxNodeAnalysisContext context)
    {
        var filePath = context.Node.SyntaxTree.FilePath;
        if (!string.IsNullOrEmpty(filePath))
        {
            var normalized = filePath.Replace('\\', '/');
            var lastSlash = normalized.LastIndexOf('/');
            var fileName = lastSlash >= 0 ? normalized.Substring(lastSlash + 1) : normalized;
            if (string.Equals(fileName, "RotationPanel.cs", StringComparison.OrdinalIgnoreCase)
                || string.Equals(fileName, "RotationUiStore.cs", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        var currentType = context.ContainingSymbol as INamedTypeSymbol ?? context.ContainingSymbol?.ContainingType;
        for (var type = currentType; type is not null; type = type.ContainingType)
        {
            if (string.Equals(type.Name, "RotationPanel", StringComparison.Ordinal)
                || string.Equals(type.Name, "RotationUiStore", StringComparison.Ordinal))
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

    private static string ExtractInvokedMethodName(ExpressionSyntax expr) => expr switch
    {
        MemberAccessExpressionSyntax ma => ma.Name.Identifier.ValueText,
        IdentifierNameSyntax id => id.Identifier.ValueText,
        GenericNameSyntax gen => gen.Identifier.ValueText,
        MemberBindingExpressionSyntax mb => mb.Name.Identifier.ValueText,
        _ => string.Empty,
    };
}
