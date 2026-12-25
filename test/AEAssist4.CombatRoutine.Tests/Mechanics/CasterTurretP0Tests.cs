using System.Numerics;
using System.Runtime.CompilerServices;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// P0 读条职业炮台求解器回归测试：验证 <see cref="CasterMobilityHints"/> 88 字节 ABI 布局、
/// 4 态读条门控（原地/1-2 步滑步棘轮/规划瞬发/紧急打断）、异步轨迹时间字段保真与稳态零分配。
/// </summary>
public sealed class CasterTurretP0Tests
{
    private static readonly WalkableDomain OpenArena =
        WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));

    [Fact]
    public void CasterMobilityHintsIs88BytesAndDefaultDegradesSafely()
    {
        Assert.Equal(88, Unsafe.SizeOf<CasterMobilityHints>());

        var defaultHints = default(CasterMobilityHints);
        Assert.False(defaultHints.IsAvailable);
        Assert.False(defaultHints.HasActiveStationAnchor);
        Assert.False(defaultHints.CanStayInStationAnchor);
        Assert.False(defaultHints.IsStationAnchorCenterSafe);
        Assert.False(defaultHints.IsStationReturnPathSafe);
        Assert.False(defaultHints.IsTeleportLandingSafe);
        Assert.False(defaultHints.HasStochasticPrior);
        Assert.False(defaultHints.IsMoveToAddOnly);
        Assert.Equal(CasterMovementRegime.TurretHold, defaultHints.Regime);

        var defaultFrame = new CombatRoutine.Contracts.CombatFrame();
        Assert.True(FrameQuery.IsTurretCastAllowed(in defaultFrame));

        Assert.True(FrameQuery.IsTurretCastAllowed(FrameWithRegime(CasterMovementRegime.TurretHold)));
        Assert.True(FrameQuery.IsTurretCastAllowed(FrameWithRegime(CasterMovementRegime.SlidecastRatchet)));
        Assert.False(FrameQuery.IsTurretCastAllowed(FrameWithRegime(CasterMovementRegime.PlannedInstant)));
        Assert.False(FrameQuery.IsTurretCastAllowed(FrameWithRegime(CasterMovementRegime.EmergencyBreak)));
    }

    [Fact]
    public void TurretHoldSuppressesMoveOutsideSlidecastWindowWhenSlackAllowsCurrentCast()
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var config = SolverConfig.CasterTurret;

        // 5s cast large AoE (> 5.2y escape, so 1-2 step slidecast ratchet is infeasible).
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(Vector2.Zero, 6.5f, startSec: 5.0f, endSec: 6.0f)
        ];
        var player = new SolverPlayerState
        {
            Position = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 2.0f,
            SlidecastWindowActive = false,
            EffectiveGcdSec = 2.5f
        };

        var result = solver.Solve(workspace, in OpenArena, hazards, GoalSpec.None(), in player, nowSec: 0f, in config);

        Assert.True(result.PlanNeedsMove);
        Assert.False(result.MovePermittedNow);
        Assert.False(result.NeedsMove);
        Assert.False(result.MustInterruptCast);
        Assert.Equal(CasterMovementRegime.TurretHold, result.Regime);
        Assert.True(result.TimeUntilMandatoryMoveSec > 0f);
    }

    [Fact]
    public void OneStepSlidecastRatchetGatesMoveOn450msSlidecastWindow()
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var config = SolverConfig.CasterTurret;

        // Escape distance ~2.05y (<= 2.60y single-step slidecast cap).
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(-2.0f, 0f), 3.8f, startSec: 3.0f, endSec: 4.0f)
        ];

        var outsideWindow = new SolverPlayerState
        {
            Position = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 1.5f,
            SlidecastWindowActive = false,
            EffectiveGcdSec = 2.5f
        };
        var resOutside = solver.Solve(workspace, in OpenArena, hazards, GoalSpec.None(), in outsideWindow, nowSec: 0f, in config);

        Assert.True(resOutside.PlanNeedsMove);
        Assert.True(resOutside.RequiredMoveDistanceYalms <= 2.60f);
        Assert.Equal(CasterMovementRegime.SlidecastRatchet, resOutside.Regime);
        Assert.Equal((byte)1, resOutside.SlidecastStepsPlanned);
        Assert.False(resOutside.MovePermittedNow);
        Assert.False(resOutside.NeedsMove);
        Assert.False(resOutside.MustInterruptCast);

        var insideWindow = outsideWindow with
        {
            RemainingCastSec = 0.40f,
            SlidecastWindowActive = true
        };
        var resInside = solver.Solve(workspace, in OpenArena, hazards, GoalSpec.None(), in insideWindow, nowSec: 0f, in config);

        Assert.True(resInside.PlanNeedsMove);
        Assert.Equal(CasterMovementRegime.SlidecastRatchet, resInside.Regime);
        Assert.Equal((byte)1, resInside.SlidecastStepsPlanned);
        Assert.True(resInside.MovePermittedNow);
        Assert.True(resInside.NeedsMove);
        Assert.False(resInside.MustInterruptCast);
    }

    [Fact]
    public void TwoStepSlidecastRatchetPlansTwoStepsForMediumEscapeWithSafeMidpoint()
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var config = SolverConfig.CasterTurret;

        // Escape distance ~4.0y along +X, within L0HorizonSafeSec (6.0s) with safe midpoint after 1 GCD.
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(-3.8f, 0f), 7.5f, startSec: 5.5f, endSec: 6.5f)
        ];
        var player = new SolverPlayerState
        {
            Position = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 1.5f,
            SlidecastWindowActive = false,
            EffectiveGcdSec = 2.5f
        };

        var result = solver.Solve(workspace, in OpenArena, hazards, GoalSpec.None(), in player, nowSec: 0f, in config);

        Assert.True(result.PlanNeedsMove);
        Assert.InRange(result.RequiredMoveDistanceYalms, 2.65f, 5.15f);
        Assert.Equal(CasterMovementRegime.SlidecastRatchet, result.Regime);
        Assert.Equal((byte)2, result.SlidecastStepsPlanned);
        Assert.False(result.MustInterruptCast);
    }

    [Fact]
    public void PlannedInstantSelectedWhenRatchetInfeasibleAndSlackNonNegative()
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var config = SolverConfig.CasterTurret;

        // Large escape (> 5.20y) while not casting, with plenty of slack.
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(Vector2.Zero, 6.5f, startSec: 5.0f, endSec: 6.0f)
        ];
        var player = SolverPlayerState.Standing(Vector2.Zero, 6.0f);

        var result = solver.Solve(workspace, in OpenArena, hazards, GoalSpec.None(), in player, nowSec: 0f, in config);

        Assert.True(result.PlanNeedsMove);
        Assert.True(result.RequiredMoveDistanceYalms > 5.20f);
        Assert.True(result.SlackToDeadlineSec >= 0f);
        Assert.Equal(CasterMovementRegime.PlannedInstant, result.Regime);
        Assert.True(result.MovePermittedNow);
        Assert.False(result.MustInterruptCast);
    }

    [Fact]
    public void EmergencyBreakInterruptsCastWhenSlackIsNegativeOutsideSlidecastWindow()
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var config = SolverConfig.CasterTurret;

        // Imminent hit (0.8s) requiring ~6.8y escape -> negative slack.
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(Vector2.Zero, 6.5f, startSec: 0.8f, endSec: 2.0f)
        ];
        var player = new SolverPlayerState
        {
            Position = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 2.0f,
            SlidecastWindowActive = false,
            EffectiveGcdSec = 2.5f
        };

        var result = solver.Solve(workspace, in OpenArena, hazards, GoalSpec.None(), in player, nowSec: 0f, in config);

        Assert.True(result.PlanNeedsMove);
        Assert.True(result.SlackToDeadlineSec < 0f);
        Assert.Equal(CasterMovementRegime.EmergencyBreak, result.Regime);
        Assert.True(result.MovePermittedNow);
        Assert.True(result.NeedsMove);
        Assert.True(result.MustInterruptCast);
    }

    [Fact]
    public void MechanicsSolveDispatcherAsyncPreservesTimeUntilMandatoryMoveAndRegime()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.AsyncSolverEnabled = true;
        var clock = new StopwatchComputeClock();

        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(Vector2.Zero, 6.5f, startSec: 5.0f, endSec: 6.0f)
        ];
        var player = new SolverPlayerState
        {
            Position = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 2.0f,
            SlidecastWindowActive = false,
            EffectiveGcdSec = 2.5f
        };

        // Prime async worker thread.
        _ = dispatcher.SolveFrame(
            in domain,
            in arena,
            hazards,
            GoalSpec.None(),
            in player,
            nowSec: 0f,
            sampledAtMs: 1000L,
            selfVelocityXZ: Vector2.Zero,
            selfFacingRad: 0f,
            allies: ReadOnlySpan<TacticalAllyPose>.Empty,
            playerInDangerHint: true,
            turretModeEnabled: true);

        var committed = SpinWait.SpinUntil(
            () => dispatcher.GetStats().CompletedSolveCount > 0,
            millisecondsTimeout: 5000);
        Assert.True(committed, "Expected background tactical solver to commit at least one plan.");

        var asyncRes = dispatcher.SolveFrame(
            in domain,
            in arena,
            hazards,
            GoalSpec.None(),
            in player,
            nowSec: 0.05f,
            sampledAtMs: 1050L,
            selfVelocityXZ: Vector2.Zero,
            selfFacingRad: 0f,
            allies: ReadOnlySpan<TacticalAllyPose>.Empty,
            playerInDangerHint: false,
            turretModeEnabled: true);

        Assert.Equal(MechanicsSolveMode.AsyncCommitted, dispatcher.LastSolveMode);
        Assert.True(asyncRes.PlanNeedsMove);
        Assert.False(asyncRes.MovePermittedNow);
        Assert.False(asyncRes.MustInterruptCast);
        Assert.Equal(CasterMovementRegime.TurretHold, asyncRes.Regime);
        Assert.True(asyncRes.TimeUntilMandatoryMoveSec > 0f);
    }

    [Fact]
    public void HybridAvoidanceSolverCasterTurretSteadyStateAllocatesZeroBytes()
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var config = SolverConfig.CasterTurret;
        var player = new SolverPlayerState
        {
            Position = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 1.5f,
            SlidecastWindowActive = false,
            EffectiveGcdSec = 2.5f
        };
        HazardPrimitive[] hazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(-2.0f, 0f), 3.8f, startSec: 3.0f, endSec: 4.0f)
        ];

        // Warm up JIT and internal workspace buffers.
        _ = solver.Solve(workspace, in OpenArena, hazards, GoalSpec.None(), in player, nowSec: 0f, in config);
        _ = solver.Solve(workspace, in OpenArena, hazards, GoalSpec.None(), in player, nowSec: 0.1f, in config);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 64; i++)
        {
            _ = solver.Solve(workspace, in OpenArena, hazards, GoalSpec.None(), in player, nowSec: 0.01f * i, in config);
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
    }

    private static CombatRoutine.Contracts.CombatFrame FrameWithRegime(CasterMovementRegime regime) => new()
    {
        WorldHints = new WorldHints
        {
            CasterMobility = new CasterMobilityHints
            {
                Regime = regime,
                Flags = CasterMobilityFlags.IsAvailable
            }
        }
    };
}
