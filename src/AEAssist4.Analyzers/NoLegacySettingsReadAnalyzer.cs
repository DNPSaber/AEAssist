using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace AEAssist4.Analyzers;

/// <summary>
/// AEAS0012：禁用会抛出 <c>SettingAccessException</c> 的旧版设置读取扩展方法（<c>CallbackContextSettingsExtensions.Read*</c>）；
/// 请改用 <c>SettingQuery.Read*OrDefault</c> 或 <c>context.TryGetSetting</c>。
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NoLegacySettingsReadAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "AEAS0012";

    private const string ExtensionsTypeFqn = "AEAssist4.CombatRoutine.Contracts.CallbackContextSettingsExtensions";

    private static readonly ImmutableHashSet<string> ForbiddenMethodNames = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "ReadBool",
        "ReadInt",
        "ReadFloat",
        "ReadString",
        "ReadOption",
        "ReadStringList",
        "ReadSteps");

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        title: "禁调用会抛异常的旧版设置读取扩展方法",
        messageFormat: "不得调用 CallbackContextSettingsExtensions.{0}（未声明键或类型不匹配会抛 SettingAccessException）；请改用 SettingQuery.Read*OrDefault 或 context.TryGetSetting",
        category: "Safety",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "CallbackContextSettingsExtensions.Read* 在键缺失或类型不匹配时抛出 SettingAccessException；生产代码应改用 SettingQuery.Read*OrDefault 或 context.TryGetSetting。");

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
        var extType = context.Compilation.GetTypeByMetadataName(ExtensionsTypeFqn);
        if (extType is null)
            return;

        context.RegisterSyntaxNodeAction(
            ctx => AnalyzeInvocation(ctx, extType),
            SyntaxKind.InvocationExpression);
    }

    private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context, INamedTypeSymbol extType)
    {
        var node = (InvocationExpressionSyntax)context.Node;
        var invokedName = ExtractInvokedName(node.Expression);
        if (invokedName is null || !ForbiddenMethodNames.Contains(invokedName))
            return;

        if (context.SemanticModel.GetSymbolInfo(node, context.CancellationToken).Symbol is not IMethodSymbol method)
            return;

        var target = method.ReducedFrom ?? method;
        if (!SymbolEqualityComparer.Default.Equals(target.ContainingType, extType))
            return;

        if (!ForbiddenMethodNames.Contains(target.Name))
            return;

        context.ReportDiagnostic(Diagnostic.Create(Rule, node.GetLocation(), target.Name));
    }

    private static string? ExtractInvokedName(ExpressionSyntax expression) => expression switch
    {
        MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
        _ => null,
    };
}
