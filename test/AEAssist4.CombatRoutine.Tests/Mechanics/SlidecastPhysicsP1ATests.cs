using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// V2.0 黑魔炮台 P1-A 滑步物理、多步棘轮、外圈避险偏置与刹停握手回归测试。
/// </summary>
[Collection(RuntimePerfCollection.Name)]
public sealed class SlidecastPhysicsP1ATests
{
    private const float Tol = 1e-3f;
    private static readonly WalkableDomain Circle20Arena =
        WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));

    [Theory]
    [InlineData(0.0f, 2.5f, 0.45f, 6.0f, 0.0f, 2.5f, 15.0f)]
    [InlineData(1.5f, 2.5f, 0.45f, 6.0f, 1.05f, 1.45f, 8.70f)]
    [InlineData(1.75f, 2.5f, 0.45f, 6.0f, 1.30f, 1.20f, 7.20f)]
    [InlineData(2.0f, 2.5f, 0.45f, 6.0f, 1.55f, 0.95f, 5.70f)]
    [InlineData(1.70f, 2.125f, 0.45f, 6.0f, 1.25f, 0.875f, 5.25f)]
    [InlineData(2.5f, 2.5f, 0.45f, 6.0f, 2.05f, 0.45f, 2.70f)]
    [InlineData(3.0f, 2.5f, 0.45f, 6.0f, 2.55f, 0.45f, 2.70f)]
    [InlineData(3.5f, 2.5f, 0.45f, 6.0f, 3.05f, 0.45f, 2.70f)]
    [InlineData(2.5f, 2.5f, 0.45f, 7.8f, 2.05f, 0.45f, 3.51f)]
    [InlineData(2.0f, 2.5f, 0.45f, 7.8f, 1.55f, 0.95f, 7.41f)]
    [InlineData(1.5f, 2.5f, 0.45f, 7.8f, 1.05f, 1.45f, 11.31f)]
    public void ComputeCastMoveBudgetMatchesExactSlidecastPhysics(
        float castSec,
        float gcdSec,
        float slideWinSec,
        float speedYps,
        float expectedLockedSec,
        float expectedFreeMoveSec,
        float expectedStepReachYalms)
    {
        HybridAvoidanceSolver.ComputeCastMoveBudget(
            castSec, gcdSec, slideWinSec, speedYps,
            out var lockedSec, out var freeMoveSec, out var stepReachYalms);

        Assert.InRange(lockedSec, expectedLockedSec - Tol, expectedLockedSec + Tol);
        Assert.InRange(freeMoveSec, expectedFreeMoveSec - Tol, expectedFreeMoveSec + Tol);
        Assert.InRange(stepReachYalms, expectedStepReachYalms - Tol, expectedStepReachYalms + Tol);
    }

    [Fact]
    public void SprintRemovesArtificialTwoPointSixSingleStepSlidecastClamp()
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var config = SolverConfig.CasterTurret;

        // Escape ~3.2y (> legacy 2.60y clamp, <= 3.51y Sprint pure slidecast).
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(-3.0f, 0f), 5.9f, startSec: 4.0f, endSec: 5.0f)
        ];
        var player = new SolverPlayerState
        {
            Position = Vector2.Zero,
            MoveSpeedYalmsPerSec = 7.8f,
            IsCasting = true,
            RemainingCastSec = 0.40f,
            SlidecastWindowActive = true,
            EffectiveGcdSec = 2.5f
        };

        var result = solver.Solve(workspace, in Circle20Arena, hazards, GoalSpec.None(), in player, nowSec: 0f, in config);

        Assert.True(result.PlanNeedsMove);
        Assert.InRange(result.RequiredMoveDistanceYalms, 2.75f, 3.50f);
        Assert.Equal(CasterMovementRegime.SlidecastRatchet, result.Regime);
        Assert.Equal((byte)1, result.SlidecastStepsPlanned);
        Assert.True(result.MovePermittedNow);
        Assert.False(result.MustInterruptCast);
    }

    [Theory]
    [InlineData(7.2f, 3)]
    [InlineData(9.6f, 4)]
    public void RatchetChainsThreeAndFourStepsWithZeroHeapAllocation(float hazardRadius, int expectedSteps)
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var config = SolverConfig.CasterTurret with { L0HorizonSafeSec = 15.0f };

        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(Vector2.Zero, hazardRadius, startSec: 12.0f, endSec: 13.0f)
        ];
        var player = new SolverPlayerState
        {
            Position = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 1.0f,
            SlidecastWindowActive = false,
            EffectiveGcdSec = 2.5f
        };

        // Warmup before allocation measurement.
        var warmup = solver.Solve(workspace, in Circle20Arena, hazards, GoalSpec.None(), in player, nowSec: 0f, in config);
        Assert.Equal(CasterMovementRegime.SlidecastRatchet, warmup.Regime);
        Assert.Equal((byte)expectedSteps, warmup.SlidecastStepsPlanned);
        Assert.False(warmup.MustInterruptCast);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 64; i++)
        {
            _ = solver.Solve(workspace, in Circle20Arena, hazards, GoalSpec.None(), in player, nowSec: 0f, in config);
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, allocated);
    }

    [Fact]
    public void OuterRimTiebreakerPrefersInwardDodgeWithoutTriggeringStayOrPullingOutOfLeyLines()
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var config = SolverConfig.CasterTurret;

        // 1. Dodging from r = 17.0y: symmetric narrow rect leaves equidistant inward (-X) and outward (+X, r > 18y) safe points.
        var nearEdgeStart = new Vector2(17.0f, 0f);
        ReadOnlySpan<HazardPrimitive> rectThreat =
        [
            HazardPrimitive.CreateRect(
                nearEdgeStart,
                facingRadians: 0f,
                lengthYalms: 10f,
                halfWidthYalms: 1.5f,
                backLengthYalms: 10f,
                startSec: 2.0f,
                endSec: 4.0f)
        ];
        var dodgingPlayer = SolverPlayerState.Standing(nearEdgeStart, 6.0f);
        var dodgeResult = solver.Solve(workspace, in Circle20Arena, rectThreat, GoalSpec.None(), in dodgingPlayer, nowSec: 0f, in config);

        Assert.True(dodgeResult.PlanNeedsMove);
        Assert.True(
            dodgeResult.TargetPoint.X < nearEdgeStart.X,
            $"Expected inward dodge (< {nearEdgeStart.X:F2}), got {dodgeResult.TargetPoint}.");

        // 2. Stationary and safe near outer edge (r = 18.5y): NEVER triggers movement.
        var safeEdgePos = new Vector2(18.5f, 0f);
        var stayPlayer = SolverPlayerState.Standing(safeEdgePos, 6.0f);
        var stayResult = solver.Solve(
            workspace, in Circle20Arena, ReadOnlySpan<HazardPrimitive>.Empty, GoalSpec.None(), in stayPlayer, nowSec: 0f, in config);

        Assert.False(stayResult.PlanNeedsMove);
        Assert.False(stayResult.NeedsMove);
        Assert.Equal(SolveTier.L0Stay, stayResult.Tier);

        // 3. Active Ley Lines near outer edge: outer-rim penalty (<= 7.5) never overrides LeyLinesCliffPenalty (50.0).
        var llCenter = new Vector2(17.5f, 0f);
        var llZones = SpatialValueZoneSet.Empty;
        var llZone = SpatialValueZone.CreateCircle(
            1u, llCenter, 2.85f, 50.0f, ZonePriorityLayer.SelfAnchor,
            ZoneFlags.IsPrimarySelfAnchor | ZoneFlags.SampleBoundaryRing | ZoneFlags.IntersectActiveHazards | ZoneFlags.SuppressExtraClearance | ZoneFlags.RelaxNonExactGoal,
            edgeSoftWeightScale: 0.15f, safeHorizonSec: 10f, boundarySampleCount: 12);
        llZones.TryAdd(in llZone);
        var llPlayer = new SolverPlayerState
        {
            Position = llCenter,
            MoveSpeedYalmsPerSec = 6.0f,
            EffectiveGcdSec = 2.5f,
            ValueZones = llZones
        };
        ReadOnlySpan<HazardPrimitive> llHazard =
        [
            HazardPrimitive.CreateCircle(new Vector2(15.2f, 0f), 2.8f, startSec: 2.0f, endSec: 4.0f)
        ];
        var llResult = solver.Solve(workspace, in Circle20Arena, llHazard, GoalSpec.None(), in llPlayer, nowSec: 0f, in config);

        Assert.True(llResult.PlanNeedsMove);
        Assert.True(llResult.StayedInStationAnchor);
        Assert.True(Vector2.Distance(llResult.TargetPoint, llCenter) <= 2.87f);
    }

    [Theory]
    [InlineData(0.421f, 1.964f, 3.888f, 0.711f, false, null, false)]
    [InlineData(0.321f, 1.821f, 3.895f, 0.272f, false, null, false)]
    [InlineData(0.421f, 1.821f, 3.888f, 0.711f, false, null, false)]
    [InlineData(0f, 1.964f, 3.5f, 0.711f, false, null, true)]
    [InlineData(0.321f, 1.964f, 0.15f, 0.711f, false, null, true)]
    [InlineData(0.321f, 1.964f, 3.888f, 0.711f, true, null, true)]
    [InlineData(0.321f, 1.964f, 3.888f, 4f, false, null, true)]
    [InlineData(0.321f, 2.45f, 3.888f, 0.711f, false, null, true)]
    [InlineData(0.321f, 1.821f, 3.888f, 0.711f, false, 0.25f, true)]
    [InlineData(0.321f, 1.821f, 3.888f, 0.711f, false, 0.60f, true)]
    public void MicroWalkWaitsForCastEndOnlyWhenTheStepFitsAfterward(
        float remainingSec, float totalSec, float slackSec, float pathLength,
        bool mustInterrupt, float? newHazardInSec, bool expectWalk)
    {
        var start = new Vector2(83.895f, 108.405f);
        var target = start + Vector2.Normalize(new Vector2(83.8635f, 109.1155f) - start) * pathLength;
        var position = new Vector3(start.X, 0f, start.Y);
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f));
        var perception = new PerceptionFrameSnapshot { NowSec = 206.079f, PlayerPos3D = position, PlayerXZ = start };
        var player = SolverPlayerState.Standing(start) with
        {
            IsCasting = remainingSec > 0f,
            RemainingCastSec = remainingSec,
            SlidecastWindowActive = remainingSec > 0f,
            CurrentCastTotalSec = totalSec,
            EffectiveGcdSec = 2.45f
        };
        var objective = new CombatObjectiveFrameOutput { IsTurretMode = true, IsCasting = player.IsCasting, PlayerState = player };
        var solve = new TacticalSolveFrameOutput
        {
            Domain = domain,
            PlayerInDangerHint = true,
            Result = new SolverResult
            {
                Tier = SolveTier.L0Analytic,
                Regime = CasterMovementRegime.SlidecastRatchet,
                NeedsMove = true,
                PlanNeedsMove = true,
                MovePermittedNow = true,
                MustInterruptCast = mustInterrupt,
                TargetPoint = target,
                NextWaypoint = target,
                PathLengthYalms = pathLength,
                EstimatedTravelSec = pathLength / player.MoveSpeedYalmsPerSec,
                SlackToDeadlineSec = slackSec,
                TimeUntilMandatoryMoveSec = slackSec + 0.45f,
                EarliestThreatSec = perception.NowSec + 4.612f
            }
        };
        var spread = HazardPrimitive.CreateCircle(new Vector2(84.201f, 101.308f), 6f, 210.691f, 211.4f, id: 45896u);
        ReadOnlySpan<HazardPrimitive> hazards = newHazardInSec is { } delay
            ? [spread, HazardPrimitive.CreateCircle(start, 0.4f, perception.NowSec + delay, perception.NowSec + 1f)]
            : [spread];
        var request = WalkAndFacingArbiterSystem.BuildMicroRequest(
            in perception, in objective, in solve, in domain, hazards, [], LatencyBudgetModel.Default, default, default,
            controlMove: true, takeoverActive: true, hasActiveHazardOrBranch: true, hasActiveBranchMask: false,
            mobilityRequestedPreFacing: false, holdPositionForPreFacing: false, effectiveLockedFacingRad: null, safetyMarginYalms: 0.25f);
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = position });
        var movement = new MockMemApiMovement(world);
        var arbiter = new MovementArbiter(movement, new MockMemApiNavigation(world));
        var previousWalk = new MicroMovementRequest(true, true, position + Vector3.UnitZ);
        Assert.True(arbiter.Update(position, in previousWalk, MacroMovementRequest.None, perception.NowSec - 0.016f).LocalMovementActive);
        var decision = arbiter.Update(position, in request, MacroMovementRequest.None, perception.NowSec);

        Assert.Equal(MovementOwner.MicroSolver, decision.Owner);
        Assert.Equal(expectWalk, decision.LocalMovementActive);
        Assert.Equal(expectWalk, movement.IsOverrideActive);
    }

    [Fact]
    public void StopFlushNeverStopsInstantNextGcdAndStopsHardcastInsideMargin()
    {
        Assert.Equal(35, MovementArbiter.ClampStopFlushMarginMs(10));
        Assert.Equal(60, MovementArbiter.ClampStopFlushMarginMs(60));
        Assert.Equal(100, MovementArbiter.ClampStopFlushMarginMs(250));

        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero });
        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world);
        var arbiter = new MovementArbiter(movement, navigation);

        // Instant next GCD (PlannedNextCastMs == 0): NEVER stops even at gcdRemainingMs == 10 or 0.
        var instantReq = new MicroMovementRequest(
            IsActive: true,
            HasActiveHazard: true,
            TargetPoint3D: new Vector3(10f, 0f, 0f),
            IsTurretMode: true,
            NeedStopBeforeNextCast: false,
            StopFlushMarginMs: 60,
            PlannedNextCastMs: 0);
        var dInstant = arbiter.Update(Vector3.Zero, in instantReq, MacroMovementRequest.None, nowSec: 1.0f, gcdRemainingMs: 10f);
        Assert.True(dInstant.LocalMovementActive);
        Assert.False(dInstant.StopFlushActive);
        Assert.False(arbiter.IsStopFlushActive);
        Assert.True(movement.IsOverrideActive);

        // Even if flag were set with PlannedNextCastMs == 0, still never stops.
        var instantFlagged = instantReq with { NeedStopBeforeNextCast = true, PlannedNextCastMs = 0 };
        var dInstantFlagged = arbiter.Update(Vector3.Zero, in instantFlagged, MacroMovementRequest.None, nowSec: 1.05f, gcdRemainingMs: 0f);
        Assert.True(dInstantFlagged.LocalMovementActive);
        Assert.False(dInstantFlagged.StopFlushActive);
        Assert.True(movement.IsOverrideActive);

        // Hardcast next GCD (PlannedNextCastMs == 2000): keeps moving above margin, stops inside margin.
        var hardcastReq = new MicroMovementRequest(
            IsActive: true,
            HasActiveHazard: true,
            TargetPoint3D: new Vector3(10f, 0f, 0f),
            IsTurretMode: true,
            NeedStopBeforeNextCast: true,
            StopFlushMarginMs: 60,
            PlannedNextCastMs: 2000);
        var dAdvancing = arbiter.Update(Vector3.Zero, in hardcastReq, MacroMovementRequest.None, nowSec: 1.1f, gcdRemainingMs: 200f);
        Assert.True(dAdvancing.LocalMovementActive);
        Assert.False(dAdvancing.StopFlushActive);
        Assert.True(movement.IsOverrideActive);

        var dFlush = arbiter.Update(Vector3.Zero, in hardcastReq, MacroMovementRequest.None, nowSec: 1.2f, gcdRemainingMs: 40f);
        Assert.False(dFlush.LocalMovementActive);
        Assert.True(dFlush.StopFlushActive);
        Assert.True(arbiter.IsStopFlushActive);
        Assert.Equal(MovementLockReason.MicroStopFlush, arbiter.LastLockReason);
        Assert.False(movement.IsOverrideActive);

        // EmergencyBreak overrides stop-flush so lethal escapes are never delayed.
        var emergencyReq = hardcastReq with { AllowEmergencyBreak = true };
        var dEmergency = arbiter.Update(Vector3.Zero, in emergencyReq, MacroMovementRequest.None, nowSec: 1.25f, gcdRemainingMs: 20f);
        Assert.True(dEmergency.LocalMovementActive);
        Assert.False(dEmergency.StopFlushActive);
        Assert.True(movement.IsOverrideActive);
    }

    [Fact]
    public void CombatSchedulerStopFlushDefersCastableGcdWhileAllowingOgcdAndSubmitsInsideMargin()
    {
        var hardcast = Intent(10, ActionLane.Gcd);
        var weave = Intent(20, ActionLane.Ogcd);
        ActionStateSnapshot[] spells =
        [
            ItemState(hardcast.ActionKey, 0) with { CastTimeMs = 2_000, ResolvedId = 10 },
            ItemState(weave.ActionKey, 0) with { CastTimeMs = 0, ResolvedId = 20 }
        ];

        var scheduler = new CombatScheduler();
        var host = new Host();
        using var rotation = new ScriptedRotation(
            [new("spell", ResolverLane.Gcd), new("weave", ResolverLane.Ogcd)],
            [
                ResolverResult.Execute(hardcast),
                ResolverResult.Execute(weave),
                ResolverResult.Execute(hardcast)
            ]);

        scheduler.SetStopFlushState(needStopBeforeNextCast: true, stopFlushMarginMs: 60, plannedNextCastMs: 2_000);

        // gcdRemainingMs = 200 (> 60): castable GCD is deferred, oGCD weave is allowed if gap permits.
        WithFrame(frame => scheduler.ExecuteFrame(
            frame with { ActionStates = spells },
            State(100, gcd: 200, animationLock: 0, duration: 2_500),
            host, rotation, true, false), nowMs: 100);
        Assert.Empty(scheduler.Attempts);
        var block = Assert.IsType<CastBlockVerdict>(scheduler.Verdicts.LastCastBlock);
        Assert.True(block.Movement);
        Assert.Equal(2_000L, block.CastTimeMs);

        // At gcdRemainingMs = 1_200 (> 60) with animation lock free, oGCD weave proceeds even while castable GCD is deferred.
        WithFrame(frame => scheduler.ExecuteFrame(
            frame with { ActionStates = spells },
            State(110, gcd: 1_200, animationLock: 0, duration: 2_500),
            host, rotation, true, false), nowMs: 110);
        Assert.Equal(20u, Assert.Single(scheduler.Attempts).ActualId);

        // Confirm the in-flight oGCD so the server-ack barrier clears, then enter stop-flush margin (gcdRemainingMs <= 60).
        var weaveAck = new CombatEvent(CombatEventKind.ActionEffect, 7, 20, 111, 2, 1);
        WithFrame(frame => scheduler.ExecuteFrame(
            frame with { ActionStates = spells },
            State(300, gcd: 40, animationLock: 0, duration: 2_500, cycle: 2),
            host, rotation, true, false), [weaveAck], nowMs: 300);
        Assert.Equal(new uint[] { 20, 10 }, scheduler.Attempts.Select(a => a.ActualId));
    }
}
