using AEAssist4.Analyzers;
using AEAssist4.CombatRoutine.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Analyzers;

/// <summary>
/// 验证 <see cref="HostBoundaryInvariantsAnalyzer"/>（AEAS0014）的五类宿主边界与架构不变量规则。
/// </summary>
public sealed class HostBoundaryInvariantsAnalyzerTests
{
    private static readonly MetadataReference ContractsAssemblyRef =
        MetadataReference.CreateFromFile(typeof(HostPreferenceKey).Assembly.Location);

    [Fact]
    public async Task Aeas0014_ReportsPathBasedAssemblyLoads_AllowsLoadFromStream()
    {
        const string source = """
            using System.IO;
            using System.Reflection;
            using System.Runtime.Loader;

            public sealed class LoaderSample
            {
                public void LoadBad(AssemblyLoadContext alc, string path)
                {
                    _ = alc.LoadFromAssemblyPath(path);
                    _ = Assembly.LoadFrom(path);
                    _ = Assembly.LoadFile(path);
                    _ = Assembly.UnsafeLoadFrom(path);
                    System.Func<string, Assembly> mg = Assembly.LoadFrom;
                    _ = mg;
                }

                public void LoadGood(AssemblyLoadContext alc, Stream stream)
                {
                    _ = alc.LoadFromStream(stream);
                }
            }
            """;

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new HostBoundaryInvariantsAnalyzer(),
            source,
            "AnyProductionAssembly",
            TestContext.Current.CancellationToken);

