using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>5 个正交 Actuation Systems 拆解与 P1 #5/#6/#8 及 SnapshotCushionSec 回归测试。</summary>
public sealed class ActuationSystemsDecompositionTests
{
    [Fact]
    public void EvaluateMinHazardSdfOverWindow_SkipsKnockbackPreImage()
    {
        var kb = HazardPrimitive.CreateKnockbackPreImage(
            KnockbackPreImageMode.RadialInCircle, Vector2.Zero, Vector2.Zero,
            pushDistanceYalms: 12f, arenaEffectiveParam1: 20f, arenaEffectiveParam2: 20f,
            arenaRotationRadians: 0f, startSec: 1.0f, endSec: 2.0f, id: 99u);
        ReadOnlySpan<HazardPrimitive> hazards = [kb];

        var minSdf = WorldHintsAndEdgeLogSystem.EvaluateMinHazardSdfOverWindow(
            hazards, new Vector2(12f, 0f), fromSec: 0f, toSec: 10f, margin: 0.25f, snapshotCushionSec: 0.45f);
        Assert.True(float.IsPositiveInfinity(minSdf));
    }

    [Fact]
    public void IsSegmentSafeForTeleport_SeparatesTransitWindowFromLandingWindow_AndExemptsBlinkMidPath()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 30f));
        // 中间点 (0,0) 在 t=9.0s 时才会出现 AoE，落点 (10,0) 全程安全。
        var lateMidHazard = HazardPrimitive.CreateCircle(Vector2.Zero, 3.0f, startSec: 9.0f, endSec: 10.5f, id: 101u);
        ReadOnlySpan<HazardPrimitive> hazards = [lateMidHazard];

        // 直线突进穿越窗口仅 ~0.7s，不应被 9.0s 后的未来机制误杀。
        Assert.True(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, hazards, ReadOnlySpan<HazardPrimitive>.Empty,
            new Vector2(-10f, 0f), new Vector2(10f, 0f),
            fromSec: 0f, landingToSec: 10.0f, margin: 0.25f, snapshotCushionSec: 0.45f, isBlink: false));

        // 此时中间点已被激活的圆环覆盖：直线突进拒发，Blink 瞬移豁免中间碰撞。
        var activeMidHazard = HazardPrimitive.CreateCircle(Vector2.Zero, 3.0f, startSec: 0.0f, endSec: 2.0f, id: 102u);
        ReadOnlySpan<HazardPrimitive> active = [activeMidHazard];
        Assert.False(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, active, ReadOnlySpan<HazardPrimitive>.Empty,
            new Vector2(-10f, 0f), new Vector2(10f, 0f),
            fromSec: 0f, landingToSec: 1.5f, margin: 0.25f, snapshotCushionSec: 0.45f, isBlink: false));
        Assert.True(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, active, ReadOnlySpan<HazardPrimitive>.Empty,
            new Vector2(-10f, 0f), new Vector2(10f, 0f),
            fromSec: 0f, landingToSec: 1.5f, margin: 0.25f, snapshotCushionSec: 0.45f, isBlink: true));
    }

    [Fact]
    public void IsSlideDashSegmentSafe_HonorsCallerSnapshotCushionSec()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        // 危险将在 t=0.40s 开始：cushion=0.10s 时应放行，cushion=0.50s 时必须拦截。
        var upcoming = HazardPrimitive.CreateCircle(new Vector2(2f, 0f), 3.0f, startSec: 0.40f, endSec: 2.0f, id: 201u);
        ReadOnlySpan<HazardPrimitive> hazards = [upcoming];

        Assert.True(MobilityFsmSystem.IsSlideDashSegmentSafe(
            in domain, hazards, new Vector2(-4f, 0f), new Vector2(8f, 0f),
            startTimeSec: 0f, endTimeSec: 0.20f, safetyMargin: 0.25f, snapshotCushionSec: 0.10f, checkWalkable: true));
        Assert.False(MobilityFsmSystem.IsSlideDashSegmentSafe(
            in domain, hazards, new Vector2(-4f, 0f), new Vector2(8f, 0f),
            startTimeSec: 0f, endTimeSec: 0.20f, safetyMargin: 0.25f, snapshotCushionSec: 0.50f, checkWalkable: true));
    }

    [Fact]
    public void StationDwellState_TracksDisplacementAndResetsOnReturn()
    {
        var dwell = default(StationDwellState);
        Assert.Equal(0, dwell.Update(true, Vector2.Zero, Vector2.Zero, 3.0f, 1000L));
        Assert.Equal(0, dwell.Update(true, new Vector2(5f, 0f), Vector2.Zero, 3.0f, 1500L));
        Assert.Equal(750, dwell.Update(true, new Vector2(5f, 0f), Vector2.Zero, 3.0f, 2250L));
        Assert.Equal(0, dwell.Update(true, new Vector2(1f, 0f), Vector2.Zero, 3.0f, 2500L));
    }

    [Fact]
    public void StopAndGuardGateSystem_BlocksSprintAndMovementOnPyreticAndNoMovement()
    {
        var budget = LatencyBudgetModel.Default;
        var pyretic = new StillnessWindowSpec { IsActive = true, Mode = WorldSpecialMode.Pyretic, StartSec = 0f, ScheduledEndSec = 5f };
        var gate = StopAndGuardGateSystem.Evaluate(
            in pyretic, WorldSpecialMode.None, sinkSuppressActions: false, RealtimeGuardReason.IdleSafe,
            nowSec: 1.0f, in budget, movementArbiter: null);

        Assert.True(gate.StillnessEnforced);
        Assert.True(gate.MovementProhibited);
        Assert.True(gate.SprintBlockedBySpecialMode);
        Assert.Equal(WorldSpecialMode.Pyretic, gate.EffectiveSpecialMode);
    }

    [Fact]
    public void MobilityFsmSystem_BlocksBlinkLandingOnDisconnectedIslandWithoutMandatoryGoal()
    {
        var grid = new DynamicFloorGrid();
        grid.SetAnchorCenteredAt(Vector2.Zero, 0f, preserveOverlap: false);
        // 封死整列 gx=24 作为东西隔离带，避免有界模式下 BFS 经 Unknown 绕行连通东岛。
        for (var gz = 0; gz < DynamicFloorGrid.GridSide; gz++)
            grid.SetCellState(24, gz, DynamicFloorCellState.Blocked, 0f);
        for (var gz = 20; gz <= 28; gz++)
        {
            for (var gx = 18; gx <= 30; gx++)
            {
                if (gx != 24)
                    grid.SetCellState(gx, gz, DynamicFloorCellState.Walkable, 0f);
            }
        }
        grid.RecomputeConnectivity(new Vector2(-5f, 0f), isArenaUnbounded: false);

        var domain = new WalkableDomain(ArenaBounds.CreateRect(Vector2.Zero, 20f, 20f, 0f), corridorPatch: null, floorGrid: grid);
        var objective = default(CombatObjectiveFrameOutput);
        Assert.False(MobilityFsmSystem.IsMobilityExecutionSafeNow(
            in domain,
            in objective,
            ReadOnlySpan<HazardPrimitive>.Empty,
            ReadOnlySpan<HazardPrimitive>.Empty,
            new Vector2(-5f, 0f),
            new Vector2(5f, 0f),
            isBlink: true,
            isAnchorReturn: true,
            isSurvivalMandatory: false,
            nowSec: 0f,
            safetyMargin: 0.25f));
    }

    [Fact]
    public void PerceptionPipeline_UnboundedAutoRaidwideFilter_KeepsEdgeEscapeCircle()
    {
        var unbounded = ArenaBounds.CreateUnbounded();
        var bigAuto = HazardPrimitive.CreateCircle(Vector2.Zero, 40f, 0f, 5f, id: 1u) with
        {
            ActionId = 100u,
            SourceKind = HazardSourceKind.AutoCast
        };

        // 圆心附近（距边缘 40y > 15y）仍过滤；边缘内侧 5y（距边缘 5y <= 15y）保留用于躲避。
        Assert.True(EncounterPerceptionPipeline.IsUnsafeUnboundedAutoRaidwideCircle(
            in bigAuto, in unbounded, hasPlayerPos: true, Vector2.Zero));
        Assert.False(EncounterPerceptionPipeline.IsUnsafeUnboundedAutoRaidwideCircle(
            in bigAuto, in unbounded, hasPlayerPos: true, new Vector2(35f, 0f)));
    }
}
