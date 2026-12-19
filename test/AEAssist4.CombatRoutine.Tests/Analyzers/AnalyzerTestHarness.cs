using System.Collections.Immutable;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Analyzers;

/// <summary>
/// 无头 Roslyn 编译与分析器/源生成器测试夹具，避免依赖外部测试包即可直接验证诊断与增量缓存行为。
/// </summary>
internal static class AnalyzerTestHarness
{
    private static readonly ImmutableArray<MetadataReference> BaseReferences = BuildBaseReferences();

    public static CSharpCompilation CreateCompilation(
        string source,
        params MetadataReference[] extraReferences)
        => CreateCompilation(source, "AnalyzerTestAssembly", extraReferences);

    public static CSharpCompilation CreateCompilation(
        string source,
        string assemblyName,
        params MetadataReference[] extraReferences)
    {
        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest);
        var syntaxTree = CSharpSyntaxTree.ParseText(source, parseOptions);
        var references = extraReferences.Length == 0
            ? BaseReferences
            : BaseReferences.AddRange(extraReferences);

        return CSharpCompilation.Create(
            assemblyName: assemblyName,
            syntaxTrees: new[] { syntaxTree },
            references: references,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }

    public static Task<ImmutableArray<Diagnostic>> RunAnalyzerAsync(
        DiagnosticAnalyzer analyzer,
        string source,
        CancellationToken cancellationToken,
        params MetadataReference[] extraReferences)
        => RunAnalyzerAsync(analyzer, source, "AnalyzerTestAssembly", cancellationToken, extraReferences);

    public static Task<ImmutableArray<Diagnostic>> RunAnalyzerAsync(
        DiagnosticAnalyzer analyzer,
        string source,
        string assemblyName,
        CancellationToken cancellationToken,
        params MetadataReference[] extraReferences)
        => RunAnalyzerAsync(analyzer, CreateCompilation(source, assemblyName, extraReferences), cancellationToken);

    public static async Task<ImmutableArray<Diagnostic>> RunAnalyzerAsync(
        DiagnosticAnalyzer analyzer,
        CSharpCompilation compilation,
        CancellationToken cancellationToken)
    {
        var compilerErrors = compilation.GetDiagnostics(cancellationToken)
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToArray();
        Assert.Empty(compilerErrors);

        var withAnalyzers = compilation.WithAnalyzers(ImmutableArray.Create(analyzer));
        return await withAnalyzers.GetAnalyzerDiagnosticsAsync(cancellationToken).ConfigureAwait(false);
    }

    public static (CSharpGeneratorDriver Driver, CSharpCompilation OutputCompilation, GeneratorDriverRunResult Result) RunGenerator(
        IIncrementalGenerator generator,
        CSharpCompilation compilation)
    {
        var driver = CSharpGeneratorDriver.Create(
            generators: new[] { generator.AsSourceGenerator() },
            parseOptions: (CSharpParseOptions)compilation.SyntaxTrees[0].Options,
            driverOptions: new GeneratorDriverOptions(
                disabledOutputs: IncrementalGeneratorOutputKind.None,
                trackIncrementalGeneratorSteps: true));

        driver = (CSharpGeneratorDriver)driver.RunGeneratorsAndUpdateCompilation(
            compilation,
            out var outputCompilation,
            out _);

        return (driver, (CSharpCompilation)outputCompilation, driver.GetRunResult());
    }

    public static void AssertOutputCachedOnUnrelatedEdit(
        IIncrementalGenerator generator,
        string initialSource,
        string unrelatedAddition)
    {
        var initialCompilation = CreateCompilation(initialSource);
        var (driver, _, firstResult) = RunGenerator(generator, initialCompilation);
        Assert.Single(firstResult.GeneratedTrees);

        var parseOptions = (CSharpParseOptions)initialCompilation.SyntaxTrees[0].Options;
        var extraTree = CSharpSyntaxTree.ParseText(unrelatedAddition, parseOptions);
        var updatedCompilation = initialCompilation.AddSyntaxTrees(extraTree);

        var secondDriver = driver.RunGenerators(updatedCompilation);
        var secondRun = secondDriver.GetRunResult().Results.Single();

        Assert.NotEmpty(secondRun.TrackedOutputSteps);
        foreach (var (_, steps) in secondRun.TrackedOutputSteps)
        {
            foreach (var step in steps)
            {
                foreach (var (_, reason) in step.Outputs)
                    Assert.Equal(IncrementalStepRunReason.Cached, reason);
            }
        }
    }

    private static ImmutableArray<MetadataReference> BuildBaseReferences()
    {
        var tpa = (string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES");
        if (string.IsNullOrEmpty(tpa))
            return ImmutableArray<MetadataReference>.Empty;

        var builder = ImmutableArray.CreateBuilder<MetadataReference>();
        foreach (var path in tpa.Split(Path.PathSeparator))
        {
            if (File.Exists(path))
                builder.Add(MetadataReference.CreateFromFile(path));
        }

        return builder.ToImmutable();
    }
}
