using AEAssist4.Analyzers;
using AEAssist4.CombatRoutine.Contracts;
using Microsoft.CodeAnalysis;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Analyzers;

/// <summary>
/// 验证 AEAS0015：ACR 生产代码禁止直接使用首条匹配的 <c>FrameQuery.Status</c>（豁免 <c>StatusQuery</c>、<c>*DebugPanel</c> 与仅读 <c>.Stacks</c>）。
/// </summary>
public sealed class NoFirstSlotStatusQueryAnalyzerTests
{
    private static readonly MetadataReference ContractsAssemblyRef =
        MetadataReference.CreateFromFile(typeof(FrameQuery).Assembly.Location);

    [Fact]
    public async Task Aeas0015_ReportsFirstSlotStatusInAcrAssembly()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace AEAssist.ACR.SampleAI;

            internal static class SamplePolicy
            {
                public static bool Check(ICombatFrame frame, ulong target, uint id)
                {
                    var s = FrameQuery.Status(frame, target, id);
                    var has = FrameQuery.Status(frame, target, id) is not null;
                    var rem = FrameQuery.Status(frame, target, id)?.RemainingMs ?? 0;
                    var owned = FrameQuery.Status(frame, target, id) is { SourceObjectId: var src } && src == target;
                    return s is not null || has || rem > 0 || owned;
                }
            }
            """;

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new NoFirstSlotStatusQueryAnalyzer(),
            source,
            "AEAssist.ACR.SampleAI",
            TestContext.Current.CancellationToken,
            ContractsAssemblyRef);

        Assert.Equal(4, diagnostics.Length);
        Assert.All(diagnostics, d => Assert.Equal(NoFirstSlotStatusQueryAnalyzer.DiagnosticId, d.Id));
    }

    [Fact]
    public async Task Aeas0015_AllowsStacksOnly_DebugPanel_StatusQuery_AndHostAssemblies()
    {
        const string acrSource = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace AEAssist4.ACR.Common
            {
                internal static class StatusQuery
                {
                    public static StatusSnapshot? Read(ICombatFrame frame, ulong target, uint id)
                        => FrameQuery.Status(frame, target, id);
                }
            }

            namespace AEAssist.ACR.SampleAI
            {
                internal static class SamplePolicy
                {
                    public static int ReadStacks(ICombatFrame frame, ulong target, uint id)
                        => (FrameQuery.Status(frame, target, id)?.Stacks ?? 0)
                           + (FrameQuery.Status(frame, target, id).Value.Stacks ?? 0)
                           + (FrameQuery.Status(frame, target, id).GetValueOrDefault().Stacks ?? 0)
                           + (FrameQuery.Status(frame, target, id) is StatusSnapshot { Stacks: > 0 } ? 1 : 0)
                           + (FrameQuery.Status(frame, target, id) is { Stacks: <= 1 } ? 1 : 0);
                }

                internal sealed class SampleDebugPanel
                {
                    public static bool Read(ICombatFrame frame, ulong target, uint id)
                        => FrameQuery.Status(frame, target, id) is not null;
                }
            }
            """;

        var acrDiagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new NoFirstSlotStatusQueryAnalyzer(),
            acrSource,
            "AEAssist.ACR.SampleAI",
            TestContext.Current.CancellationToken,
            ContractsAssemblyRef);

        Assert.Empty(acrDiagnostics);

        const string methodGroupSource = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace CustomExternalAcr
            {
                internal delegate StatusSnapshot? StatusLookup(in ICombatFrame frame, ulong target, uint id);

                public sealed class CustomPackage : ICombatRoutinePackageHost
                {
                    public void Start(ICombatRoutineHostAbilities host) { }
                    public void Stop() { }
                    internal StatusLookup Ref => FrameQuery.Status;
                    public bool Check(ICombatFrame frame, ulong target, uint id) => FakeDebugPanel.Bad(frame, target, id);
                }

                internal static class FakeDebugPanel
                {
                    public static bool Bad(ICombatFrame frame, ulong target, uint id)
                        => FrameQuery.Status(frame, target, id) is not null;
                }
            }
            """;

        var extDiagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new NoFirstSlotStatusQueryAnalyzer(),
            methodGroupSource,
            "CustomExternalAcr",
            TestContext.Current.CancellationToken,
            ContractsAssemblyRef);

        Assert.Equal(2, extDiagnostics.Length);
        Assert.All(extDiagnostics, d => Assert.Equal(NoFirstSlotStatusQueryAnalyzer.DiagnosticId, d.Id));

        const string hostSource = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace AEAssist4.Sample
            {
                internal static class HostHelper
                {
                    public static bool Read(ICombatFrame frame, ulong target, uint id)
                        => FrameQuery.Status(frame, target, id) is not null;
                }
            }
            """;

        var hostDiagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new NoFirstSlotStatusQueryAnalyzer(),
            hostSource,
            "AEAssist4",
            TestContext.Current.CancellationToken,
            ContractsAssemblyRef);

        Assert.Empty(hostDiagnostics);
    }
}
