using AEAssist4.CombatRoutine.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AEAssist4.Timeline.Scripting;

/// <summary>
/// 时间轴 C# 脚本入口类型发现与校验器：
/// 定位并校验编译单元中实现目标脚本契约接口（<see cref="ITimelineJobScript"/> 或 <see cref="ITimelineEncounterScript"/>）
/// 的可实例化公共类（带公共无参构造函数），不限制语言特性或 API 访问权限。
/// </summary>
public static class TimelineScriptSecurityAnalyzer
{
    /// <summary>脚本编译规则版本（参与编译缓存哈希键计算）。</summary>
    public const string SecurityRuleVersion = "unrestricted-v1";

    /// <summary>分析编译单元并产出入口类型校验诊断与按序号排序的 <see cref="ITimelineJobScript"/> 实现类名列表。</summary>
    public static (IReadOnlyList<TimelineScriptDiagnostic> Diagnostics, IReadOnlyList<string> ScriptClassNames) Analyze(
        CSharpCompilation compilation,
        CancellationToken cancellationToken = default)
        => Analyze(compilation, TimelineScriptKind.Job, cancellationToken);

    /// <summary>按指定脚本种类分析编译单元并产出入口类型校验诊断与按序号排序的脚本实现类名列表。</summary>
    public static (IReadOnlyList<TimelineScriptDiagnostic> Diagnostics, IReadOnlyList<string> ScriptClassNames) Analyze(
        CSharpCompilation compilation,
        TimelineScriptKind kind,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        cancellationToken.ThrowIfCancellationRequested();

        var targetInterfaceType = kind == TimelineScriptKind.Encounter
            ? typeof(ITimelineEncounterScript)
            : typeof(ITimelineJobScript);
        var diagnostics = new List<TimelineScriptDiagnostic>();
        var scriptClassNames = new List<string>();
        var seenLocations = new HashSet<(string FilePath, int Start, string Code)>();
        var scriptInterface = compilation.GetTypeByMetadataName(targetInterfaceType.FullName!);

        foreach (var tree in compilation.SyntaxTrees)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var semanticModel = compilation.GetSemanticModel(tree);
            var walker = new EntryClassWalker(
                semanticModel,
                scriptInterface,
                targetInterfaceType,
                diagnostics,
                scriptClassNames,
                seenLocations);
            walker.Visit(tree.GetRoot(cancellationToken));
        }

        scriptClassNames.Sort(StringComparer.Ordinal);

        if (scriptClassNames.Count == 0)
        {
            var firstFile = compilation.SyntaxTrees.FirstOrDefault()?.FilePath ?? "<script>";
            diagnostics.Add(new TimelineScriptDiagnostic(
                TimelineScriptDiagnosticSeverity.Error,
                "SEC008",
                $"Timeline script must declare at least one public class implementing {targetInterfaceType.Name} with a public parameterless constructor.",
                firstFile,
                1,
                1));
        }

        return (diagnostics, scriptClassNames);
    }

    private sealed class EntryClassWalker(
        SemanticModel semanticModel,
        INamedTypeSymbol? scriptInterface,
        Type targetInterfaceType,
        List<TimelineScriptDiagnostic> diagnostics,
        List<string> scriptClassNames,
        HashSet<(string FilePath, int Start, string Code)> seenLocations) : CSharpSyntaxWalker
    {
        public override void VisitClassDeclaration(ClassDeclarationSyntax node)
        {
            ValidateScriptTypeDeclaration(node);
            base.VisitClassDeclaration(node);
        }

        public override void VisitRecordDeclaration(RecordDeclarationSyntax node)
        {
            ValidateScriptTypeDeclaration(node);
            base.VisitRecordDeclaration(node);
        }

        public override void VisitStructDeclaration(StructDeclarationSyntax node)
        {
            ValidateScriptTypeDeclaration(node);
            base.VisitStructDeclaration(node);
        }

        private void ValidateScriptTypeDeclaration(TypeDeclarationSyntax node)
        {
            var symbol = semanticModel.GetDeclaredSymbol(node);
            if (symbol is null || !ImplementsScriptInterface(symbol))
                return;

            var valid = true;
            if (!IsEffectivelyPublic(symbol))
            {
                Report(node.Identifier.GetLocation(), "SEC007",
                    $"Timeline script type '{symbol.Name}' implementing {targetInterfaceType.Name} must be public.");
                valid = false;
            }

            if (symbol.TypeKind != TypeKind.Class || symbol.IsAbstract || symbol.IsGenericType)
            {
                Report(node.Identifier.GetLocation(), "SEC007",
                    $"Timeline script type '{symbol.Name}' implementing {targetInterfaceType.Name} must be a non-abstract, non-generic class.");
                valid = false;
            }

            var hasPublicParameterlessCtor = symbol.InstanceConstructors.Any(static c =>
                c.DeclaredAccessibility == Accessibility.Public && c.Parameters.Length == 0);
            if (!hasPublicParameterlessCtor)
            {
                Report(node.Identifier.GetLocation(), "SEC007",
                    $"Timeline script class '{symbol.Name}' must expose a public parameterless constructor.");
                valid = false;
            }

            if (valid)
                scriptClassNames.Add(GetClrMetadataName(symbol));
        }

        private bool ImplementsScriptInterface(INamedTypeSymbol symbol)
        {
            if (scriptInterface is not null)
            {
                foreach (var iface in symbol.AllInterfaces)
                {
                    if (SymbolEqualityComparer.Default.Equals(iface, scriptInterface))
                        return true;
                }
                return false;
            }

            foreach (var iface in symbol.AllInterfaces)
            {
                if (string.Equals(iface.ToDisplayString(), targetInterfaceType.FullName, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        private static bool IsEffectivelyPublic(INamedTypeSymbol symbol)
        {
            for (var current = symbol; current is not null; current = current.ContainingType)
            {
                if (current.DeclaredAccessibility != Accessibility.Public)
                    return false;
            }
            return true;
        }

        private static string GetClrMetadataName(INamedTypeSymbol symbol)
        {
            if (symbol.ContainingType is not null)
                return GetClrMetadataName(symbol.ContainingType) + "+" + symbol.MetadataName;

            var ns = symbol.ContainingNamespace is { IsGlobalNamespace: false } n
                ? n.ToDisplayString()
                : string.Empty;
            return string.IsNullOrEmpty(ns) ? symbol.MetadataName : ns + "." + symbol.MetadataName;
        }

        private void Report(Location location, string code, string message)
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
    }
}
