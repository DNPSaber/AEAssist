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
[Collection(RuntimePerfCollection.Name)]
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

    [Fact]
    public void KnownNextCastDelaysR2_WhileLegacyCastBudgetCarriesNoSlideCredit()
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var config = SolverConfig.CasterTurret with { SlidecastWindowSec = 0.40f, MaxRatchetSteps = 4 };
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(Vector2.Zero, 6.5f, startSec: 5.0f, endSec: 6.0f)
        ];
        var standing = SolverPlayerState.Standing(Vector2.Zero, 6.0f);

        // 无下一发可信计划：保留原 R2 PlannedInstant（CasterTurretP0Tests.cs:155-176 行为不变）。
        var baseline = solver.Solve(workspace, in OpenArena, hazards, GoalSpec.None(), in standing, 0f, in config);
        Assert.Equal(CasterMovementRegime.PlannedInstant, baseline.Regime);
        Assert.True(baseline.NeedsMove);
        var slack = baseline.SlackToDeadlineSec;
        Assert.True(slack > 1.0f);

        // 已知下一发可信可滑步读条：仅靠 0.4s 滑步信用才能装进纯驻留预算 → 延迟移动（先读条再走）。
        var nextCastSec = slack + 0.25f;
        var withCredibleCast = standing with { NextCastDurationSec = nextCastSec, NextCastSlidecastEligible = true };
        var delayed = solver.Solve(workspace, in OpenArena, hazards, GoalSpec.None(), in withCredibleCast, 0f, in config);
        Assert.Equal(CasterMovementRegime.TurretHold, delayed.Regime);
        Assert.False(delayed.NeedsMove);
        Assert.False(delayed.MovePermittedNow);
        Assert.False(delayed.MustInterruptCast);
        // 旧字段只发布纯驻留（不包含滑步信用），因此不会因可滑步把 3200ms 定身一起放宽。
        Assert.InRange(delayed.TimeUntilMandatoryMoveSec, delayed.SlackToDeadlineSec - 0.02f, delayed.SlackToDeadlineSec + 0.02f);
        Assert.True(delayed.TimeUntilMandatoryMoveSec < nextCastSec);

        // 同一读条若未确认可滑步：装不进纯驻留，仍走原 R2 即时移动。
        var noSlideCredit = standing with { NextCastDurationSec = nextCastSec, NextCastSlidecastEligible = false };
        var immediate = solver.Solve(workspace, in OpenArena, hazards, GoalSpec.None(), in noSlideCredit, 0f, in config);
        Assert.Equal(CasterMovementRegime.PlannedInstant, immediate.Regime);
        Assert.True(immediate.NeedsMove);

        // 适配器同源输出：纯驻留与旧保守读条上限同源，旧字段不含滑步信用。
        var adapted = MechanicsSolverHintsAdapter.Convert(
            in delayed,
            MechanicsSolverHintsContext.Create(0L) with { EffectiveMoveSpeedYalmsPerSec = 6f });
        Assert.NotNull(adapted.WorldHints.MaxStationaryMs);
        var expectedDwell = (long)MathF.Floor(delayed.SlackToDeadlineSec * 1000f);
        Assert.InRange(adapted.WorldHints.MaxStationaryMs!.Value, expectedDwell - 2, expectedDwell + 2);
        Assert.True(adapted.WorldHints.MaxCastTimeMs < (long)MathF.Ceiling(nextCastSec * 1000f));
        Assert.False(adapted.HoldCasts);
    }

    [Fact]
    public void SnapshotCushionMasksRttInSlack_OnlyThinCushionLetsRttChangeDepartureTime()
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        HazardPrimitive[] hazards =
        [
            HazardPrimitive.CreateCircle(Vector2.Zero, 6.5f, startSec: 5.0f, endSec: 6.0f)
        ];
        var standing = SolverPlayerState.Standing(Vector2.Zero, 6.0f);

        SolverResult Solve(SolverConfig config, float rttMs)
        {
            var budget = new LatencyBudgetModel(rttMs, hasRttSample: true);
            return solver.Solve(
                workspace,
                in OpenArena,
                hazards,
                GoalSpec.None(),
                in standing,
                0f,
                in config,
                computeClock: null,
                ReadOnlySpan<BranchSafeRegion>.Empty,
                activeBranchMask: 0,
                resolvedBranchId: 0,
                goalDeadlineSec: float.PositiveInfinity,
                in budget);
        }

        // 默认 450ms 快照缓冲主导：RTT 70ms→200ms 的退出预算差被遮蔽，两次纯驻留余量完全一致。
        var cushioned = SolverConfig.CasterTurret with { SnapshotCushionSec = 0.45f };
        var lowRtt = Solve(cushioned, 20f);
        var highRtt = Solve(cushioned, 150f);
        Assert.Equal(lowRtt.SlackToDeadlineSec, highRtt.SlackToDeadlineSec, 3);

        // 对照：把快照缓冲压到 100ms，RTT 才真正成为主导项（证明输入未被丢弃，只是此前被遮蔽）。
        var thin = cushioned with { SnapshotCushionSec = 0.10f };
        var thinLow = Solve(thin, 20f);
        var thinHigh = Solve(thin, 150f);
        Assert.True(thinHigh.SlackToDeadlineSec < thinLow.SlackToDeadlineSec - 0.05f);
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
