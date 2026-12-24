using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 纯库 AEAssist4.Mechanics 深度审计修复回归测试（覆盖 M-01..M-10 与 A-13）。
/// </summary>
public sealed class MechanicsLibAuditFixesTests
{
    private static readonly ArenaBounds StandardRectArena =
        ArenaBounds.CreateRect(Vector2.Zero, halfWidthYalms: 20f, halfLengthYalms: 20f, playerEdgeInsetYalms: 0.5f);

    private sealed class FixedClock : IComputeClock
    {
        public long ElapsedMicroseconds { get; set; }
    }

    private sealed class SlowConcurrencyCheckingKernel : ITacticalSolveKernel, IDisposable
    {
        private int _inFlight;
        private int _maxConcurrent;
        private int _solveCount;
        private long _lastSolvedSampledAtMs;
        private readonly ManualResetEventSlim _firstSolveEntered = new(false);
        private readonly ManualResetEventSlim _releaseFirstSolve = new(false);
        private int _blockedOnce;

        public int MaxConcurrent => Volatile.Read(ref _maxConcurrent);
        public int SolveCount => Volatile.Read(ref _solveCount);
        public long LastSolvedSampledAtMs => Volatile.Read(ref _lastSolvedSampledAtMs);

        public bool WaitFirstSolveEntered(int timeoutMs) => _firstSolveEntered.Wait(timeoutMs);
        public void ReleaseFirstSolve() => _releaseFirstSolve.Set();
        public void Dispose()
        {
            _firstSolveEntered.Dispose();
            _releaseFirstSolve.Dispose();
        }

        public void Solve(TacticalInputSlot input, CommittedTrajectoryPlan output, ref SolveCancellationToken cancel)
        {
            var cur = Interlocked.Increment(ref _inFlight);
            try
            {
                int prev;
                do
                {
                    prev = Volatile.Read(ref _maxConcurrent);
                    if (cur <= prev)
                        break;
                }
                while (Interlocked.CompareExchange(ref _maxConcurrent, cur, prev) != prev);

                if (Interlocked.CompareExchange(ref _blockedOnce, 1, 0) == 0)
                {
                    _firstSolveEntered.Set();
                    _releaseFirstSolve.Wait(millisecondsTimeout: 5000);
                }

                if (cancel.IsCancellationRequested)
                {
                    output.WasPreempted = true;
                    output.IsValid = false;
                    return;
                }

                var pos = input.SelfPositionXZ;
                output.Tier = SolveTier.L0Stay;
                output.NeedsMove = false;
                output.PlanNeedsMove = false;
                output.MovePermittedNow = false;
                output.TargetPointXZ = pos;
                output.NextWaypointXZ = pos;
                output.Segments[0] = new TrajectorySegment
                {
                    StartXZ = pos,
                    EndXZ = pos,
                    ArriveAtSec = input.NowSec,
                    DepartAtSec = input.NowSec + 0.5f,
                    MoveMode = TrajectoryMoveMode.Stop,
                    Flags = TrajectorySegmentFlags.IsTerminalOfStage
                };
                output.SegmentCount = 1;
                output.CommitAtSec = input.SolveOriginTimeSec;
                output.SolvedAtSec = input.NowSec;
                output.IsValid = true;
                Volatile.Write(ref _lastSolvedSampledAtMs, input.InputSampledAtMs);
                Interlocked.Increment(ref _solveCount);
            }
            finally
            {
                Interlocked.Decrement(ref _inFlight);
            }
        }
    }

    // =========================================================================
    // M-01: SyncRealtimeGuard CompletedSafe vs IdleSafe & Final Deadband Stop
    // =========================================================================

