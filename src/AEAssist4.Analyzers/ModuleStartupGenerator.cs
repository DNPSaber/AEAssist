using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace AEAssist4.Analyzers;

/// <summary>
/// 扫描 [Module] 标记的类型（含 <c>class</c> 与 <c>record class</c>），校验目标非抽象、非开放泛型且实现 IModule 或 IModuleStartup（AEAS0007），
/// 并生成 ServiceRegistrar.AddGeneratedModules(IServiceCollection) partial 实现。
/// 支持两种用法：
///   1. [Module] 标在 IModuleStartup 实现类上 → 实例化并调用 ConfigureServices（须含可访问无参构造函数）
///   2. [Module] 标在 IModule 实现类上（非 IModuleStartup）→ 自动 AddSingleton&lt;IModule, T&gt;（简单模块，免写 Startup）
/// </summary>
[Generator]
public sealed class ModuleStartupGenerator : IIncrementalGenerator
{
    public const string DiagnosticId = "AEAS0007";

    private const string ModuleAttr = "AEAssist4.Framework.Modules.ModuleAttribute";
    private const string IModuleGlobalFqn = "global::AEAssist4.Framework.Modules.IModule";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        title: "[Module] 只能标记有效的非抽象模块类型",
        messageFormat: "[Module] 只能标记实现 IModule 或 IModuleStartup（须含可访问无参构造）的非抽象闭合类（{0}）",
        category: "Architecture",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var modules = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                ModuleAttr,
                predicate: static (n, _) => n is ClassDeclarationSyntax || n.IsKind(SyntaxKind.RecordDeclaration),
                transform: static (ctx, ct) => ExtractModule(ctx, ct))
            .Where(static item => item.HasValue)
            .Select(static (item, _) => item!.Value)
            .Collect()
            .Select(static (items, ct) => Canonicalize(items, ct));

        context.RegisterSourceOutput(modules, static (sp, arr) => Emit(sp, arr));
    }

    // 校验 [Module] 目标并提取增量缓存友好的纯值元数据。
    private static ModuleEntry? ExtractModule(GeneratorAttributeSyntaxContext ctx, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (ctx.TargetSymbol is not INamedTypeSymbol { TypeKind: TypeKind.Class } symbol)
            return null;

        var implementsModule = false;
        var implementsStartup = false;
        foreach (var iface in symbol.AllInterfaces)
        {
            if (iface.Arity != 0
                || iface.ContainingType is not null
                || !AnalyzerHelpers.IsExactNamespace(iface.ContainingNamespace, "AEAssist4", "Framework", "Modules"))
            {
                continue;
            }

            if (iface.Name == "IModule")
                implementsModule = true;
            else if (iface.Name == "IModuleStartup")
                implementsStartup = true;

            if (implementsModule && implementsStartup)
                break;
        }

        var isInvalid = symbol.IsAbstract
            || AnalyzerHelpers.HasOpenTypeParameters(symbol)
            || (!implementsModule && !implementsStartup)
            || (implementsStartup && !HasAccessibleParameterlessConstructor(symbol));

        if (isInvalid)
        {
            var location = (ctx.TargetNode as TypeDeclarationSyntax)?.Identifier.GetLocation()
                ?? ctx.TargetNode.GetLocation();
            var lineSpan = location.GetLineSpan();
            return new ModuleEntry(
                TypeName.From(symbol),
                IsDirectModule: false,
                IsValid: false,
                new DiagnosticLocation(location.SourceTree?.FilePath ?? string.Empty, location.SourceSpan, lineSpan.Span));
        }

        return new ModuleEntry(TypeName.From(symbol), !implementsStartup, IsValid: true, default);
    }

    private static bool HasAccessibleParameterlessConstructor(INamedTypeSymbol symbol)
    {
        foreach (var ctor in symbol.InstanceConstructors)
        {
            if (ctor.Parameters.Length == 0
                && ctor.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal)
            {
                return true;
            }
        }

        return false;
    }

    // 在增量缓存边界前完成去重与确定性排序，避免文件或声明顺序变化触发无意义的 Emit。
    private static EquatableArray<ModuleEntry> Canonicalize(ImmutableArray<ModuleEntry> items, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (items.IsDefaultOrEmpty)
            return EquatableArray<ModuleEntry>.Empty;

        var seen = new HashSet<ModuleEntry>();
        var builder = ImmutableArray.CreateBuilder<ModuleEntry>(items.Length);
        for (var i = 0; i < items.Length; i++)
        {
            if (seen.Add(items[i]))
                builder.Add(items[i]);
        }

        builder.Sort(static (a, b) =>
        {
            var cmp = string.Compare(a.Type.Fqn, b.Type.Fqn, StringComparison.Ordinal);
            if (cmp != 0)
                return cmp;
            cmp = a.IsValid.CompareTo(b.IsValid);
            if (cmp != 0)
                return cmp;
            cmp = a.IsDirectModule.CompareTo(b.IsDirectModule);
            if (cmp != 0)
                return cmp;
            cmp = string.Compare(a.Location.FilePath, b.Location.FilePath, StringComparison.Ordinal);
            if (cmp != 0)
                return cmp;
            cmp = a.Location.TextSpan.Start.CompareTo(b.Location.TextSpan.Start);
            if (cmp != 0)
                return cmp;
            cmp = a.Location.TextSpan.End.CompareTo(b.Location.TextSpan.End);
            if (cmp != 0)
                return cmp;
            cmp = a.Location.LineSpan.Start.CompareTo(b.Location.LineSpan.Start);
            if (cmp != 0)
                return cmp;
            return a.Location.LineSpan.End.CompareTo(b.Location.LineSpan.End);
        });

        return new EquatableArray<ModuleEntry>(builder.ToImmutable());
    }

    private static void Emit(SourceProductionContext sp, EquatableArray<ModuleEntry> modules)
    {
        if (modules.IsEmpty)
            return;

        var entries = modules.AsImmutableArray();
        var validCount = 0;
        var directModuleCount = 0;
        foreach (var entry in entries)
        {
            if (entry.IsValid)
            {
                validCount++;
                if (entry.IsDirectModule)
                    directModuleCount++;
                continue;
            }

            var location = Location.Create(entry.Location.FilePath, entry.Location.TextSpan, entry.Location.LineSpan);
            sp.ReportDiagnostic(Diagnostic.Create(Rule, location, entry.Type.Name));
        }

        if (validCount == 0)
            return;

        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated> 由 AEAssist4.Analyzers ModuleStartupGenerator 生成。勿手改。");
        sb.AppendLine("#nullable enable");
        if (directModuleCount > 0)
            sb.AppendLine("using global::Microsoft.Extensions.DependencyInjection;");
        sb.AppendLine();
        sb.AppendLine("namespace AEAssist4.Framework.Di;");
        sb.AppendLine();
        sb.AppendLine("public static partial class ServiceRegistrar");
        sb.AppendLine("{");
        sb.AppendLine("    static partial void AddGeneratedModules(global::Microsoft.Extensions.DependencyInjection.IServiceCollection services)");
        sb.AppendLine("    {");

        // Canonicalize 已按 FQN 排序，无条件输出 global:: 完全限定名消除跨命名空间 using 歧义。
        foreach (var m in entries)
        {
            if (!m.IsValid)
                continue;

            var type = m.Type.Fqn;
            if (m.IsDirectModule)
            {
                sb.AppendLine($"        services.AddSingleton<{IModuleGlobalFqn}, {type}>();");
            }
            else
            {
                sb.AppendLine($"        new {type}().ConfigureServices(services);");
            }
        }

        sb.AppendLine("    }");
        sb.AppendLine("}");

        sp.AddSource("GeneratedModuleStartups.g.cs", sb.ToString());
    }

    // 供增量管线按值比较的诊断位置快照，避免捕获 SyntaxTree/Location 引用。
    private readonly record struct DiagnosticLocation(
        string FilePath,
        TextSpan TextSpan,
        LinePositionSpan LineSpan);

    // 模块元信息（类型 + 是否直接 IModule 而非 IModuleStartup + 合法性与诊断位置）。
    private readonly record struct ModuleEntry(
        TypeName Type,
        bool IsDirectModule,
        bool IsValid,
        DiagnosticLocation Location);
}