        Assert.Equal(5, diagnostics.Length);
        Assert.All(diagnostics, d => Assert.Equal(HostBoundaryInvariantsAnalyzer.DiagnosticId, d.Id));
        Assert.All(diagnostics, d => Assert.DoesNotContain(WellKnownDiagnosticTags.CompilationEnd, d.Descriptor.CustomTags));
    }

    [Fact]
    public async Task Aeas0014_EnforcesClientStructsIsolationOutsideMemApi_AllowsMemApiAndSuppression()
    {
        const string clientStructsStub = """
            namespace FFXIVClientStructs.FFXIV.Client.Game
            {
                public struct GameMain { }
            }
            """;
        const string badOutside = """
            using FFXIVClientStructs.FFXIV.Client.Game;

            namespace AEAssist4.Sample
            {
                public sealed class BadConsumer
                {
                    public int Size() => typeof(GameMain).Name.Length;
                }
            }
            """;
        const string allowedMemApi = """
            using FFXIVClientStructs.FFXIV.Client.Game;

            namespace AEAssist4.Framework.MemApi
            {
                public sealed class GoodAdapter
                {
                    public int Size() => typeof(GameMain).Name.Length;
                }
            }
            """;
        const string allowedSuppressed = """
            using System.Diagnostics.CodeAnalysis;

            namespace AEAssist4.Framework.Lifecycle
            {
                [SuppressMessage("AEAssist4", "AEAS0014", Justification = "Seeds shared runtime assembly.")]
                public sealed class SuppressedConsumer
                {
                    public int Size() => typeof(FFXIVClientStructs.FFXIV.Client.Game.GameMain).Name.Length;
                }
            }
            """;

        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest);
        // 测试宿主输出目录已含真实 FFXIVClientStructs.dll（进入 TPA），替换成桩程序集前先剔除以避开 CS1704。
        var baseReferences = AnalyzerTestHarness.CreateCompilation(string.Empty).References
            .Where(static r => !string.Equals(
                System.IO.Path.GetFileNameWithoutExtension(r.Display),
                "FFXIVClientStructs",
                StringComparison.OrdinalIgnoreCase))
            .ToArray();
        var clientStructsRef = CSharpCompilation.Create(
                assemblyName: "FFXIVClientStructs",
                syntaxTrees: [CSharpSyntaxTree.ParseText(clientStructsStub, parseOptions, cancellationToken: TestContext.Current.CancellationToken)],
                references: baseReferences,
                options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
            .ToMetadataReference();
        var compilation = CSharpCompilation.Create(
            assemblyName: "AEAssist4",
            syntaxTrees:
            [
                CSharpSyntaxTree.ParseText(badOutside, parseOptions, path: @"g:\repo\src\AEAssist4\Modules\BadConsumer.cs", cancellationToken: TestContext.Current.CancellationToken),
                CSharpSyntaxTree.ParseText(allowedMemApi, parseOptions, path: @"g:\repo\src\AEAssist4\Framework\MemApi\GoodAdapter.cs", cancellationToken: TestContext.Current.CancellationToken),
                CSharpSyntaxTree.ParseText(allowedSuppressed, parseOptions, path: "src/AEAssist4/Framework/Lifecycle/SuppressedConsumer.cs", cancellationToken: TestContext.Current.CancellationToken),
            ],
            references: [.. baseReferences, clientStructsRef],
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new HostBoundaryInvariantsAnalyzer(),
            compilation,
            TestContext.Current.CancellationToken);

        var single = Assert.Single(diagnostics, d => d.Id == HostBoundaryInvariantsAnalyzer.DiagnosticId && d.GetMessage().Contains("FFXIVClientStructs"));
        Assert.Contains("BadConsumer.cs", single.Location.SourceTree?.FilePath);
    }

    [Fact]
    public async Task Aeas0014_RejectsDirectSingletonPointerDereferencesButAllowsGuardedLocals()
    {
        const string source = """
            public unsafe struct NativeState
            {
                public int Value;
                public static NativeState* Instance() => null;
                public static int Direct() => NativeState.Instance()->Value;
                public static int Nested() => ((Instance()))->Value;
                public static int Guarded()
                {
                    var state = Instance();
                    return state == null ? 0 : state->Value;
                }
            }
            """;
        var compilation = CSharpCompilation.Create("AEAssist4",
            [CSharpSyntaxTree.ParseText(source, path: "src/AEAssist4/Framework/MemApi/NativeState.cs",
                cancellationToken: TestContext.Current.CancellationToken)],
            AnalyzerTestHarness.CreateCompilation(string.Empty).References.Where(r =>
                !string.Equals(r.Display, ContractsAssemblyRef.Display, StringComparison.OrdinalIgnoreCase)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));
        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new HostBoundaryInvariantsAnalyzer(), compilation, TestContext.Current.CancellationToken);

        var lines = diagnostics.Where(d => d.Id == HostBoundaryInvariantsAnalyzer.DiagnosticId)
            .Select(d => d.Location.GetLineSpan().StartLinePosition.Line).Order().ToArray();
        Assert.Equal([4, 5], lines);
    }

    [Fact]
    public async Task Aeas0014_CentralizesGetIpcSubscriberInMemApiGateways()
    {
        const string helperDef = """
            namespace Dalamud.Plugin
            {
                public interface IDalamudPluginInterface
                {
                    object GetIpcSubscriber(string channel);
                }
            }

            public interface IUnrelatedIpcLike
            {
                object GetIpcSubscriber(string channel);
            }
            """;
        const string badCaller = """
            using Dalamud.Plugin;

            namespace AEAssist4.Other
            {
                public sealed class OtherService
                {
                    public object Subscribe(IDalamudPluginInterface pi) => pi.GetIpcSubscriber("bad");
                    public object Unrelated(IUnrelatedIpcLike other) => other.GetIpcSubscriber("ok-unrelated");
                }
            }
            """;
        const string formerBmrPath = """
            using Dalamud.Plugin;

            namespace AEAssist4.CombatRoutine
            {
                public sealed class FormerIpcSubscriber
                {
                    public object Subscribe(IDalamudPluginInterface pi) => pi.GetIpcSubscriber("bad-non-memapi");
                }
            }
            """;
        const string allowedMemApiPath = """
            using Dalamud.Plugin;

            namespace AEAssist4.Framework.MemApi
            {
                public sealed class CustomMemApiIpcGateway
                {
                    public object Subscribe(IDalamudPluginInterface pi) => pi.GetIpcSubscriber("ok-memapi-path");
                }
            }
            """;

        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest);
        var compilation = AnalyzerTestHarness.CreateCompilation(helperDef, "AEAssist4")
            .AddSyntaxTrees(
                CSharpSyntaxTree.ParseText(badCaller, parseOptions, path: "src/AEAssist4/Other/OtherService.cs", cancellationToken: TestContext.Current.CancellationToken),
                CSharpSyntaxTree.ParseText(formerBmrPath, parseOptions, path: @"g:\repo\src\AEAssist4\Modules\CombatRoutine\Scheduling\FormerIpcSubscriber.cs", cancellationToken: TestContext.Current.CancellationToken),
                CSharpSyntaxTree.ParseText(allowedMemApiPath, parseOptions, path: @"g:\repo\src\AEAssist4\Framework\MemApi\CustomMemApiIpcGateway.cs", cancellationToken: TestContext.Current.CancellationToken));

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new HostBoundaryInvariantsAnalyzer(),
            compilation,
            TestContext.Current.CancellationToken);

        var ipcDiagnostics = diagnostics
            .Where(d => d.GetMessage().Contains("GetIpcSubscriber"))
            .OrderBy(d => d.Location.SourceTree?.FilePath, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(2, ipcDiagnostics.Length);
        Assert.All(ipcDiagnostics, d => Assert.Equal(HostBoundaryInvariantsAnalyzer.DiagnosticId, d.Id));
        Assert.Contains(ipcDiagnostics, d => d.Location.SourceTree?.FilePath?.EndsWith("OtherService.cs", StringComparison.Ordinal) == true);
        Assert.Contains(ipcDiagnostics, d => d.Location.SourceTree?.FilePath?.EndsWith("FormerIpcSubscriber.cs", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task Aeas0014_ChecksImGuiExScopeFactoryExceptionSafety()
    {
        const string source = """
            using System;
            using Dalamud.Bindings.ImGui;

            namespace Dalamud.Bindings.ImGui
            {
                public static class ImGui
                {
                    public static bool Begin(string id) => true;
                    public static void End() { }
                    public static void PushItemWidth(float w) { }
                    public static void PopItemWidth() { }
                }
            }

            namespace AEAssist4.ImGuiEx
            {
                public readonly struct DemoScope
                {
                    public DemoScope(bool ok) { }
                }

                public static class Factories
                {
                    public static DemoScope ImmediateOk()
                    {
                        ImGui.PushItemWidth(10f);
                        return new DemoScope(true);
                    }

                    public static DemoScope GuardedOk()
                    {
                        var visible = ImGui.Begin("ok");
                        try
                        {
                            DoWork();
                        }
                        catch
                        {
                            ImGui.End();
                            throw;
                        }
                        return new DemoScope(visible);
                    }

                    public static DemoScope UnguardedBad()
                    {
                        var visible = ImGui.Begin("bad");
                        DoWork();
                        return new DemoScope(visible);
                    }

                    public static DemoScope TargetTypedUnguardedBad()
                    {
                        var visible = ImGui.Begin("bad-tt");
                        DoWork();
                        return new(visible);
                    }

                    public static DemoScope NarrowCatchBad()
                    {
                        var visible = ImGui.Begin("bad-narrow");
                        try
                        {
                            DoWork();
                        }
                        catch (InvalidOperationException)
                        {
                            ImGui.End();
                            throw;
                        }
                        return new(visible);
                    }

                    public static DemoScope MissingRethrowBad()
                    {
                        var visible = ImGui.Begin("bad2");
                        try
                        {
                            DoWork();
                        }
                        catch
                        {
                            ImGui.End();
                        }
                        return new DemoScope(visible);
                    }

                    public static DemoScope MismatchedCleanupBad()
                    {
                        var visible = ImGui.Begin("bad-mismatch");
                        try
                        {
                            DoWork();
                        }
                        catch
                        {
                            ImGui.PopItemWidth();
                            throw;
                        }
                        return new DemoScope(visible);
                    }

                    private static void DoWork() { }
                }
            }
            """;

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new HostBoundaryInvariantsAnalyzer(),
            source,
            "AEAssist4.ImGuiEx",
            TestContext.Current.CancellationToken);

        Assert.Equal(5, diagnostics.Length);
        Assert.All(diagnostics, d => Assert.Equal(HostBoundaryInvariantsAnalyzer.DiagnosticId, d.Id));
        Assert.Contains(diagnostics, d => d.GetMessage().Contains("UnguardedBad"));
        Assert.Contains(diagnostics, d => d.GetMessage().Contains("TargetTypedUnguardedBad"));
        Assert.Contains(diagnostics, d => d.GetMessage().Contains("NarrowCatchBad"));
        Assert.Contains(diagnostics, d => d.GetMessage().Contains("MissingRethrowBad"));
        Assert.Contains(diagnostics, d => d.GetMessage().Contains("MismatchedCleanupBad"));
    }

    [Fact]
    public async Task Aeas0014_ReportsUnwiredHostPreferenceKeyOutsidePanelAndStore()
    {
        const string panelOnly = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace AEAssist4.CombatRoutine
            {
                public sealed class RotationPanel
                {
                    public HostPreferenceKey Get() => HostPreferenceKey.WeaveSafetyMarginMs;
                }

                public sealed class RotationUiStore
                {
                    public HostPreferenceKey Get() => HostPreferenceKey.WeaveSafetyMarginMs;
                }
            }
            """;

        var badDiagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new HostBoundaryInvariantsAnalyzer(),
            panelOnly,
            "AEAssist4",
            TestContext.Current.CancellationToken,
            ContractsAssemblyRef);

        var singleBad = Assert.Single(badDiagnostics);
        Assert.Equal(HostBoundaryInvariantsAnalyzer.DiagnosticId, singleBad.Id);
        Assert.Contains(WellKnownDiagnosticTags.CompilationEnd, singleBad.Descriptor.CustomTags);
        Assert.Contains("WeaveSafetyMarginMs", singleBad.GetMessage());

        const string wiredRuntime = """
            using static AEAssist4.CombatRoutine.Contracts.HostPreferenceKey;

            namespace AEAssist4.CombatRoutine
            {
                public sealed class CombatRoutineService
                {
                    public AEAssist4.CombatRoutine.Contracts.HostPreferenceKey Get() => WeaveSafetyMarginMs;
                }
            }
            """;

        var goodDiagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new HostBoundaryInvariantsAnalyzer(),
            wiredRuntime,
            "AEAssist4",
            TestContext.Current.CancellationToken,
            ContractsAssemblyRef);

        Assert.Empty(goodDiagnostics);

        const string nameOfOnly = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace AEAssist4.CombatRoutine
            {
                public sealed class CombatRoutineService
                {
                    public string Name() => nameof(HostPreferenceKey.WeaveSafetyMarginMs);
                }
            }
            """;

        var nameOfDiagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new HostBoundaryInvariantsAnalyzer(),
            nameOfOnly,
            "AEAssist4",
            TestContext.Current.CancellationToken,
            ContractsAssemblyRef);

        Assert.Single(nameOfDiagnostics, d => d.GetMessage().Contains("WeaveSafetyMarginMs"));
    }

    [Fact]
    public async Task Aeas0014_SkipsCoreOnlyRulesForNonCoreAssemblies()
    {
        const string source = """
            public interface IPluginInterfaceLike
            {
                object GetIpcSubscriber(string channel);
            }

            public sealed class ExternalAcr
            {
                public object Subscribe(IPluginInterfaceLike pi) => pi.GetIpcSubscriber("external");
            }
            """;

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new HostBoundaryInvariantsAnalyzer(),
            source,
            "AEAssist.ACR.SampleAI",
            TestContext.Current.CancellationToken,
            ContractsAssemblyRef);

        Assert.Empty(diagnostics);
    }
}
