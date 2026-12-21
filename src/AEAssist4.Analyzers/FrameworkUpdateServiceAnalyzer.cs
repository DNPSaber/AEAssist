using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace AEAssist4.Analyzers;

/// <summary>
/// AEAS0006：IFrameworkUpdate 实现类必须通过 [Service] 注册，供 App 统一收集进 Update 管线。
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class FrameworkUpdateServiceAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "AEAS0006";

    private const string IFrameworkUpdateFqn = "AEAssist4.Framework.Lifecycle.IFrameworkUpdate";
    private const string ServiceAttributeFqn = "AEAssist4.Framework.Di.ServiceAttribute";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        title: "IFrameworkUpdate 实现类必须标记 [Service]",
        messageFormat: "实现 IFrameworkUpdate 的类必须标记 [Service]，由 App 从 DI 容器统一收集进 Update 管线",
        category: "Architecture",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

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
        var frameworkUpdateType = context.Compilation.GetTypeByMetadataName(IFrameworkUpdateFqn);
        if (frameworkUpdateType is null)
            return;

        var serviceAttrType = context.Compilation.GetTypeByMetadataName(ServiceAttributeFqn);

        context.RegisterSymbolAction(
            ctx => Analyze(ctx, frameworkUpdateType, serviceAttrType),
            SymbolKind.NamedType);
    }

    private static void Analyze(
        SymbolAnalysisContext context,
        INamedTypeSymbol frameworkUpdateType,
        INamedTypeSymbol? serviceAttrType)
    {
        if (context.Symbol is not INamedTypeSymbol type)
            return;

        if (type.TypeKind is not (TypeKind.Class or TypeKind.Struct) || type.IsAbstract)
            return;

        if (!Implements(type, frameworkUpdateType) || HasAttribute(type, serviceAttrType))
            return;

        if (type.Locations.IsEmpty)
            return;

        context.ReportDiagnostic(Diagnostic.Create(Rule, type.Locations[0]));
    }

    private static bool Implements(INamedTypeSymbol type, INamedTypeSymbol interfaceType)
        => type.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i, interfaceType));

    private static bool HasAttribute(INamedTypeSymbol type, INamedTypeSymbol? attributeType)
        => attributeType is not null
            && type.GetAttributes().Any(attr => SymbolEqualityComparer.Default.Equals(attr.AttributeClass, attributeType));
}
