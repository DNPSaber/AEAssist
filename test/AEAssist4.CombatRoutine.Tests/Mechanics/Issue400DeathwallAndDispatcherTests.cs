using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>Issue #400 宿主接线回归测试：实心电圈免降级无界回退、环境感电检测与无界学习墙唤醒求解器。</summary>
public sealed class Issue400DeathwallAndDispatcherTests
{
    private static readonly Vector2 Center = new(100f, 100f);
    private const ulong SelfId = 0x1000_0001UL;

    [Fact]
    public void ArenaPhysicsValidator_SuppressesAndRevokesOutsideFallback_WhenPlayerTakesBoundaryDot()
    {
        var grid = new DynamicFloorGrid();
        grid.SetAnchorCenteredAt(Center, 0f);
        for (var gz = 0; gz < DynamicFloorGrid.GridSide; gz++)
            for (var gx = 0; gx < DynamicFloorGrid.GridSide; gx++)
                grid.SetCellState(gx, gz, DynamicFloorCellState.Walkable, 0f);
        grid.RecomputeConnectivity(Center, isArenaUnbounded: false);
        grid.HasCompletedInitialScan = true;

        var scriptCircle = ArenaBounds.CreateCircle(Center, 16.014f);
        var elecRingPos = new Vector2(104.87f, 116.07f); // r = 16.79y on solid walkable floor
        var validator = new ArenaPhysicsValidator();

        // 1. 玩家在实心外圈电环持续停留 >= 2.0s 且 suppressOutsideFallback=true -> 不报 mismatch 且不降级。
        validator.Observe(in scriptCircle, grid, elecRingPos, nowSec: 1.0f, inCombat: true, bossEngaged: true, "masked_carnivale", "s15", [], suppressOutsideFallback: true);
        validator.Observe(in scriptCircle, grid, elecRingPos, nowSec: 3.0f, inCombat: true, bossEngaged: true, "masked_carnivale", "s15", [], suppressOutsideFallback: true);
        Assert.False(validator.IsOutsideFloorSolidSustained);
        Assert.False(validator.IsScriptBoundsFallbackActive);
        Assert.Equal(0, validator.MismatchCount);

        // 2. 若在 DoT 尚未到达前已触发回退，一旦后续帧检测到场边 DoT (suppressOutsideFallback=true) 立即撤销回退恢复脚本有界场地。
        validator.Observe(in scriptCircle, grid, elecRingPos, nowSec: 4.0f, inCombat: true, bossEngaged: true, "masked_carnivale", "s15", [], suppressOutsideFallback: false);
        validator.Observe(in scriptCircle, grid, elecRingPos, nowSec: 5.7f, inCombat: true, bossEngaged: true, "masked_carnivale", "s15", [], suppressOutsideFallback: false);
        Assert.True(validator.IsOutsideFloorSolidSustained);
        Assert.True(validator.IsScriptBoundsFallbackActive);

        validator.Observe(in scriptCircle, grid, elecRingPos, nowSec: 5.8f, inCombat: true, bossEngaged: true, "masked_carnivale", "s15", [], suppressOutsideFallback: true);
        Assert.False(validator.IsOutsideFloorSolidSustained);
        Assert.False(validator.IsScriptBoundsFallbackActive);
    }

    [Fact]
    public void EncounterPerceptionPipeline_HasLocalPlayerBoundaryDot_DetectsStatus288AndIgnoresFriendlySource()
    {
        var envStatusFrame = new CombatFrame
        {
            Player = new PlayerSnapshot { ObjectId = SelfId },
            Statuses = new[] { new StatusSnapshot(SelfId, 288u, null, 15_000L, 0) },
        };
        Assert.True(EncounterPerceptionPipeline.HasLocalPlayerBoundaryDot(in envStatusFrame));

        var envEventFrame = new CombatFrame
        {
            Player = new PlayerSnapshot { ObjectId = SelfId },
            Events = new CombatEventBatch(
                950L,
                1000L,
                new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.StatusApplied, 0UL, 288u, 1000L, 0, 1, SelfId) { TargetsLocalPlayer = true } }),
        };
        Assert.True(EncounterPerceptionPipeline.HasLocalPlayerBoundaryDot(in envEventFrame));

        var selfSourcedFrame = new CombatFrame
        {
            Player = new PlayerSnapshot { ObjectId = SelfId },
            Statuses = new[] { new StatusSnapshot(SelfId, 288u, SelfId, 15_000L, 0) },
        };
        Assert.False(EncounterPerceptionPipeline.HasLocalPlayerBoundaryDot(in selfSourcedFrame));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MechanicsSolveDispatcher_UnboundedArenaWithLearnedDeathwall_DoesNotShortCircuitToIdleSafe(bool asyncSolverEnabled)
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = asyncSolverEnabled;

        var clock = new StopwatchComputeClock();
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);

        var learned = ArenaBounds.CreateCircle(Center, 15.99f);
        var unbounded = ArenaBounds.CreateUnbounded();
        var domain = new WalkableDomain(unbounded, null, null, learned);
        var outsidePos = new Vector2(104.87f, 116.07f);
        var player = SolverPlayerState.Standing(outsidePos) with
        {
            IsCasting = true,
            RemainingCastSec = 1.5f,
            MoveSpeedYalmsPerSec = 6.0f,
        };

        var goal = GoalSpec.None();
        var result = dispatcher.SolveFrame(
            in domain,
            in unbounded,
            ReadOnlySpan<HazardPrimitive>.Empty,
            in goal,
            in player,
            nowSec: 93.0f,
            sampledAtMs: 93_000L,
            selfVelocityXZ: Vector2.Zero,
            selfFacingRad: 0f,
            allies: ReadOnlySpan<TacticalAllyPose>.Empty,
            playerInDangerHint: false,
            turretModeEnabled: true);

        if (asyncSolverEnabled)
            Assert.NotEqual(RealtimeGuardReason.IdleSafe, dispatcher.LastGuardReason);
        Assert.NotEqual(SolveTier.L0Stay, result.Tier);
        Assert.True(result.NeedsMove);
        Assert.True(result.MustInterruptCast);
        Assert.True(learned.ContainsPlayer(result.TargetPoint),
            $"Expected dispatcher to walk player inside learned deathwall, got ({result.TargetPoint.X:F2},{result.TargetPoint.Y:F2}) r={Vector2.Distance(result.TargetPoint, Center):F2}");
    }
}