    [Fact]
    public void SyncRealtimeGuardReturnsCompletedSafeWhenFinishedWithinGraceAndStopsInFinalDeadband()
    {
        var guard = new SyncRealtimeGuard();
        var budget = new LatencyBudgetModel(60f, hasRttSample: true);
        var plan = new CommittedTrajectoryPlan
        {
            IsValid = true,
            Epoch = 1UL,
            Generation = 1L,
            InputSampledAtMs = 1_000L,
            SolvedAtSec = 1.0f,
            CommitAtSec = 1.0f,
            NeedsMove = true,
            PlanNeedsMove = true,
            MovePermittedNow = true,
            TargetPointXZ = new Vector2(4.0f, 0f),
            NextWaypointXZ = new Vector2(4.0f, 0f),
            SegmentCount = 1
        };
        plan.Segments[0] = new TrajectorySegment
        {
            StartXZ = Vector2.Zero,
            EndXZ = new Vector2(4.0f, 0f),
            ArriveAtSec = 1.66f,
            DepartAtSec = 1.66f,
            MoveMode = TrajectoryMoveMode.Run,
            Flags = TrajectorySegmentFlags.IsTerminalOfStage
        };

        // 活跃危险在 (-3, 0) 半径 5y（右边缘在 x = +2.0），玩家在 (3.85, 0) 已进入终点死区 (0.15y <= 0.30y) 且远离危险。
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(-3.0f, 0f), 5.0f, startSec: 3.0f, endSec: 4.0f, id: 10u)
        ];

        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.30f };
        var domain = WalkableDomain.FromArena(StandardRectArena);

        // 1. 先在 t = 1.05s 吸收计划，玩家尚在起点附近需移动。
        var inputMid = new RealtimeGuardInput
        {
            CurrentEpoch = 1UL,
            SampledAtMs = 1_050L,
            NowSec = 1.05f,
            SelfPositionXZ = new Vector2(0.3f, 0f),
            MoveSpeedYalmsPerSec = 6.0f,
            LatencyBudget = budget,
            WalkableDomain = domain,
            Goal = GoalSpec.None(),
            SolverConfig = cfg
        };
        var dMid = guard.Evaluate(in inputMid, hazards, ReadOnlySpan<ForbiddenFacingArc>.Empty, plan);
        Assert.Equal(RealtimeGuardReason.TrackingCommittedPlan, dMid.Reason);
        Assert.True(dMid.NeedsMove);

        // 2. t = 1.62s（EndSec 之前）：玩家已到 (3.85, 0)，进入终点死区且安全 -> TrackingCommittedPlan 且 NeedsMove=false。
        var inputArrivedEarly = inputMid with { SampledAtMs = 1_120L, NowSec = 1.62f, SelfPositionXZ = new Vector2(3.85f, 0f) };
        var dArrivedEarly = guard.Evaluate(in inputArrivedEarly, hazards, ReadOnlySpan<ForbiddenFacingArc>.Empty);
        Assert.Equal(RealtimeGuardReason.TrackingCommittedPlan, dArrivedEarly.Reason);
        Assert.False(dArrivedEarly.NeedsMove);

        // 3. t = 1.70s（刚过 EndSec=1.66s，宽限窗 0.50s 内）：返回 CompletedSafe 且不触发回退。
        var inputCompleted = inputMid with { SampledAtMs = 1_700L, NowSec = 1.70f, SelfPositionXZ = new Vector2(3.95f, 0f) };
        var dCompleted = guard.Evaluate(in inputCompleted, hazards, ReadOnlySpan<ForbiddenFacingArc>.Empty);
        Assert.Equal(RealtimeGuardReason.CompletedSafe, dCompleted.Reason);
        Assert.False(dCompleted.NeedsMove);
        Assert.False(dCompleted.GuardFallbackActive);

        // 4. t = 5.0s（远超 CompletedPlanGraceSec）：自然过期回到 IdleSafe。
        var inputExpired = inputMid with { SampledAtMs = 5_000L, NowSec = 5.0f, SelfPositionXZ = new Vector2(3.95f, 0f) };
        var dExpired = guard.Evaluate(in inputExpired, hazards, ReadOnlySpan<ForbiddenFacingArc>.Empty);
        Assert.Equal(RealtimeGuardReason.IdleSafe, dExpired.Reason);
        Assert.False(guard.TryGetActivePlan(out _));
    }

    // =========================================================================
    // M-02 & M-10: ExtraSafetyClearance Hysteresis Envelope & SnapshotCushion
    // =========================================================================

    [Fact]
    public void ExtraSafetyClearanceDecouplesEnterThresholdFromEscapeTargetAndAvoidsEdgeLivelock()
    {
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(StandardRectArena);
        var cfg = SolverConfig.Default with
        {
            SafetyMarginYalms = 0.25f,
            ExtraSafetyClearanceYalms = 1.0f,
            ArrivalDeadbandYalms = 0.30f
        };
        ReadOnlySpan<HazardPrimitive> circle =
        [
            HazardPrimitive.CreateCircle(Vector2.Zero, 6.0f, startSec: 3.0f, endSec: 4.0f, id: 21u)
        ];

        // 1. 玩家已站在硬边距外（6.80y > 6.25y）但处于 ExtraSafetyClearance 带内（< 7.25y）且无活跃逃生承诺：应直接 L0Stay 不抖动。
        var standingSafe = SolverPlayerState.Standing(new Vector2(6.80f, 0f), 6.0f);
        var rStay = solver.Solve(ws, in domain, circle, GoalSpec.None(), in standingSafe, nowSec: 0f, in cfg);
        Assert.Equal(SolveTier.L0Stay, rStay.Tier);
        Assert.False(rStay.NeedsMove);

        // 2. 玩家处于硬危险内（4.0y < 6.25y）：逃生目标应推离至 R + hardMargin + extra + deadband + 0.10 = 7.65y 附近。
        var insideDanger = SolverPlayerState.Standing(new Vector2(4.0f, 0f), 6.0f);
        var rEscape = solver.Solve(ws, in domain, circle, GoalSpec.None(), in insideDanger, nowSec: 0.1f, in cfg);
        Assert.True(rEscape.NeedsMove);
        Assert.True(
            Vector2.Distance(rEscape.TargetPoint, Vector2.Zero) >= 6.0f + 0.25f + 1.0f + 0.30f + 0.05f,
            $"Expected escape point >= 7.60y from center, got {Vector2.Distance(rEscape.TargetPoint, Vector2.Zero):F3}y");

        // 3. 逃生途中刚跨过硬边距（6.50y），距承诺逃生点仍大于 ArrivalDeadband：平滑继续走到逃生点，不在 6.26y 急停贴边。
        var midEscape = SolverPlayerState.Standing(new Vector2(6.50f, 0f), 6.0f);
        var rMid = solver.Solve(ws, in domain, circle, GoalSpec.None(), in midEscape, nowSec: 0.5f, in cfg);
        Assert.True(rMid.NeedsMove);

        // 4. 进入逃生点到达死区内（距 TargetPoint 0.20y <= 0.30y）：立即切回 L0Stay 并释放承诺，无边缘活锁。
        var arrivedPos = rEscape.TargetPoint - new Vector2(0.20f, 0f);
        var arrived = SolverPlayerState.Standing(arrivedPos, 6.0f);
        var rArrived = solver.Solve(ws, in domain, circle, GoalSpec.None(), in arrived, nowSec: 0.8f, in cfg);
        Assert.Equal(SolveTier.L0Stay, rArrived.Tier);
        Assert.False(rArrived.NeedsMove);
    }

    [Fact]
    public void EvaluateHorizonMinSdfRespectsSnapshotCushionConsistentlyWithRefiner()
    {
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(StandardRectArena);
        var cfg = SolverConfig.Default with
        {
            SafetyMarginYalms = 0.25f,
            ExtraSafetyClearanceYalms = 0f,
            L0HorizonSafeSec = 3.0f,
            SnapshotCushionSec = 0.45f
        };

        // StartSec = 3.20s，位于 L0HorizonSafeSec (3.0s) 外但在 SnapshotCushion (3.0 + 0.45 = 3.45s) 内：必须提前避让而非 L0Stay。
        ReadOnlySpan<HazardPrimitive> cushionEdgeHazard =
        [
            HazardPrimitive.CreateCircle(Vector2.Zero, 5.0f, startSec: 3.20f, endSec: 4.50f, id: 22u)
        ];
        var player = SolverPlayerState.Standing(Vector2.Zero, 6.0f);
        var res = solver.Solve(ws, in domain, cushionEdgeHazard, GoalSpec.None(), in player, nowSec: 0f, in cfg);
        Assert.True(res.NeedsMove);
        Assert.NotEqual(SolveTier.L0Stay, res.Tier);
    }

    // =========================================================================
    // M-03: External Commitment Synchronization & Guard Fallback Invalidation
    // =========================================================================

    [Fact]
    public void ExternalCommitmentSynchronizesTwoIndependentKernelsOnSymmetricHazardAndResetHysteresisClearsState()
    {
        var clock = new FixedClock();
        var syncKernel = new TacticalPipelineKernel(clock);
        var asyncKernel = new TacticalPipelineKernel(clock);
        var planA = new CommittedTrajectoryPlan();
        var planB = new CommittedTrajectoryPlan();
        var cancel = SolveCancellationToken.None;

        // 纵向矩形正中对称危险：左右 (-4.6, 0) 与 (+4.6, 0) 完全等价。
        var symRect = HazardPrimitive.CreateRect(Vector2.Zero, facingRadians: 0f, lengthYalms: 12f, halfWidthYalms: 4f, backLengthYalms: 12f, startSec: 2.0f, endSec: 4.0f, id: 30u);
        var committedLeft = new Vector2(-4.65f, 0f);
        var committedRight = new Vector2(4.65f, 0f);

        TacticalInputSlot MakeSlot(Vector2 committedTarget)
        {
            var s = new TacticalInputSlot();
            s.Clear();
            s.ArenaSummary = new TacticalArenaSummary { Arena = StandardRectArena };
            s.SolverConfig = SolverConfig.Default with { ExtraSafetyClearanceYalms = 0f };
            s.LatencyBudget = LatencyBudgetModel.Default;
            s.NowSec = 0.5f;
            s.SolveOriginTimeSec = 0.5f;
            s.HasExplicitSolveOrigin = true;
            s.SelfPositionXZ = Vector2.Zero;
            s.ExtrapolatedSelfXZ = Vector2.Zero;
            s.HazardCount = 1;
            s.Hazards[0] = symRect;
            s.HasCommittedTarget = true;
            s.CommittedTargetXZ = committedTarget;
            s.CommittedTargetTimestampSec = 0.4f;
            return s;
        }

        // 两核消费相同外部承诺（左侧）时，必然统一收敛至左侧，绝不各自向左右拉扯。
        syncKernel.Solve(MakeSlot(committedLeft), planA, ref cancel);
        asyncKernel.Solve(MakeSlot(committedLeft), planB, ref cancel);
        Assert.True(planA.TargetPointXZ.X < -4.0f);
        Assert.True(planB.TargetPointXZ.X < -4.0f);

        // 切换外部承诺至右侧时，双核同步收敛至右侧。
        planA.Clear();
        planB.Clear();
        syncKernel.Solve(MakeSlot(committedRight), planA, ref cancel);
        asyncKernel.Solve(MakeSlot(committedRight), planB, ref cancel);
        Assert.True(planA.TargetPointXZ.X > 4.0f);
        Assert.True(planB.TargetPointXZ.X > 4.0f);

        // ResetHysteresis 清空内核迟滞缓存：清除后在无外部承诺且略偏左侧的对称危险下，不应保留先前右偏承诺。
        syncKernel.ResetHysteresis();
        asyncKernel.ResetHysteresis();
        var postResetSlot = MakeSlot(committedRight);
        postResetSlot.HasCommittedTarget = false;
        postResetSlot.CommittedTargetXZ = Vector2.Zero;
        postResetSlot.SelfPositionXZ = new Vector2(-0.5f, 0f);
        postResetSlot.ExtrapolatedSelfXZ = new Vector2(-0.5f, 0f);
        planA.Clear();
        planB.Clear();
        syncKernel.Solve(postResetSlot, planA, ref cancel);
        asyncKernel.Solve(postResetSlot, planB, ref cancel);
        Assert.True(planA.TargetPointXZ.X < -4.0f, $"Expected sync kernel to drop prior right hysteresis after reset, got {planA.TargetPointXZ}");
        Assert.True(planB.TargetPointXZ.X < -4.0f, $"Expected async kernel to drop prior right hysteresis after reset, got {planB.TargetPointXZ}");
    }

    [Fact]
    public void SyncRealtimeGuardInvalidatesActivePlanOnStaleAndTrackingDeviationFallback()
    {
        var budget = new LatencyBudgetModel(60f, hasRttSample: true);
        var domain = WalkableDomain.FromArena(StandardRectArena);

        CommittedTrajectoryPlan MakePlan(long sampledAtMs)
        {
            var p = new CommittedTrajectoryPlan
            {
                IsValid = true,
                Epoch = 1UL,
                Generation = 1L,
                InputSampledAtMs = sampledAtMs,
                SolvedAtSec = 1.0f,
                CommitAtSec = 1.0f,
                NeedsMove = true,
                PlanNeedsMove = true,
                MovePermittedNow = true,
                TargetPointXZ = new Vector2(6f, 0f),
                NextWaypointXZ = new Vector2(6f, 0f),
                SegmentCount = 1
            };
            p.Segments[0] = new TrajectorySegment
            {
                StartXZ = Vector2.Zero,
                EndXZ = new Vector2(6f, 0f),
                ArriveAtSec = 2.0f,
                DepartAtSec = 2.0f,
                MoveMode = TrajectoryMoveMode.Run
            };
            return p;
        }

        // 1. PlanStaleFallback 必须失效旧 _activePlan。
        var guardStale = new SyncRealtimeGuard();
        var staleInput = new RealtimeGuardInput
        {
            CurrentEpoch = 1UL,
            SampledAtMs = 1_500L,
            NowSec = 1.1f,
            SelfPositionXZ = new Vector2(0.6f, 0f),
            MoveSpeedYalmsPerSec = 6.0f,
            LatencyBudget = budget,
            WalkableDomain = domain,
            Goal = GoalSpec.None(),
            SkipReflexSolve = true
        };
        var dStale = guardStale.Evaluate(in staleInput, default, default, MakePlan(sampledAtMs: 1_000L));
        Assert.Equal(RealtimeGuardReason.PlanStaleFallback, dStale.Reason);
        Assert.False(guardStale.TryGetActivePlan(out _));

        // 2. TrackingDeviationFallback 必须失效旧 _activePlan（先在原点成功吸收，再大幅偏离触发追踪偏差）。
        var guardDev = new SyncRealtimeGuard();
        var absorbInput = staleInput with { SampledAtMs = 1_010L, NowSec = 1.01f, SelfPositionXZ = new Vector2(0.05f, 0f) };
        var dAbsorb = guardDev.Evaluate(in absorbInput, default, default, MakePlan(sampledAtMs: 1_000L));
        Assert.Equal(RealtimeGuardReason.TrackingCommittedPlan, dAbsorb.Reason);
        Assert.True(guardDev.TryGetActivePlan(out _));

        var devInput = staleInput with { SampledAtMs = 1_050L, NowSec = 1.2f, SelfPositionXZ = new Vector2(0f, 3.0f) };
        var dDev = guardDev.Evaluate(in devInput, default, default);
        Assert.Equal(RealtimeGuardReason.TrackingDeviationFallback, dDev.Reason);
        Assert.False(guardDev.TryGetActivePlan(out _));
    }

    // =========================================================================
    // M-04: Order-Independent Edge Hash, Polyline Spatial Projection & Splice
    // =========================================================================

    [Fact]
    public void ComputePreemptionEdgeHashIsOrderIndependentIgnoresEndSecAndEpochAndCoversArenaGoalArcsStillness()
    {
        var hA = HazardPrimitive.CreateCircle(new Vector2(2f, 3f), 4f, startSec: 1.0f, endSec: 4.0f, id: 101u);
        var hB = HazardPrimitive.CreateCone(new Vector2(-5f, 1f), 1.2f, 10f, 0.5f, startSec: 1.5f, endSec: 5.0f, id: 202u);

        var slot1 = new TacticalInputSlot();
        slot1.Clear();
        slot1.Epoch = 0UL;
        slot1.ArenaSummary = new TacticalArenaSummary { Arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f) };
        slot1.HazardCount = 2;
        slot1.Hazards[0] = hA;
        slot1.Hazards[1] = hB;
        var hash1 = slot1.ComputePreemptionEdgeHash();

        // 1. 危险顺序互换 + EndSec 抖动 + Epoch 改变：哈希必须完全一致。
        var slot2 = new TacticalInputSlot();
        slot2.Clear();
        slot2.Epoch = 99UL;
        slot2.ArenaSummary = new TacticalArenaSummary { Arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f) };
        slot2.HazardCount = 2;
        slot2.Hazards[0] = hB with { EndSec = 7.8f };
        slot2.Hazards[1] = hA with { EndSec = 6.3f };
        Assert.Equal(hash1, slot2.ComputePreemptionEdgeHash());

        // 2. 同形状缩场（Circle R=20 -> Circle R=12）：哈希必须变化。
        slot2.ArenaSummary = new TacticalArenaSummary { Arena = ArenaBounds.CreateCircle(Vector2.Zero, 12f) };
        var hashShrink = slot2.ComputePreemptionEdgeHash();
        Assert.NotEqual(hash1, hashShrink);

        // 3. 目标规约变化：哈希必须变化。
        slot2.Goal = GoalSpec.CreateSoakDisk(new Vector2(5f, 0f), 2.0f);
        var hashGoal = slot2.ComputePreemptionEdgeHash();
        Assert.NotEqual(hashShrink, hashGoal);

        // 4. 凝视禁止弧变化且顺序无关：加入弧后变化，互换两弧顺序一致。
        slot2.ForbiddenArcCount = 2;
        slot2.ForbiddenArcs[0] = new ForbiddenFacingArc { CenterAngleRad = 0.5f, HalfAngleRad = 0.8f, ActivateAtSec = 2f, ExpireAtSec = 3f };
        slot2.ForbiddenArcs[1] = new ForbiddenFacingArc { CenterAngleRad = -1.2f, HalfAngleRad = 0.6f, ActivateAtSec = 2f, ExpireAtSec = 3f };
        var hashArcs1 = slot2.ComputePreemptionEdgeHash();
        Assert.NotEqual(hashGoal, hashArcs1);
        (slot2.ForbiddenArcs[0], slot2.ForbiddenArcs[1]) = (slot2.ForbiddenArcs[1], slot2.ForbiddenArcs[0]);
        Assert.Equal(hashArcs1, slot2.ComputePreemptionEdgeHash());

        // 5. StillnessWindow 变化：哈希必须变化。
        slot2.StillnessWindow = new StillnessWindowSpec { IsActive = true, Mode = WorldSpecialMode.Pyretic, StartSec = 1f, ScheduledEndSec = 3f };
        Assert.NotEqual(hashArcs1, slot2.ComputePreemptionEdgeHash());
    }

    [Fact]
    public void TrajectorySpatialProjectionSkipsPassedShortSegmentAndNeverSkipsWaitBarrier()
    {
        var plan = new CommittedTrajectoryPlan
        {
            IsValid = true,
            CommitAtSec = 0f,
            SolvedAtSec = 0f,
            SegmentCount = 3
        };
        // Seg 0: (0,0) -> (1,0), Seg 1: (1,0) -> (6,0), Seg 2: Wait at (6,0)
        plan.Segments[0] = new TrajectorySegment { StartXZ = Vector2.Zero, EndXZ = new Vector2(1f, 0f), ArriveAtSec = 0.2f, DepartAtSec = 0.2f, MoveMode = TrajectoryMoveMode.Run };
        plan.Segments[1] = new TrajectorySegment { StartXZ = new Vector2(1f, 0f), EndXZ = new Vector2(6f, 0f), ArriveAtSec = 1.0f, DepartAtSec = 1.0f, MoveMode = TrajectoryMoveMode.Run };
        plan.Segments[2] = new TrajectorySegment { StartXZ = new Vector2(6f, 0f), EndXZ = new Vector2(6f, 0f), ArriveAtSec = 1.0f, DepartAtSec = 2.0f, MoveMode = TrajectoryMoveMode.Wait };

        // t=0.10s 时时间上仍在 Seg 0，但玩家已走到 (1.5, 0) 超过 Seg 0 终点 (1, 0)：应前推至 Seg 1 指向 (6, 0)，不往回拉到 (1, 0)。
        Assert.True(plan.EvaluateAt(0.10f, new Vector2(1.5f, 0f), out var sample));
        Assert.Equal(1, sample.ActiveSegmentIndex);
        Assert.Equal(new Vector2(6f, 0f), sample.SegmentEndXZ);

        // 在 Seg 2 (Wait) 期间不跨越等待段。
        Assert.True(plan.EvaluateAt(1.50f, new Vector2(6f, 0f), out var waitSample));
        Assert.Equal(2, waitSample.ActiveSegmentIndex);
        Assert.True(waitSample.IsWaiting);
    }

    [Fact]
    public void SyncRealtimeGuardLateCommitSpliceAcceptsOnPathAdvanceBeyond25cmAndRejectsOffPath()
    {
        var budget = new LatencyBudgetModel(60f, hasRttSample: true);
        var domain = WalkableDomain.FromArena(StandardRectArena);

        CommittedTrajectoryPlan MakePendingPlan()
        {
            var p = new CommittedTrajectoryPlan
            {
                IsValid = true,
                Epoch = 1UL,
                Generation = 1L,
                InputSampledAtMs = 1_000L,
                SolvedAtSec = 1.0f,
                CommitAtSec = 1.012f,
                NeedsMove = true,
                PlanNeedsMove = true,
                MovePermittedNow = true,
                TargetPointXZ = new Vector2(6f, 0f),
                NextWaypointXZ = new Vector2(6f, 0f),
                SegmentCount = 1
            };
            p.Segments[0] = new TrajectorySegment
            {
                StartXZ = Vector2.Zero,
                EndXZ = new Vector2(6f, 0f),
                ArriveAtSec = 2.012f,
                DepartAtSec = 2.012f,
                MoveMode = TrajectoryMoveMode.Run
            };
            return p;
        }

        // 1. 玩家沿首段折线前进到 (0.42, 0.05)（距 CommitAtSec 插值点 ~0.35y > 0.25y，但垂距仅 0.05y <= 0.45y）：应平滑拼接不触发 LateCommitMismatch。
        var guardOk = new SyncRealtimeGuard();
        var inputOk = new RealtimeGuardInput
        {
            CurrentEpoch = 1UL,
            SampledAtMs = 1_025L,
            NowSec = 1.025f,
            SelfPositionXZ = new Vector2(0.42f, 0.05f),
            MoveSpeedYalmsPerSec = 6.0f,
            LatencyBudget = budget,
            WalkableDomain = domain,
            Goal = GoalSpec.None(),
            SkipReflexSolve = true
        };
        var dOk = guardOk.Evaluate(in inputOk, default, default, MakePendingPlan());
        Assert.Equal(RealtimeGuardReason.TrackingCommittedPlan, dOk.Reason);
        Assert.False(dOk.GuardFallbackActive);
        Assert.True(dOk.NeedsMove);

        // 2. 玩家严重偏离折线 (0, 2.0)：仍必须拒绝拼接并触发 LateCommitMismatch。
        var guardReject = new SyncRealtimeGuard();
        var inputReject = inputOk with { SelfPositionXZ = new Vector2(0f, 2.0f) };
        var dReject = guardReject.Evaluate(in inputReject, default, default, MakePendingPlan());
        Assert.Equal(RealtimeGuardReason.LateCommitMismatch, dReject.Reason);
        Assert.True(dReject.GuardFallbackActive);
    }

    // =========================================================================
    // M-05: StillnessWindow Emergency Stop in Kernel & Guard
    // =========================================================================

    [Fact]
    public void TacticalPipelineKernelAndGuardEnforceStillnessEmergencyStopEvenInsideHazard()
    {
        var clock = new FixedClock();
        var kernel = new TacticalPipelineKernel(clock);
        var plan = new CommittedTrajectoryPlan();
        var cancel = SolveCancellationToken.None;
        var budget = new LatencyBudgetModel(80f, hasRttSample: true);

        // 玩家脚下有圆 AoE，但同时处于 Pyretic 静止保护窗内：同步核必须输出急停与断条，绝不产出逃逸位移。
        var slot = new TacticalInputSlot();
        slot.Clear();
        slot.ArenaSummary = new TacticalArenaSummary { Arena = StandardRectArena };
        slot.LatencyBudget = budget;
        slot.NowSec = 1.0f;
        slot.SolveOriginTimeSec = 1.0f;
        slot.HasExplicitSolveOrigin = true;
        slot.SelfPositionXZ = new Vector2(1f, 2f);
        slot.ExtrapolatedSelfXZ = new Vector2(1.5f, 2f);
        slot.IsCasting = true;
        slot.HazardCount = 1;
        slot.Hazards[0] = HazardPrimitive.CreateCircle(new Vector2(1f, 2f), 6f, startSec: 2.5f, endSec: 4.0f, id: 50u);
        slot.StillnessWindow = new StillnessWindowSpec
        {
            IsActive = true,
            Mode = WorldSpecialMode.Pyretic,
            StartSec = 1.0f,
            ScheduledEndSec = 3.0f
        };

        kernel.Solve(slot, plan, ref cancel);
        Assert.True(plan.IsValid);
        Assert.False(plan.NeedsMove);
        Assert.False(plan.PlanNeedsMove);
        Assert.True(plan.MustInterruptCast);
        Assert.Equal(new Vector2(1f, 2f), plan.TargetPointXZ);
        Assert.Equal(TrajectoryMoveMode.Stop, plan.Segments[0].MoveMode);

        // NoMovement 静止窗仅禁止移动，不强行断条。
        plan.Clear();
        slot.StillnessWindow = slot.StillnessWindow with { Mode = WorldSpecialMode.NoMovement };
        kernel.Solve(slot, plan, ref cancel);
        Assert.False(plan.NeedsMove);
        Assert.False(plan.MustInterruptCast);

        // SyncRealtimeGuard 同样输出 StillnessEmergencyStop 且 NoMovement 不强行 SuppressActions。
        var guard = new SyncRealtimeGuard();
        var gInput = new RealtimeGuardInput
        {
            CurrentEpoch = 1UL,
            SampledAtMs = 1_000L,
            NowSec = 1.0f,
            SelfPositionXZ = new Vector2(1f, 2f),
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            LatencyBudget = budget,
            WalkableDomain = WalkableDomain.FromArena(StandardRectArena),
            Goal = GoalSpec.None(),
            StillnessWindow = slot.StillnessWindow
        };
        var gRes = guard.Evaluate(in gInput, slot.Hazards.AsSpan(0, 1), default);
        Assert.Equal(RealtimeGuardReason.StillnessEmergencyStop, gRes.Reason);
        Assert.False(gRes.NeedsMove);
        Assert.False(gRes.SuppressActions);
        Assert.Equal(WorldSpecialMode.NoMovement, gRes.ImminentSpecialMode);
    }

    // =========================================================================
    // M-06: AsyncTacticalComputeHost Rapid Stop -> Start Concurrency Safety
    // =========================================================================

    [Fact]
    public void AsyncTacticalComputeHostRapidStopStartSerializesWorkerOwnershipWithoutKillingNewRun()
    {
        var clock = new FixedClock();
        using var kernel = new SlowConcurrencyCheckingKernel();
        using var host = new AsyncTacticalComputeHost(kernel, clock);

        host.Start();
        var s1 = host.BeginSubmit();
        s1.SelfPositionXZ = Vector2.Zero;
        host.CommitSubmit(ComputeTriggerPriority.P0Critical, 1_000L, 1.0f);
        Assert.True(kernel.WaitFirstSolveEntered(timeoutMs: 5000));

        // 在第一条工作线程仍在内核求解中时，主线程立刻连续 Stop -> Start。
        try
        {
            host.Stop();
            Assert.False(host.IsRunning);
            host.Start();
            Assert.True(host.IsRunning);
        }
        finally
        {
            kernel.ReleaseFirstSolve();
        }

        // 向新线程提交新任务，并等待 s2 (SampledAtMs=1_100L) 完成发布到输出通道，避免与 Solve() 内部写入竞态。
        var s2 = host.BeginSubmit();
        s2.SelfPositionXZ = new Vector2(3f, 0f);
        host.CommitSubmit(ComputeTriggerPriority.P0Critical, 1_100L, 1.1f);

        CommittedTrajectoryPlan consumedPlan = default!;
        Assert.True(SpinWait.SpinUntil(
            () => host.TryConsumeLatestPlan(out var candidate) && candidate.InputSampledAtMs == 1_100L && (consumedPlan = candidate) is not null,
            millisecondsTimeout: 5000));
        // 新运行态绝不能被旧线程 finally 误杀，且全程并发数严格 <= 1。
        Assert.True(host.IsRunning);
        Assert.Equal(1, kernel.MaxConcurrent);
        Assert.Equal(1_100L, consumedPlan.InputSampledAtMs);
        Assert.Equal(new Vector2(3f, 0f), consumedPlan.TargetPointXZ);
    }

    // =========================================================================
    // M-09: CombinatorialSlotSolver PartySlotIndex, PassiveFill Dead Ally, Healer
    // =========================================================================

    [Fact]
    public void CombinatorialSlotSolverUsesPartySlotIndexCoversPassiveFillDeathAndAppliesHealerInertia()
    {
        var slots = default(SlotCandidateBuffer8);
        slots[0] = new SlotCandidateSpec { SlotIndex = 0, AnchorXZ = Vector2.Zero, CoreRadiusYalms = 1.5f, PreferredPosition = PartyPosition.None, AllowedPositions = PartyPositionMask.All };
        slots[1] = new SlotCandidateSpec { SlotIndex = 1, AnchorXZ = new Vector2(10f, 0f), CoreRadiusYalms = 1.5f, PreferredPosition = PartyPosition.None, AllowedPositions = PartyPositionMask.All };

        // 1. 仅允许小队真实槽位 bit 4（例如 DPS）：数组下标 0 为本机但真实 PartySlotIndex=4，下标 1 为坦克 PartySlotIndex=0。
        var maskRule = new SlotAssignmentSpec
        {
            RuleId = 701u,
            StageIndex = 0,
            Mode = SlotAssignmentMode.PriorityQueue,
            SlotCount = 2,
            ResolveAtSec = 10f,
            Slots = slots,
            AllowedPartyMask = PartyBitMask.FromSlot(4)
        };
        SlotMemberState[] reorderedMembers =
        [
            new() { EntityId = 10UL, PartySlotIndex = 4, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps, PositionXZ = new Vector2(9.5f, 0f), IsAlive = true, IsSelf = true },
            new() { EntityId = 20UL, PartySlotIndex = 0, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, PositionXZ = new Vector2(9.9f, 0f), IsAlive = true, IsSelf = false }
        ];
        var solverMask = new CombinatorialSlotSolver();
        var maskRes = solverMask.Solve(in maskRule, DutyStrategyRuntime.Default, reorderedMembers, nowSec: 0f);
        // 本机（PartySlotIndex=4 合法）应拿到最近的 Slot 1（代价 ~0.5），而非法坦克（PartySlotIndex=0）获得 10000 惩罚。
        Assert.Equal(1, maskRes.SelfSlotIndex);
        Assert.True(maskRes.TotalCost < 10_005f, $"Expected self eligible with PartySlotIndex=4, totalCost={maskRes.TotalCost}");

        // 2. PassiveFillWindow（>1.2s）内队友阵亡：即使无人占我方原槽，也应立即补位至空出的高优槽。
        var deadFillSlots = default(SlotCandidateBuffer8);
        deadFillSlots[0] = new SlotCandidateSpec { SlotIndex = 0, AnchorXZ = Vector2.Zero, CoreRadiusYalms = 1.5f, PreferredPosition = PartyPosition.D1, AllowedPositions = PartyPositionMask.All, IsVitalSlot = true };
        deadFillSlots[1] = new SlotCandidateSpec { SlotIndex = 1, AnchorXZ = new Vector2(6f, 0f), CoreRadiusYalms = 1.5f, PreferredPosition = PartyPosition.MT, AllowedPositions = PartyPositionMask.All, IsVitalSlot = true };
        var deadRule = new SlotAssignmentSpec
        {
            RuleId = 702u,
            StageIndex = 0,
            Mode = SlotAssignmentMode.PriorityQueue,
            SlotCount = 2,
            ResolveAtSec = 12f,
            Slots = deadFillSlots,
            AllowedPartyMask = PartyBitMask.All8
        };
        var solverDead = new CombinatorialSlotSolver();
        SlotMemberState[] aliveMembers =
        [
            new() { EntityId = 1UL, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps, PositionXZ = new Vector2(1f, 0f), IsAlive = true, IsSelf = true },
            new() { EntityId = 2UL, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, PositionXZ = new Vector2(6f, 0f), IsAlive = true, IsSelf = false }
        ];
        var initRes = solverDead.Solve(in deadRule, DutyStrategyRuntime.Default, aliveMembers, nowSec: 0f);
        Assert.Equal(0, initRes.SelfSlotIndex);

        // t=3.0s 进入 PassiveFillWindow，队友 MT 阵亡且本机更靠近槽 1（或槽 1 是更近/优先空槽）：应立即触发 AllyDiedImmediateFill。
        SlotMemberState[] deadMembers =
        [
            new() { EntityId = 1UL, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps, PositionXZ = new Vector2(5.5f, 0f), IsAlive = true, IsSelf = true },
            new() { EntityId = 2UL, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, PositionXZ = new Vector2(6f, 0f), IsAlive = false, IsSelf = false }
        ];
        // 无 PreferredPosition 冲突，让本机在 t=3.0s 最优槽转为 Slot 1。
        deadFillSlots[0] = deadFillSlots[0] with { PreferredPosition = PartyPosition.None };
        deadFillSlots[1] = deadFillSlots[1] with { PreferredPosition = PartyPosition.None };
        var deadRuleNoPref = deadRule with { Slots = deadFillSlots };
        var rebindRes = solverDead.Solve(in deadRuleNoPref, DutyStrategyRuntime.Default, deadMembers, nowSec: 3.0f);
        Assert.Equal(RebindGatePhase.PassiveFillWindow, rebindRes.GatePhase);
        Assert.True(rebindRes.DidRebindSelf);
        Assert.Equal(1, rebindRes.SelfSlotIndex);
        Assert.Equal(SlotRebindReason.AllyDiedImmediateFill, rebindRes.RebindReason);

        // 3. Healer 享受与 MagicDps 同等的重绑定惯性惩罚：略靠近另一槽 2y（< CasterRebindInertiaPenalty=6）时不轻易换槽。
        var healerSlots = default(SlotCandidateBuffer8);
        healerSlots[0] = new SlotCandidateSpec { SlotIndex = 0, AnchorXZ = Vector2.Zero, CoreRadiusYalms = 1.5f, PreferredPosition = PartyPosition.None, AllowedPositions = PartyPositionMask.All };
        healerSlots[1] = new SlotCandidateSpec { SlotIndex = 1, AnchorXZ = new Vector2(6f, 0f), CoreRadiusYalms = 1.5f, PreferredPosition = PartyPosition.None, AllowedPositions = PartyPositionMask.All };
        var healerRule = new SlotAssignmentSpec
        {
            RuleId = 703u,
            StageIndex = 0,
            Mode = SlotAssignmentMode.PriorityQueue,
            SlotCount = 2,
            ResolveAtSec = 12f,
            Slots = healerSlots,
            AllowedPartyMask = PartyBitMask.All8
        };
        var solverHealer = new CombinatorialSlotSolver();
        SlotMemberState[] hInit =
        [
            new() { EntityId = 1UL, PartyPosition = PartyPosition.H1, Role = JobRole.Healer, PositionXZ = new Vector2(0.5f, 0f), IsAlive = true, IsSelf = true },
            new() { EntityId = 2UL, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, PositionXZ = new Vector2(6f, 0f), IsAlive = true, IsSelf = false }
        ];
        Assert.Equal(0, solverHealer.Solve(in healerRule, DutyStrategyRuntime.Default, hInit, nowSec: 0f).SelfSlotIndex);
        SlotMemberState[] hDead =
        [
            new() { EntityId = 1UL, PartyPosition = PartyPosition.H1, Role = JobRole.Healer, PositionXZ = new Vector2(4.0f, 0f), IsAlive = true, IsSelf = true },
            new() { EntityId = 2UL, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, PositionXZ = new Vector2(6f, 0f), IsAlive = false, IsSelf = false }
        ];
        // 距槽 0 为 4.0y，距槽 1 为 2.0y + 6.0 惯性惩罚 = 8.0y -> 应坚守原槽 0。
        var hStay = solverHealer.Solve(in healerRule, DutyStrategyRuntime.Default, hDead, nowSec: 3.0f);
        Assert.Equal(0, hStay.SelfSlotIndex);
        Assert.False(hStay.DidRebindSelf);
    }

    // =========================================================================
    // M-10 & A-13: Unbounded SIPP World-Aligned Grid & RollingWalkablePatch
    // =========================================================================

    [Fact]
    public void UnboundedSippSnapsGridOriginToWorldResolutionMultiples()
    {
        var solver = new HybridAvoidanceSolver();
        var ws1 = new SolverWorkspace();
        var ws2 = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateUnbounded());
        var cfg = SolverConfig.Default with
        {
            CoarseResolutionYalms = 1.5f,
            ExtraSafetyClearanceYalms = 0f
        };

        // 正中大圆阻断直达目标，强制进入 L1 粗栅格 SIPP 构网。
        ReadOnlySpan<HazardPrimitive> blocker =
        [
            HazardPrimitive.CreateCircle(new Vector2(6f, 0f), 4.5f, startSec: 0f, endSec: 30f, id: 801u)
        ];
        var goal = GoalSpec.CreatePointAnchor(new Vector2(14f, 0f), deadbandYalms: 0.5f, anchorWeight: 8f);
        var p1 = SolverPlayerState.Standing(new Vector2(0.10f, 0.20f), 6.0f);
        var p2 = SolverPlayerState.Standing(new Vector2(0.65f, 0.70f), 6.0f);

        var r1 = solver.Solve(ws1, in domain, blocker, in goal, in p1, nowSec: 0f, in cfg);
        var r2 = solver.Solve(ws2, in domain, blocker, in goal, in p2, nowSec: 0.1f, in cfg);

        Assert.True(r1.ExpandedSippNodes > 0 && r2.ExpandedSippNodes > 0);
        // 两次小幅移动后的无界网格原点必须严格吸附于 GridResolution 整数倍且保持稳定一致。
        Assert.Equal(ws1.GridOrigin, ws2.GridOrigin);
        var remX = MathF.Abs(ws1.GridOrigin.X - (MathF.Round(ws1.GridOrigin.X / ws1.GridResolution) * ws1.GridResolution));
        var remZ = MathF.Abs(ws1.GridOrigin.Y - (MathF.Round(ws1.GridOrigin.Y / ws1.GridResolution) * ws1.GridResolution));
        Assert.True(remX < 1e-4f && remZ < 1e-4f);
    }

    [Fact]
    public void RollingWalkablePatchInvalidatesOnFloorElevationJumpTightensCapsuleAndGuardsUnknownWithMargin()
    {
        var patch = new RollingWalkablePatch { HasNavexSupport = true };

        // 1. 锚点记录高度 Y=0，标记周围可行走。
        Assert.False(patch.UpdateAnchor(new Vector3(0f, 0f, 0f), sessionEpoch: 1UL));
        Assert.True(patch.HasAnchorElevation);
        Assert.Equal(0f, patch.AnchorElevationY);
        patch.ApplyProbeResult(new Vector2(0f, 0f), isWalkable: true);
        patch.ApplyProbeResult(new Vector2(1.5f, 0f), isWalkable: true);
        Assert.Equal(WalkableCellState.Walkable, patch.GetCellState(new Vector2(0f, 0f)));

        // 小幅坡度（|ΔY| = 1.0y <= 2.0y）不失效位图。
        Assert.False(patch.UpdateAnchor(new Vector3(0.2f, 1.0f, 0f), sessionEpoch: 1UL));
        Assert.Equal(WalkableCellState.Walkable, patch.GetCellState(new Vector2(0f, 0f)));

        // 跨楼层高度突变（|ΔY| = 5.0y > 2.0y，同 sessionEpoch）：必须失效旧楼层格。
        Assert.True(patch.UpdateAnchor(new Vector3(0.2f, 6.0f, 0f), sessionEpoch: 1UL));
        Assert.Equal(WalkableCellState.Unknown, patch.GetCellState(new Vector2(0f, 0f)));
        Assert.Equal(6.0f, patch.AnchorElevationY);

        // 2. 窄走廊折线预填（默认 0.75y 半径）：沿 z=0.75 格心中心线走时，仅标中心行，不盲涂 ±2.25 侧墙。
        ReadOnlySpan<Vector2> corridorLine = [new(0.75f, 0.75f), new(6.75f, 0.75f)];
        var prefilled = patch.PrefillFromNavexPolyline(corridorLine);
        Assert.True(prefilled > 0);
        Assert.Equal(WalkableCellState.Walkable, patch.GetCellState(new Vector2(3.75f, 0.75f)));
        Assert.Equal(WalkableCellState.Unknown, patch.GetCellState(new Vector2(3.75f, 2.25f)));
        Assert.Equal(WalkableCellState.Unknown, patch.GetCellState(new Vector2(3.75f, -0.75f)));

        // 3. ContainsWalkable：需要安全边距（extraMargin > 0）时绝不乐观放行 Unknown 格，且越出补丁边界返回 false。
        Assert.False(patch.ContainsWalkable(new Vector2(3.75f, 2.25f), nowSec: 0f, extraMargin: 0.5f));
        Assert.False(patch.ContainsWalkable(new Vector2(40f, 40f), nowSec: 0f, extraMargin: 0f));
        // 远处补丁边缘未探测格（距中心 > 8y）即使 extraMargin == 0 也不乐观放行。
        Assert.False(patch.ContainsWalkable(new Vector2(10.5f, 10.5f), nowSec: 0f, extraMargin: 0f));
    }
}
