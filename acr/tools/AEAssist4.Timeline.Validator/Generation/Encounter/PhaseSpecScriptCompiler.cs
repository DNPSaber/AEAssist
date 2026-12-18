using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Timeline.Scripting;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Emit;

namespace AEAssist4.Timeline.Validator.Generation.Encounter;

/// <summary>
/// 离线阶段规格脚本编译器：使用 Roslyn 编译 <c>.phases.cs</c>（完整 BCL +
/// <c>Contracts</c> + <c>Jobs</c> + <c>Timeline.Validator</c> + 已加载程序集），
/// 在可回收 <see cref="AssemblyLoadContext"/> 中运行 <see cref="IEncounterPhaseSpecScript.Configure"/>
/// 生成 <see cref="EncounterPhaseSpecDocument"/> 后立即卸载 ALC。
/// </summary>
public static class PhaseSpecScriptCompiler
{
    private static readonly CSharpParseOptions ParseOptions =
        CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest);

    private static readonly CSharpCompilationOptions CompilationOptions =
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
            .WithOptimizationLevel(OptimizationLevel.Release)
            .WithAllowUnsafe(true)
            .WithWarningLevel(4);

    /// <summary>从磁盘 <c>.phases.cs</c> 文件编译并执行阶段规格脚本，返回不可变阶段规格文档。</summary>
    public static EncounterPhaseSpecDocument CompileAndBuild(string scriptPath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scriptPath);
        var fullPath = Path.GetFullPath(scriptPath);
        if (!File.Exists(fullPath))
            throw new FileNotFoundException($"Phase spec script file not found: {fullPath}", fullPath);

        var sourceText = File.ReadAllText(fullPath, Encoding.UTF8);
        return CompileAndBuildFromSource(sourceText, fullPath, cancellationToken);
    }

    /// <summary>从源码文本编译并执行阶段规格脚本，返回不可变阶段规格文档。</summary>
    public static EncounterPhaseSpecDocument CompileAndBuildFromSource(
        string sourceText,
        string scriptPath = "<phases.cs>",
        CancellationToken cancellationToken = default)
    {
        var (doc, _) = CompileAndBuildWithWeakRef(sourceText, scriptPath, cancellationToken);
        return doc;
    }

    /// <summary>从源码文本编译并执行阶段规格脚本，返回不可变阶段规格文档与用于卸载校验的 ALC 弱引用。</summary>
    public static (EncounterPhaseSpecDocument Document, WeakReference AlcWeakReference) CompileAndBuildWithWeakRef(
        string sourceText,
        string scriptPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sourceText);
        cancellationToken.ThrowIfCancellationRequested();

        var references = ResolveMetadataReferences();
        var syntaxTree = CSharpSyntaxTree.ParseText(sourceText, ParseOptions, scriptPath, Encoding.UTF8, cancellationToken);
        var compilation = CSharpCompilation.Create(
            "PhaseSpecScript_" + Guid.NewGuid().ToString("N")[..12],
            [syntaxTree],
            references,
            CompilationOptions);

        var diagnostics = new List<TimelineScriptDiagnostic>();
        foreach (var d in compilation.GetDiagnostics(cancellationToken))
        {
            if (d.Severity == DiagnosticSeverity.Error)
                diagnostics.Add(ToScriptDiagnostic(d));
        }

        var (entryDiags, classNames) = DiscoverEntryClasses(compilation, cancellationToken);
        diagnostics.AddRange(entryDiags);

        if (classNames.Count > 1)
        {
            diagnostics.Add(new TimelineScriptDiagnostic(
                TimelineScriptDiagnosticSeverity.Error,
                "TLSC008",
                $"Phase spec script must declare a single IEncounterPhaseSpecScript class (found {classNames.Count}: {string.Join(", ", classNames)}).",
                scriptPath,
                1,
                1));
        }

        if (diagnostics.Any(static d => d.Severity == TimelineScriptDiagnosticSeverity.Error))
        {
            throw new InvalidOperationException(
                "Phase spec script failed validation: " + string.Join(" | ", diagnostics.Select(static d => d.ToString())));
        }

        using var peStream = new MemoryStream();
        using var pdbStream = new MemoryStream();
        var emitResult = compilation.Emit(
            peStream,
            pdbStream,
            options: new EmitOptions(debugInformationFormat: DebugInformationFormat.PortablePdb),
            cancellationToken: cancellationToken);

        if (!emitResult.Success)
        {
            var emitErrors = emitResult.Diagnostics
                .Where(static d => d.Severity == DiagnosticSeverity.Error)
                .Select(static d => ToScriptDiagnostic(d).ToString());
            throw new InvalidOperationException("Phase spec script emit failed: " + string.Join(" | ", emitErrors));
        }

        peStream.Position = 0;
        pdbStream.Position = 0;
        return ExecuteInCollectibleAlc(peStream, pdbStream, classNames[0]);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (EncounterPhaseSpecDocument Document, WeakReference AlcWeakReference) ExecuteInCollectibleAlc(
        MemoryStream peStream,
        MemoryStream pdbStream,
        string className)
    {
        var alc = new PhaseSpecLoadContext("PhaseSpec-" + Guid.NewGuid().ToString("N")[..8]);
        var weakRef = new WeakReference(alc, trackResurrection: false);
        try
        {
            var assembly = alc.LoadFromStream(peStream, pdbStream);
            var type = assembly.GetType(className, throwOnError: true)!;
            var script = (IEncounterPhaseSpecScript)Activator.CreateInstance(type)!;
            var builder = new EncounterPhaseSpecBuilder();
            script.Configure(builder);
            var doc = builder.Build();
            return (doc, weakRef);
        }
        catch (TargetInvocationException tie) when (tie.InnerException is not null)
        {
            throw tie.InnerException;
        }
        finally
        {
            alc.Unload();
        }
    }

    private static IReadOnlyList<MetadataReference> ResolveMetadataReferences()
    {
        var references = new List<MetadataReference>(160);
        var seenAssemblyNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        references.Add(ResolveAssemblyReference(typeof(ITimelineJobScript).Assembly, "AEAssist4.CombatRoutine.Contracts.dll"));
        seenAssemblyNames.Add("AEAssist4.CombatRoutine.Contracts");

        references.Add(ResolveAssemblyReference(typeof(IJobDefinition).Assembly, "AEAssist4.Jobs.dll"));
        seenAssemblyNames.Add("AEAssist4.Jobs");

        references.Add(ResolveAssemblyReference(typeof(IEncounterPhaseSpecScript).Assembly, "AEAssist4.Timeline.Validator.dll"));
        seenAssemblyNames.Add("AEAssist4.Timeline.Validator");

        var tpa = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string;
        if (string.IsNullOrWhiteSpace(tpa))
            throw new InvalidOperationException("TRUSTED_PLATFORM_ASSEMBLIES is unavailable in current AppContext.");

        var resolvedCoreLib = false;
        var resolvedRuntime = false;
        foreach (var path in tpa.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
                continue;

            var simpleName = Path.GetFileNameWithoutExtension(path);
            if (string.Equals(simpleName, "System.Private.CoreLib", StringComparison.OrdinalIgnoreCase))
                resolvedCoreLib = true;
            else if (string.Equals(simpleName, "System.Runtime", StringComparison.OrdinalIgnoreCase))
                resolvedRuntime = true;

            if (seenAssemblyNames.Add(simpleName))
                references.Add(MetadataReference.CreateFromFile(path));
        }

        if (!resolvedCoreLib || !resolvedRuntime)
            throw new InvalidOperationException("Failed to resolve required BCL metadata references.");

        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (assembly.IsDynamic)
                continue;

            var simpleName = assembly.GetName().Name;
            if (string.IsNullOrWhiteSpace(simpleName)
                || simpleName.EndsWith(".resources", StringComparison.OrdinalIgnoreCase)
                || simpleName.StartsWith("TimelineScript_", StringComparison.Ordinal)
                || simpleName.StartsWith("PhaseSpecScript_", StringComparison.Ordinal)
                || IsIsolatedContext(AssemblyLoadContext.GetLoadContext(assembly)))
            {
                continue;
            }

            if (!seenAssemblyNames.Add(simpleName))
                continue;

            var optional = TryResolveOptionalAssemblyReference(assembly, simpleName + ".dll");
            if (optional is not null)
                references.Add(optional);
        }

        return references;
    }

    private static PortableExecutableReference ResolveAssemblyReference(Assembly assembly, string fileName)
    {
        var resolved = TryResolveOptionalAssemblyReference(assembly, fileName);
        if (resolved is not null)
            return resolved;

        throw new FileNotFoundException($"Unable to resolve assembly '{fileName}' for phase spec script compilation.", fileName);
    }

    private static PortableExecutableReference? TryResolveOptionalAssemblyReference(Assembly assembly, string fileName)
    {
        var location = assembly.Location;
        if (!string.IsNullOrEmpty(location) && File.Exists(location))
            return MetadataReference.CreateFromFile(location);

        var candidate = Path.Combine(AppContext.BaseDirectory, fileName);
        if (File.Exists(candidate))
            return MetadataReference.CreateFromImage(File.ReadAllBytes(candidate));

        return null;
    }

    private static bool IsIsolatedContext(AssemblyLoadContext? context)
    {
        if (context is null)
            return false;
        if (context is TimelineScriptLoadContext or PhaseSpecLoadContext)
            return true;

        return string.Equals(context.GetType().Name, "PackageAssemblyLoadContext", StringComparison.Ordinal);
    }

    private static (List<TimelineScriptDiagnostic> Diagnostics, List<string> ClassNames) DiscoverEntryClasses(
        CSharpCompilation compilation,
        CancellationToken cancellationToken)
    {
        var diagnostics = new List<TimelineScriptDiagnostic>();
        var classNames = new List<string>();
        var seenLocations = new HashSet<(string FilePath, int Start, string Code)>();
        var scriptInterface = compilation.GetTypeByMetadataName(typeof(IEncounterPhaseSpecScript).FullName!);

        foreach (var tree in compilation.SyntaxTrees)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var model = compilation.GetSemanticModel(tree);
            var walker = new EntryClassWalker(
                model,
                scriptInterface,
                diagnostics,
                classNames,
                seenLocations);
            walker.Visit(tree.GetRoot(cancellationToken));
        }

        classNames.Sort(StringComparer.Ordinal);
        if (classNames.Count == 0)
        {
            var firstFile = compilation.SyntaxTrees.FirstOrDefault()?.FilePath ?? "<phases.cs>";
            diagnostics.Add(new TimelineScriptDiagnostic(
                TimelineScriptDiagnosticSeverity.Error,
                "TLSC008",
                "Phase spec script must declare a public class implementing IEncounterPhaseSpecScript with a public parameterless constructor.",
                firstFile,
                1,
                1));
        }

        return (diagnostics, classNames);
    }

    private static TimelineScriptDiagnostic ToScriptDiagnostic(Diagnostic diagnostic)
    {
        var span = diagnostic.Location.GetLineSpan();
        var filePath = string.IsNullOrEmpty(span.Path) ? "<phases.cs>" : span.Path;
        return new TimelineScriptDiagnostic(
            diagnostic.Severity == DiagnosticSeverity.Error
                ? TimelineScriptDiagnosticSeverity.Error
                : TimelineScriptDiagnosticSeverity.Warning,
            diagnostic.Id,
            diagnostic.GetMessage(),
            filePath,
            span.StartLinePosition.Line + 1,
            span.StartLinePosition.Character + 1);
    }

    private sealed class PhaseSpecLoadContext(string name) : AssemblyLoadContext(name, isCollectible: true)
    {
        protected override Assembly? Load(AssemblyName assemblyName)
        {
            var name = assemblyName.Name;
            switch (name)
            {
                case "AEAssist4.CombatRoutine.Contracts":
                    return typeof(ITimelineJobScript).Assembly;
                case "AEAssist4.Jobs":
                    return typeof(IJobDefinition).Assembly;
                case "AEAssist4.Timeline.Validator":
                    return typeof(IEncounterPhaseSpecScript).Assembly;
            }

            if (GetLoadContext(typeof(PhaseSpecScriptCompiler).Assembly) is { } hostContext
                && !ReferenceEquals(hostContext, Default)
                && !ReferenceEquals(hostContext, this))
            {
                try
                {
                    return hostContext.LoadFromAssemblyName(assemblyName);
                }
                catch (FileNotFoundException)
                {
                }
                catch (FileLoadException)
                {
                }
            }

            if (!string.IsNullOrEmpty(name))
            {
                foreach (var candidate in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (candidate.IsDynamic || IsIsolatedContext(GetLoadContext(candidate)))
                        continue;

                    if (string.Equals(candidate.GetName().Name, name, StringComparison.Ordinal))
                        return candidate;
                }
            }

            return null;
        }
    }

    private sealed class EntryClassWalker(
        SemanticModel semanticModel,
        INamedTypeSymbol? scriptInterface,
        List<TimelineScriptDiagnostic> diagnostics,
        List<string> classNames,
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
            for (var cur = symbol; cur is not null; cur = cur.ContainingType)
            {
                if (cur.DeclaredAccessibility != Accessibility.Public)
                {
                    Report(node.Identifier.GetLocation(), "TLSC007", $"Phase spec script '{symbol.Name}' must be public.");
                    valid = false;
                    break;
                }
            }

            if (symbol.TypeKind != TypeKind.Class || symbol.IsAbstract || symbol.IsGenericType)
            {
                Report(node.Identifier.GetLocation(), "TLSC007", $"Phase spec script '{symbol.Name}' must be a non-abstract, non-generic class.");
                valid = false;
            }

            if (!symbol.InstanceConstructors.Any(static c => c.DeclaredAccessibility == Accessibility.Public && c.Parameters.Length == 0))
            {
                Report(node.Identifier.GetLocation(), "TLSC007", $"Phase spec script '{symbol.Name}' must expose a public parameterless constructor.");
                valid = false;
            }

            if (valid)
                classNames.Add(GetClrMetadataName(symbol));
        }

        private bool ImplementsScriptInterface(INamedTypeSymbol symbol)
        {
            if (scriptInterface is null)
                return false;

            foreach (var iface in symbol.AllInterfaces)
            {
                if (SymbolEqualityComparer.Default.Equals(iface, scriptInterface))
                    return true;
            }
            return false;
        }

        private static string GetClrMetadataName(INamedTypeSymbol symbol)
        {
            if (symbol.ContainingType is not null)
                return GetClrMetadataName(symbol.ContainingType) + "+" + symbol.MetadataName;
            var ns = symbol.ContainingNamespace is { IsGlobalNamespace: false } cns ? cns.ToDisplayString() : string.Empty;
            return string.IsNullOrEmpty(ns) ? symbol.MetadataName : $"{ns}.{symbol.MetadataName}";
        }

        private void Report(Location location, string code, string message)
        {
            var span = location.GetLineSpan();
            var path = string.IsNullOrEmpty(span.Path) ? "<phases.cs>" : span.Path;
            if (!seenLocations.Add((path, location.SourceSpan.Start, code)))
                return;

            diagnostics.Add(new TimelineScriptDiagnostic(
                TimelineScriptDiagnosticSeverity.Error,
                code,
                message,
                path,
                span.StartLinePosition.Line + 1,
                span.StartLinePosition.Character + 1));
        }
    }
}
