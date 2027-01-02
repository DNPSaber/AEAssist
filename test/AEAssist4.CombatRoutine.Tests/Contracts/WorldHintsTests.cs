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

        var expectedTiming = new EncounterTimingProjection(
            IsProjected: true,
            EffectiveDowntimeInMs: 8_200,
            GlobalActionLockInMs: 9_000,
            PrimaryTargetUntargetableInMs: 8_200,
            FightRemainingMs: 42_000,
            IsPhaseGraphActive: true,
            HasAttackableTarget: true,
            IsGlobalDowntime: false);
        var withHints = constructed with { WorldHints = expected, TimingProjection = expectedTiming };
        Assert.Equal(expected, withHints.WorldHints);
        Assert.Equal(expectedTiming, withHints.TimingProjection);

        // 验证 FrameView.Update 零改变透传（包括 holdCasts=true 与回退为 default 帧）。
        var view = new FrameView();
        view.Update(in withHints, holdCasts: true);
        Assert.Equal(expected, view.WorldHints);
        Assert.Equal(expectedTiming, view.TimingProjection);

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

        view.ClearFrameReferences();
        Assert.Equal(default(EncounterTimingProjection), view.TimingProjection);

        view.Update(in constructed);
        Assert.Equal(default(WorldHints), view.WorldHints);
        Assert.Equal(default(EncounterTimingProjection), view.TimingProjection);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PackageFrameExposesAndClearsMarkersAndPartyCooldowns(bool clearReferences)
    {
        var position = new System.Numerics.Vector3(10, 2, 12);
        var frame = new CombatFrame
        {
            FieldWaymarks = default(FieldWaymarkSnapshot).With(FieldWaymarkSlot.A, position),
            TargetSigns = default(TargetSignSnapshot).With(TargetSignSlot.Attack8, 99UL),
            NextPartyRaidBuffInMs = 32_100L,
            AnyPartyInterruptReady = true
        };
        var view = new FrameView();
        ICombatFrame package = view;
        view.Update(in frame);

        Assert.True(package.FieldWaymarks.TryGet(FieldWaymarkSlot.A, out var waymark));
        Assert.Equal(position, waymark);
        Assert.True(package.TargetSigns.TryGetTarget(TargetSignSlot.Attack8, out var marked));
        Assert.Equal(99UL, marked);
        Assert.Equal(32_100L, package.NextPartyRaidBuffInMs);
        Assert.True(package.AnyPartyInterruptReady);

        if (clearReferences)
            view.ClearFrameReferences();
        else
            view.Update(default);
        Assert.False(package.FieldWaymarks.IsActive(FieldWaymarkSlot.A));
        Assert.False(package.TargetSigns.IsActive(TargetSignSlot.Attack8));
        Assert.Null(package.NextPartyRaidBuffInMs);
        Assert.False(package.AnyPartyInterruptReady);
    }

    [Fact]
    public void V3CollaborationViewsDoNotAlterOldWorldHintsOrFrameContract()
    {
        // B04：v3 的预报/约束是独立的只读 DecisionView；旧 ICombatFrame 实现与旧 WorldHints 字段语义不变，
        // 旧包无需实现新成员或保留 v3 视图，仍按旧字段/不可用标记读取。
        var decisionView = new DecisionView
        {
            Forecast = new EncounterForecastView { IsAvailable = true, HazardCoverage = ForecastCoverage.Known },
            Constraints = new ActionConstraintView { IsAvailable = true, HoldCasts = true, MaxCastTimeMs = 1_000 },
            ExecutionEpoch = 12,
        };
        Assert.True(decisionView.Forecast.IsAvailable);
        Assert.Equal(ForecastCoverage.Known, decisionView.Forecast.GetCoverage(ForecastPartition.Hazard));
        Assert.True(decisionView.Constraints.IsAvailable);
        Assert.True(decisionView.Constraints.HoldCasts);

        // 旧式 ICombatFrame 实现（只实现旧 ABI 成员）仍默认提供空 WorldHints 与 HoldCasts=false。
        ICombatFrame legacyFrame = new LegacyFakeCombatFrame();
        Assert.Equal(default(WorldHints), legacyFrame.WorldHints);
        Assert.False(legacyFrame.HoldCasts);

        var hints = new WorldHints
        {
            IsAvailable = true,
            MaxCastTimeMs = 1_200,
            NextDowntimeInMs = 3_000,
            ImminentSpecialMode = WorldSpecialMode.NoMovement,
            IsPositionSafe = false,
            IsDashSafe = true,
        };
        Assert.True(hints.IsAvailable);
        Assert.Equal(1_200L, hints.MaxCastTimeMs);
        Assert.Equal(3_000L, hints.NextDowntimeInMs);
        Assert.Equal(WorldSpecialMode.NoMovement, hints.ImminentSpecialMode);
        Assert.False(hints.IsPositionSafe);
        Assert.True(hints.IsDashSafe);
        Assert.Equal(default(MeleePositionalFeedback), hints.MeleePositional);
        Assert.Equal(default(MovementPlanIntent), hints.MovementPlan);
        // v3 视图里的约束与旧 WorldHints 各自独立，旧字段值仍只由旧 WorldHints 表达。
        Assert.Equal(1_000L, decisionView.Constraints.MaxCastTimeMs);
        Assert.Equal(1_200L, hints.MaxCastTimeMs);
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
