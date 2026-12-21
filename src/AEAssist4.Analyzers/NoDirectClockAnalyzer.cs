using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace AEAssist4.Analyzers;

/// <summary>
/// AEAS0008：禁止在 Core 与生产 ACR 中直接获取系统或高精度时间，帧内用 <c>frame.Header.SampledAtMs</c>，帧外用 <c>IClock</c>。
/// 禁用 <c>Environment.TickCount*</c>、<c>DateTime*</c>（含 <c>Today</c>）、<c>Stopwatch</c>（含 <c>GetElapsedTime</c>）与 <c>TimeProvider.System</c>；
/// 放行 <c>AEAssist4.Loader</c> 程序集与 <c>Clock</c> 实现本身，墙上 UTC 等明确接缝须以 <c>[SuppressMessage("AEAssist4", "AEAS0008")]</c> 豁免。
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NoDirectClockAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "AEAS0008";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        title: "禁直接取时间",
        messageFormat: "不得直接使用 {0}；帧内用 frame.Header.SampledAtMs，帧外用 IClock（Framework/Services/Clock.cs）",
        category: "Time",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "全仓只有一个单调时钟 IClock；帧时间轴内一律用 frame.Header.SampledAtMs。");

    private static readonly ImmutableHashSet<string> ForbiddenMemberNames = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "TickCount",
        "TickCount64",
        "Now",
        "UtcNow",
        "Today",
        "GetTimestamp",
        "GetElapsedTime",
        "StartNew",
        "System");

    private static readonly ImmutableHashSet<string> TimeProviderMemberNames = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "GetUtcNow",
        "GetLocalNow",
        "GetTimestamp",
        "GetElapsedTime",
        "CreateTimer",
        "LocalTimeZone",
        "TimestampFrequency",
        "Equals",
        "GetHashCode",
        "GetType",
        "ToString");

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
        if (string.Equals(context.Compilation.AssemblyName, "AEAssist4.Loader", StringComparison.Ordinal))
            return;

        var symbols = new WellKnownSymbols(context.Compilation);

        context.RegisterSyntaxNodeAction(
            ctx => AnalyzeMemberAccess(ctx, symbols),
            SyntaxKind.SimpleMemberAccessExpression);
        context.RegisterSyntaxNodeAction(
            ctx => AnalyzeMemberBinding(ctx, symbols),
            SyntaxKind.MemberBindingExpression);
        // `using static System.Environment;` 之后可以直接写 TickCount64——没有成员访问节点，
        // 只能从标识符本身找绑定；先按名字预过滤避免对所有标识符触发语义解析。
        context.RegisterSyntaxNodeAction(
            ctx => AnalyzeIdentifier(ctx, symbols),
            SyntaxKind.IdentifierName);

        if (symbols.HasStopwatch)
        {
            context.RegisterSyntaxNodeAction(
                ctx => AnalyzeObjectCreation(ctx, symbols),
                SyntaxKind.ObjectCreationExpression,
                SyntaxKind.ImplicitObjectCreationExpression);
        }
    }

    private static void AnalyzeMemberAccess(SyntaxNodeAnalysisContext context, WellKnownSymbols symbols)
    {
        var node = (MemberAccessExpressionSyntax)context.Node;
        var memberName = node.Name.Identifier.ValueText;
        if (memberName == "System")
        {
            if (!symbols.HasTimeProvider)
                return;
        }
        else if (!ForbiddenMemberNames.Contains(memberName))
        {
            return;
        }

        if (AnalyzerHelpers.IsInsideNameOf(node, context.SemanticModel, context.CancellationToken))
            return;

        var info = context.SemanticModel.GetSymbolInfo(node, context.CancellationToken);
        ReportMember(context, info.Symbol ?? info.CandidateSymbols.FirstOrDefault(), node, symbols);
    }

    private static void AnalyzeMemberBinding(SyntaxNodeAnalysisContext context, WellKnownSymbols symbols)
    {
        var node = (MemberBindingExpressionSyntax)context.Node;
        var memberName = node.Name.Identifier.ValueText;
        if (memberName == "System")
        {
            if (!symbols.HasTimeProvider)
                return;
        }
        else if (!ForbiddenMemberNames.Contains(memberName))
        {
            return;
        }

        var info = context.SemanticModel.GetSymbolInfo(node, context.CancellationToken);
        ReportMember(context, info.Symbol ?? info.CandidateSymbols.FirstOrDefault(), node, symbols);
    }

    private static void AnalyzeIdentifier(SyntaxNodeAnalysisContext context, WellKnownSymbols symbols)
    {
        var node = (IdentifierNameSyntax)context.Node;
        // 成员访问或条件成员访问右侧的标识符由对应节点处理，避免重复上报。
        if ((node.Parent is MemberAccessExpressionSyntax access && access.Name == node)
            || (node.Parent is MemberBindingExpressionSyntax binding && binding.Name == node)
            || (node.Parent is QualifiedNameSyntax qualified && qualified.Right == node)
            || (node.Parent is AliasQualifiedNameSyntax alias && alias.Name == node)
            || node.Parent is NameColonSyntax)
        {
            return;
        }

        var name = node.Identifier.ValueText;
        if (name == "System")
        {
            if (!symbols.HasTimeProvider)
                return;
            // `System.Collections.*`、`System.String` 等限定符不会是 `TimeProvider.System`。
            if (node.Parent is QualifiedNameSyntax)
                return;
            if (node.Parent is MemberAccessExpressionSyntax ma && ma.Expression == node
                && !TimeProviderMemberNames.Contains(ma.Name.Identifier.ValueText))
            {
                return;
            }
        }
        else if (!ForbiddenMemberNames.Contains(name))
        {
            return;
        }

        if (AnalyzerHelpers.IsInsideNameOf(node, context.SemanticModel, context.CancellationToken))
            return;

        var info = context.SemanticModel.GetSymbolInfo(node, context.CancellationToken);
        ReportMember(context, info.Symbol ?? info.CandidateSymbols.FirstOrDefault(), node, symbols);
    }

    private static void AnalyzeObjectCreation(SyntaxNodeAnalysisContext context, WellKnownSymbols symbols)
    {
        var node = (BaseObjectCreationExpressionSyntax)context.Node;
        if (context.SemanticModel.GetTypeInfo(node, context.CancellationToken).Type is not INamedTypeSymbol createdType)
            return;

        if (!symbols.IsStopwatch(createdType))
            return;

        if (IsAllowedClockOwner(context.ContainingSymbol, symbols))
            return;

        context.ReportDiagnostic(Diagnostic.Create(Rule, node.GetLocation(), "new System.Diagnostics.Stopwatch()"));
    }

    private static void ReportMember(
        SyntaxNodeAnalysisContext context,
        ISymbol? symbol,
        SyntaxNode node,
        WellKnownSymbols symbols)
    {
        if (symbol is not (IMethodSymbol or IPropertySymbol or IFieldSymbol))
            return;

        var owner = symbol.ContainingType;
        if (owner is null || !symbols.IsForbiddenMember(owner, symbol.Name))
            return;

        if (IsAllowedClockOwner(context.ContainingSymbol, symbols))
            return;

        context.ReportDiagnostic(
            Diagnostic.Create(Rule, node.GetLocation(), $"{owner.ToDisplayString()}.{symbol.Name}"));
    }

    private static bool IsAllowedClockOwner(ISymbol? containingSymbol, WellKnownSymbols symbols)
    {
        var type = containingSymbol as INamedTypeSymbol ?? containingSymbol?.ContainingType;
        return type is not null && symbols.IsAllowedClockOwner(type);
    }

    // 缓存一次编译内用于时钟检测的 BCL 与 Clock 类型符号。
    private sealed class WellKnownSymbols
    {
        private readonly INamedTypeSymbol? _environment;
        private readonly INamedTypeSymbol? _dateTime;
        private readonly INamedTypeSymbol? _dateTimeOffset;
        private readonly INamedTypeSymbol? _stopwatch;
        private readonly INamedTypeSymbol? _timeProvider;
        private readonly INamedTypeSymbol? _allowedClock;

        public WellKnownSymbols(Compilation compilation)
        {
            _environment = compilation.GetTypeByMetadataName("System.Environment");
            _dateTime = compilation.GetTypeByMetadataName("System.DateTime");
            _dateTimeOffset = compilation.GetTypeByMetadataName("System.DateTimeOffset");
            _stopwatch = compilation.GetTypeByMetadataName("System.Diagnostics.Stopwatch");
            _timeProvider = compilation.GetTypeByMetadataName("System.TimeProvider");
            _allowedClock = compilation.GetTypeByMetadataName("AEAssist4.Framework.Services.Clock");
        }

        public bool HasStopwatch => _stopwatch is not null;

        public bool HasTimeProvider => _timeProvider is not null;

        public bool IsStopwatch(INamedTypeSymbol type)
            => _stopwatch is not null && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _stopwatch);

        public bool IsAllowedClockOwner(INamedTypeSymbol type)
            => _allowedClock is not null && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _allowedClock);

        public bool IsForbiddenMember(INamedTypeSymbol containingType, string memberName)
        {
            var cmp = SymbolEqualityComparer.Default;
            if (cmp.Equals(containingType, _environment))
                return memberName is "TickCount" or "TickCount64";
            if (cmp.Equals(containingType, _dateTime))
                return memberName is "Now" or "UtcNow" or "Today";
            if (cmp.Equals(containingType, _dateTimeOffset))
                return memberName is "Now" or "UtcNow";
            if (cmp.Equals(containingType, _stopwatch))
                return memberName is "GetTimestamp" or "GetElapsedTime" or "StartNew";
            if (cmp.Equals(containingType, _timeProvider))
                return memberName == "System";
            return false;
        }
    }
}
