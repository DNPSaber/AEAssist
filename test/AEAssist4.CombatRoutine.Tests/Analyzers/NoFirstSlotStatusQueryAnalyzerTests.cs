using AEAssist4.Analyzers;
using AEAssist4.CombatRoutine.Contracts;
using Microsoft.CodeAnalysis;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Analyzers;

/// <summary>
/// 验证 AEAS0015：ACR 生产代码禁止直接使用首条匹配的 <c>FrameQuery.Status</c>（含 <c>.Stacks</c>）
/// 以及直接用 <c>StatusSnapshot.RemainingMs == 0</c> / <c>&gt;= 0</c> 判定有效性（豁免 <c>StatusQuery</c> 与 <c>*DebugPanel</c>）。
/// </summary>
public sealed class NoFirstSlotStatusQueryAnalyzerTests
{
    private static readonly MetadataReference ContractsAssemblyRef =
        MetadataReference.CreateFromFile(typeof(FrameQuery).Assembly.Location);

    [Fact]
    public async Task Aeas0015_ReportsFirstSlotStatusAndStacksAndZeroRemainingComparisonsInAcrAssembly()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace AEAssist.ACR.SampleAI;

            internal static class SamplePolicy
            {
                public static bool Check(ICombatFrame frame, ulong target, uint id, in StatusSnapshot snap)
                {
                    var s = FrameQuery.Status(frame, target, id);
                    var has = FrameQuery.Status(frame, target, id) is not null;
                    var rem = FrameQuery.Status(frame, target, id)?.RemainingMs ?? 0;
                    var owned = FrameQuery.Status(frame, target, id) is { SourceObjectId: var src } && src == target;
                    var stacks = FrameQuery.Status(frame, target, id)?.Stacks ?? 0;
                    var eqZero = snap.RemainingMs == 0;
                    var gteZero = snap.RemainingMs >= 0;
                    var patZero = snap is { RemainingMs: null or >= 0 };
                    var comboOk = frame.Player.Combo is { RemainingMs: >= 0 } c && c.RemainingMs == 0;
                    var other = new OtherTimer(0);
                    var otherOk = other.RemainingMs == 0 || other.RemainingMs >= 0;
                    return s is not null || has || rem > 0 || owned || stacks > 0 || eqZero || gteZero || patZero || comboOk || otherOk;
                }

                private readonly record struct OtherTimer(long RemainingMs);
            }
            """;

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new NoFirstSlotStatusQueryAnalyzer(),
            source,
            "AEAssist.ACR.SampleAI",
            TestContext.Current.CancellationToken,
            ContractsAssemblyRef);

        Assert.Equal(8, diagnostics.Length);
        Assert.All(diagnostics, d => Assert.Equal(NoFirstSlotStatusQueryAnalyzer.DiagnosticId, d.Id));
    }

    [Fact]
    public async Task Aeas0015_AllowsDebugPanel_StatusQuery_NonStatusRemainingMs_AndHostAssemblies()
    {
        const string acrSource = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace AEAssist4.ACR.Common
            {
                internal static class StatusQuery
                {
                    public static StatusSnapshot? Read(ICombatFrame frame, ulong target, uint id)
                        => FrameQuery.Status(frame, target, id);

                    public static bool IsActive(in StatusSnapshot status)
                        => status.RemainingMs == 0 || status.RemainingMs >= 0 || status is { RemainingMs: >= 0 };
                }
            }

            namespace AEAssist.ACR.SampleAI
            {
                internal static class SamplePolicy
                {
                    public static bool CheckCombo(ICombatFrame frame, in ComboSnapshot combo)
                        => combo.RemainingMs >= 0 || combo.RemainingMs == 0 || frame.Player.Combo is { RemainingMs: 0 };
                }

                internal sealed class SampleDebugPanel
                {
                    public static bool Read(ICombatFrame frame, ulong target, uint id)
                        => FrameQuery.Status(frame, target, id) is { RemainingMs: null or >= 0 };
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

    [Fact]
    public async Task FlagsIsPatternComparisonsAgainstZeroOnStatusSnapshotRemainingMs()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace AEAssist.ACR.SampleAI
            {
                internal static class Helper
                {
                    public static bool BadExactZero(in StatusSnapshot status) => status.RemainingMs is 0;
                    public static bool BadNonNegative(in StatusSnapshot status) => status.RemainingMs is >= 0;
                    public static bool BadNullOrNonNegative(in StatusSnapshot status) => status.RemainingMs is null or >= 0;
                    public static bool GoodExpiredCheck(in StatusSnapshot status) => status.RemainingMs is <= 0;
                }
            }
            """;

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new NoFirstSlotStatusQueryAnalyzer(),
            source,
            "AEAssist.ACR.SampleAI",
            TestContext.Current.CancellationToken,
            ContractsAssemblyRef);

        Assert.Equal(3, diagnostics.Length);
        Assert.All(diagnostics, d => Assert.Equal(NoFirstSlotStatusQueryAnalyzer.DiagnosticId, d.Id));
    }
}
