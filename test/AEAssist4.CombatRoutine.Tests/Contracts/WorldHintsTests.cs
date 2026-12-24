using System.Reflection;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// <see cref="WorldHints"/> 契约行为与 ABI 兼容性测试：默认安全降级、外部实现向后兼容、
/// <see cref="CombatFrame"/> 主构造器不变及 <see cref="FrameView"/> 零分配透传。
/// </summary>
public sealed class WorldHintsTests
{
    [Fact]
    public void DefaultWorldHintsDegradesSafelyWithoutBlockingFlags()
    {
        WorldHints hints = default;

        Assert.False(hints.IsAvailable);
        Assert.Null(hints.MaxCastTimeMs);
        Assert.Null(hints.NextDowntimeInMs);
        Assert.Null(hints.NextDowntimeEndInMs);
        Assert.Null(hints.NextVulnerableInMs);
        Assert.Null(hints.NextVulnerableEndInMs);
        Assert.Equal(WorldSpecialMode.None, hints.ImminentSpecialMode);
        Assert.False(hints.ForbiddenDirectionsActive);
        Assert.False(hints.ShouldCleansePlayers);
        Assert.Null(hints.IsPositionSafe);
        Assert.Null(hints.IsDashSafe);
        Assert.Null(hints.IsFixedDashSafe);
        Assert.Null(hints.IsBackdashSafe);
    }

    [Fact]
    public void ExternalICombatFrameImplementationDefaultsWorldHintsForAbiCompatibility()
    {
        ICombatFrame legacyFrame = new LegacyFakeCombatFrame();

        Assert.Equal(default(WorldHints), legacyFrame.WorldHints);
        Assert.False(legacyFrame.WorldHints.IsAvailable);
    }

    [Fact]
    public void CombatFramePreservesPrimaryConstructorAndPassesWorldHintsThroughFrameView()
    {
        var ctors = typeof(CombatFrame).GetConstructors(BindingFlags.Public | BindingFlags.Instance);
        Assert.Single(ctors, c => c.GetParameters().Length == 16);

        var expected = new WorldHints
        {
            IsAvailable = true,
            MaxCastTimeMs = 1_500,
            NextDowntimeInMs = 8_200,
            NextDowntimeEndInMs = 14_000,
            NextVulnerableInMs = 22_000,
            NextVulnerableEndInMs = 37_000,
            ImminentSpecialMode = WorldSpecialMode.Pyretic,
            ForbiddenDirectionsActive = true,
            ShouldCleansePlayers = true,
            IsPositionSafe = false,
            IsDashSafe = true,
            IsFixedDashSafe = false,
            IsBackdashSafe = true
        };

        // 验证 16 参主构造器直接调用与 with 表达式均兼容。
        var constructed = new CombatFrame(
            new CombatFrameHeader(100, 1, 1),
            default,
            default,
            ReadOnlyMemory<PartyMemberSnapshot>.Empty,
            ReadOnlyMemory<EntitySnapshot>.Empty,
            ReadOnlyMemory<StatusSnapshot>.Empty,
            null,
            ReadOnlyMemory<ActionStateSnapshot>.Empty,
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            default);
        Assert.Equal(default(WorldHints), constructed.WorldHints);

        var withHints = constructed with { WorldHints = expected };
        Assert.Equal(expected, withHints.WorldHints);

        // 验证 FrameView.Update 零改变透传（包括 holdCasts=true 与回退为 default 帧）。
        var view = new FrameView();
        view.Update(in withHints, holdCasts: true);
        Assert.Equal(expected, view.WorldHints);

        // 预热并在受控循环中验证经 ICombatFrame 读取 WorldHints 零堆分配。
        ICombatFrame viewFace = view;
        _ = ReadHintsSummary(viewFace);
        var minAllocated = long.MaxValue;
        for (var i = 0; i < 8; i++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            _ = ReadHintsSummary(viewFace);
            minAllocated = Math.Min(minAllocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, minAllocated);

        view.Update(in constructed);
        Assert.Equal(default(WorldHints), view.WorldHints);
    }

    private static long ReadHintsSummary(ICombatFrame frame)
    {
        var hints = frame.WorldHints;
        return (hints.IsAvailable ? 1L : 0L)
            + (hints.MaxCastTimeMs ?? 0L)
            + (hints.NextDowntimeInMs ?? 0L)
            + (long)hints.ImminentSpecialMode;
    }

    private sealed class LegacyFakeCombatFrame : ICombatFrame
    {
        public CombatFrameHeader Header => default;
        public PlayerSnapshot Player => default;
        public CurrentTargetSnapshot CurrentTarget => default;
        public ReadOnlyMemory<PartyMemberSnapshot> Party => default;
        public ReadOnlyMemory<EntitySnapshot> Entities => default;
        public ReadOnlyMemory<StatusSnapshot> Statuses => default;
        public JobGaugePayload? JobGauge => null;
        public ReadOnlyMemory<ActionStateSnapshot> ActionStates => default;
        public EncounterSnapshot Encounter => default;
        public ExecutionWindow ExecutionWindow => default;
        public CombatEventBatch Events => default;
        public ExecutionHistory ExecutionHistory => default;
        public PriorityRequestHistory PriorityRequestHistory => default;
        public TargetMemorySnapshot TargetMemory => default;
        public ActionStateIndex ActionIndex => default;
        public StatusIndex StatusIndex => default;
        public EnemyListSnapshot EnemyList => default;
        public ReadOnlyMemory<BlockedTarget> BlockedTargets => default;
    }
}
