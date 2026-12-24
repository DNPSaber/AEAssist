using System.Numerics;
using AEAssist4.Config;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>
/// 异步避险调度器与运动仲裁器端到端防冻结回归测试：复现 T1208 Herpekaris 的 t=87.281s 圆 AoE 边缘停滞
/// 与 t=51.519s 紧迫 AoE 落入 Unavoidable dist=0 冻结两类真实场景，确保仲裁器持续驱动直至严格脱险。
/// </summary>
public sealed class AvoidancePipelineRegressionTests
{
    private static readonly ArenaBounds HerpekarisArena =
        ArenaBounds.CreateRect(new Vector2(-88f, -180f), halfWidthYalms: 17.5f, halfLengthYalms: 17.5f, rotationRadians: 0f, playerEdgeInsetYalms: 0.5f);

    [Fact]
    public void AsyncDispatcherAndMovementArbiterEscapeT1208CircleAoeWithoutEdgeFreeze()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = true;
        config.Mechanics.Coop.SafetyMarginYalms = 0.25f;
        config.Mechanics.Coop.ArrivalDeadbandYalms = 0.30f;

        var clock = new StopwatchComputeClock();
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);

        var hazardCenter = new Vector2(-84.0f, -182.0f);
        const float hazardRadius = 6.0f;
        var startPos = new Vector2(-80.0f, -182.0f);

        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = new Vector3(startPos.X, 0f, startPos.Y) });
        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world);
        var arbiter = new MovementArbiter(movement, navigation)
        {
            ArrivalDeadbandYalms = config.Mechanics.Coop.ArrivalDeadbandYalms
        };

        var domain = WalkableDomain.FromArena(HerpekarisArena);
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(hazardCenter, hazardRadius, startSec: 4.6f, endSec: 5.6f, id: 38518u)
        ];

        var lastPos = startPos;
        var escaped = false;
        const int stepMs = 50;

        for (var step = 0; step < 30; step++)
        {
            var nowMs = 1_000L + (step * stepMs);
            var nowSec = step * (stepMs / 1000f);
            var pos3D = world.Player.PositionYalms;
            var posXZ = new Vector2(pos3D.X, pos3D.Z);
            var velXZ = step == 0 ? Vector2.Zero : (posXZ - lastPos) / (stepMs / 1000f);
            lastPos = posXZ;

            var playerState = SolverPlayerState.Standing(posXZ, 6.0f);
            var signedDist = Vector2.Distance(posXZ, hazardCenter) - hazardRadius;
            var isUnsafe = signedDist < config.Mechanics.Coop.SafetyMarginYalms;

            var result = dispatcher.SolveFrame(
                in domain,
                in HerpekarisArena,
                hazards,
                GoalSpec.None(),
                in playerState,
                nowSec,
                sampledAtMs: nowMs,
                selfVelocityXZ: velXZ,
                selfFacingRad: 0f,
                allies: ReadOnlySpan<TacticalAllyPose>.Empty,
                playerInDangerHint: isUnsafe,
                turretModeEnabled: false);

            var micro = result.NeedsMove
                ? MicroMovementRequest.FromSolverResult(in result, pos3D.Y, hasActiveHazard: true, isTurretMode: false)
                : MicroMovementRequest.None;
            var decision = arbiter.Update(pos3D, in micro, MacroMovementRequest.None, nowSec);

            if (isUnsafe)
            {
                Assert.True(
                    result.NeedsMove,
                    $"Player still unsafe (sdf={signedDist:F3} < {config.Mechanics.Coop.SafetyMarginYalms:F2}) at step={step}, tier={result.Tier}");
                Assert.True(
                    Vector2.Distance(posXZ, result.NextWaypoint) > arbiter.ArrivalDeadbandYalms,
                    $"NextWaypoint must clear ArrivalDeadband while unsafe at step={step}, dist={Vector2.Distance(posXZ, result.NextWaypoint):F3}");
                Assert.True(
                    decision.LocalMovementActive,
                    $"MovementArbiter stopped prematurely while player still unsafe at step={step} (sdf={signedDist:F3})");
            }
            else
            {
                escaped = true;
                break;
            }

            movement.Step(stepMs);
            if (step == 0)
            {
                _ = SpinWait.SpinUntil(() => dispatcher.GetStats().CompletedSolveCount > 0, millisecondsTimeout: 500);
            }
        }

        Assert.True(escaped, "Player failed to reach strictly outside R + SafetyMarginYalms before deadline.");
        var finalPos = new Vector2(world.Player.PositionYalms.X, world.Player.PositionYalms.Z);
        Assert.True(Vector2.Distance(finalPos, hazardCenter) >= hazardRadius + config.Mechanics.Coop.SafetyMarginYalms);
    }

    [Fact]
    public void AsyncDispatcherUrgentUnavoidableHazardNeverCollapsesTargetToZeroDistance()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = true;
        config.Mechanics.Coop.SafetyMarginYalms = 0.25f;
        config.Mechanics.Coop.ArrivalDeadbandYalms = 0.30f;

        var clock = new StopwatchComputeClock();
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);

        var startPos = new Vector2(-76.94f, -177.29f);
        var hazardCenter = new Vector2(-79.5f, -175.0f);
        const float hazardRadius = 7.0f;

        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = new Vector3(startPos.X, 0f, startPos.Y) });
        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world);
        var arbiter = new MovementArbiter(movement, navigation)
        {
            ArrivalDeadbandYalms = config.Mechanics.Coop.ArrivalDeadbandYalms
        };

        var domain = WalkableDomain.FromArena(HerpekarisArena);
        // Detonates at t=0.55s: outside ImminentHazardHorizonSec (0.30s) at t=0..0.20s so SyncRealtimeGuard stays in
        // AsyncCommitted mode, while StartSec - SnapshotCushionSec = 0.10s forces Unavoidable on the async worker.
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(hazardCenter, hazardRadius, startSec: 0.55f, endSec: 2.00f, id: 36466u)
        ];

        var observedAsyncCommit = false;
        var observedAsyncUnavoidable = false;
        var lastPos = startPos;
        const int stepMs = 20;

        for (var step = 0; step < 10; step++)
        {
            var nowMs = 51_500L + (step * stepMs);
            var nowSec = step * (stepMs / 1000f);
            var pos3D = world.Player.PositionYalms;
            var posXZ = new Vector2(pos3D.X, pos3D.Z);
            var signedDist = Vector2.Distance(posXZ, hazardCenter) - hazardRadius;
            if (signedDist >= config.Mechanics.Coop.SafetyMarginYalms)
                break;

            var velXZ = step == 0 ? Vector2.Zero : (posXZ - lastPos) / (stepMs / 1000f);
            lastPos = posXZ;
            var playerState = SolverPlayerState.Standing(posXZ, 6.0f);

            var result = dispatcher.SolveFrame(
                in domain,
                in HerpekarisArena,
                hazards,
                GoalSpec.None(),
                in playerState,
                nowSec,
                sampledAtMs: nowMs,
                selfVelocityXZ: velXZ,
                selfFacingRad: 0f,
                allies: ReadOnlySpan<TacticalAllyPose>.Empty,
                playerInDangerHint: true,
                turretModeEnabled: false);

            if (dispatcher.LastSolveMode == MechanicsSolveMode.AsyncCommitted)
            {
                observedAsyncCommit = true;
                if (result.Tier == SolveTier.Unavoidable)
                    observedAsyncUnavoidable = true;
            }

            Assert.True(result.NeedsMove, $"NeedsMove collapsed to false at t={nowSec:F2}s (tier={result.Tier})");
            Assert.True(
                Vector2.Distance(posXZ, result.TargetPoint) > arbiter.ArrivalDeadbandYalms,
                $"TargetPoint collapsed near playerPos at t={nowSec:F2}s (tier={result.Tier}, dist={Vector2.Distance(posXZ, result.TargetPoint):F3})");
            Assert.True(
                Vector2.Distance(posXZ, result.NextWaypoint) > arbiter.ArrivalDeadbandYalms,
                $"NextWaypoint collapsed near playerPos at t={nowSec:F2}s (tier={result.Tier}, dist={Vector2.Distance(posXZ, result.NextWaypoint):F3})");

            var micro = MicroMovementRequest.FromSolverResult(in result, pos3D.Y, hasActiveHazard: true, isTurretMode: false);
            var decision = arbiter.Update(pos3D, in micro, MacroMovementRequest.None, nowSec);
            Assert.True(
                decision.LocalMovementActive,
                $"MovementArbiter froze at t={nowSec:F2}s (tier={result.Tier}, lock={arbiter.LastLockReason})");

            if (step == 0)
            {
                _ = SpinWait.SpinUntil(() => dispatcher.GetStats().CompletedSolveCount > 0, millisecondsTimeout: 1000);
            }

            movement.Step(stepMs);
        }

        Assert.True(observedAsyncCommit, "Expected at least one AsyncCommitted evaluation during urgent hazard window.");
        Assert.True(observedAsyncUnavoidable, "Expected AsyncCommitted Unavoidable plan to steer without dist=0 collapse.");
    }

    [Fact]
    public void BuildResultFromPlanUsesActiveSegmentWaypointAndPreservesFiniteMandatoryMoveTime()
    {
        var plan = new CommittedTrajectoryPlan
        {
            IsValid = true,
            NeedsMove = true,
            PlanNeedsMove = true,
            MovePermittedNow = true,
            SolvedAtSec = 1.0f,
            TimeUntilMandatoryMoveSec = 3.5f,
            SlackToDeadlineSec = 2.8f,
            TargetPointXZ = new Vector2(2.0f, 4.0f),
            SegmentCount = 2
        };
        plan.Segments[0] = new TrajectorySegment
        {
            StartXZ = Vector2.Zero,
            EndXZ = new Vector2(2.0f, 0f),
            ArriveAtSec = 1.333f,
            DepartAtSec = 1.333f,
            MoveMode = TrajectoryMoveMode.Run
        };
        plan.Segments[1] = new TrajectorySegment
        {
            StartXZ = new Vector2(2.0f, 0f),
            EndXZ = new Vector2(2.0f, 4.0f),
            ArriveAtSec = 2.0f,
            DepartAtSec = 2.0f,
            MoveMode = TrajectoryMoveMode.Run
        };

        var guardDecision = new RealtimeGuardDecision
        {
            Reason = RealtimeGuardReason.TrackingCommittedPlan,
            NeedsMove = true,
            TargetPointXZ = new Vector2(2.0f, 4.0f)
        };
        var player = SolverPlayerState.Standing(new Vector2(2.0f, 1.0f), 6.0f);

        var result = MechanicsSolveDispatcher.BuildResultFromPlan(plan, in guardDecision, in player, nowSec: 1.50f);

        Assert.True(result.NeedsMove);
        Assert.Equal(new Vector2(2.0f, 4.0f), result.NextWaypoint);
        Assert.Equal(new Vector2(2.0f, 4.0f), result.TargetPoint);
        Assert.InRange(result.TimeUntilMandatoryMoveSec, 2.95f, 3.05f);
    }
}
