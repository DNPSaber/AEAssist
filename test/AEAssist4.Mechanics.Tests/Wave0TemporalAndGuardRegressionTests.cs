using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// 多波时序降级、应急逃生时间过滤、延迟快照实时护栏、中途激活线段清障、
/// 移动分散前瞻防 P0 抖动、协同不可规避保留与活跃威胁下近战贴环死区回归测试。
/// </summary>
public sealed class Wave0TemporalAndGuardRegressionTests
{
    private const ulong SelfId = 100UL;

    private sealed class BlockingTestKernel : ITacticalSolveKernel, IDisposable
    {
        private readonly ManualResetEventSlim _entered = new(false);
        private readonly ManualResetEventSlim _release = new(false);
        private int _cancelObserved;

        public int CancelObserved => Volatile.Read(ref _cancelObserved);
        public bool WaitUntilEntered(int timeoutMs = 5000) => _entered.Wait(timeoutMs);
        public void Release() => _release.Set();

        public void Dispose()
        {
            _entered.Dispose();
            _release.Dispose();
        }

        public void Solve(TacticalInputSlot input, CommittedTrajectoryPlan output, ref SolveCancellationToken cancel)
        {
            _entered.Set();
            _release.Wait(5000);
            if (cancel.IsCancellationRequested)
            {
                Interlocked.Increment(ref _cancelObserved);
                output.WasPreempted = true;
                output.IsValid = false;
                return;
            }

            output.Segments[0] = new TrajectorySegment
            {
                StartXZ = input.SelfPositionXZ,
                EndXZ = input.SelfPositionXZ,
                ArriveAtSec = input.NowSec,
                DepartAtSec = input.NowSec + 0.5f,
                MoveMode = TrajectoryMoveMode.Stop
            };
            output.SegmentCount = 1;
            output.IsValid = true;
        }
    }

    [Fact]
    public void Wave0StageRelaxationAvoidsImminentSpreadInsteadOfCollapsingToUnavoidableAgainstWave1HalfRoom()
    {
        // 复现 T1200 双分散 + 后续半场（37752 + 37741/37742）：
        // Wave 0 在 T+0.85s 覆盖西半场（玩家距边缘 3.5y，可在 0.69s 内脱险），Wave +1 在 T+5.2s 覆盖东半场（落入 L0HorizonSafeSec=6s 视界内）。
        // 联合视界无同时安全点时，必须阶段降级优先逃离 Wave 0 到东侧安全区，绝不可跌落 Unavoidable 吃 Wave 0。
        var arena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 10f, 10f, 0f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.30f };
        var playerPos = new Vector2(98f, 100f);
        var player = SolverPlayerState.Standing(playerPos, 6.0f);

        // Wave 0: 覆盖 X <= 101.5 的西侧分散群（StartSec=0.85, EndSec=1.20）。
        // Wave +1: 覆盖 X >= 99.5 的东半场大矩形（StartSec=5.20, EndSec=5.55，在 6s 视界内与 Wave 0 构成全屏无同时安全点）。
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(96f, 100f), radiusYalms: 5.5f, startSec: 0.85f, endSec: 1.20f, id: 101u),
            HazardPrimitive.CreateCircle(new Vector2(96f, 94f), radiusYalms: 5.5f, startSec: 0.85f, endSec: 1.20f, id: 102u),
            HazardPrimitive.CreateCircle(new Vector2(96f, 106f), radiusYalms: 5.5f, startSec: 0.85f, endSec: 1.20f, id: 103u),
            HazardPrimitive.CreateRect(new Vector2(99.5f, 100f), facingRadians: MathF.PI * 0.5f, lengthYalms: 20f, halfWidthYalms: 15f, backLengthYalms: 0f, startSec: 5.20f, endSec: 5.55f, id: 37741u)
        ];

        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec: 0f, in cfg);

        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(res.NeedsMove);
        Assert.True(
            hazards[0].SignedDistance(res.TargetPoint) >= cfg.SafetyMarginYalms - 0.01f
            && hazards[1].SignedDistance(res.TargetPoint) >= cfg.SafetyMarginYalms - 0.01f
            && hazards[2].SignedDistance(res.TargetPoint) >= cfg.SafetyMarginYalms - 0.01f,
            $"Expected Wave 0 safe landing outside all imminent spreads, got {res.TargetPoint} (tier={res.Tier}).");
    }

    [Fact]
    public void ComputeEmergencyEscapePointFiltersOutFutureWaveHazardsSoWave1NeverProjectsIntoWave0()
    {
        // 即使 Wave 0 已进入不可逆 Unavoidable（StartSec <= SnapshotCushionSec），
        // 应急逃生投影必须按 evalSec 过滤掉 T+6.1s 的 Wave +1 远期半场，绝不把玩家投影回 Wave 0 危险圈内。
        var arena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 10f, 10f, 0f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.30f };
        var playerPos = new Vector2(97f, 100f);
        var player = SolverPlayerState.Standing(playerPos, 6.0f);

        // Wave 0 在 T+0.20s（< 0.45s cushion -> 必进 Unavoidable），覆盖西半场；
        // Wave +1 在 T+6.10s，覆盖东半场。
        var wave0 = HazardPrimitive.CreateRect(new Vector2(100f, 100f), facingRadians: -MathF.PI * 0.5f, lengthYalms: 15f, halfWidthYalms: 15f, backLengthYalms: 0f, startSec: 0.20f, endSec: 0.55f, id: 201u);
        var wave1 = HazardPrimitive.CreateRect(new Vector2(99f, 100f), facingRadians: MathF.PI * 0.5f, lengthYalms: 15f, halfWidthYalms: 15f, backLengthYalms: 0f, startSec: 6.10f, endSec: 6.45f, id: 202u);
        ReadOnlySpan<HazardPrimitive> hazards = [wave0, wave1];

        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec: 0f, in cfg);

        Assert.Equal(SolveTier.Unavoidable, res.Tier);
        Assert.True(res.NeedsMove);
        Assert.True(
            wave0.SignedDistance(res.TargetPoint) >= cfg.SafetyMarginYalms - 0.01f,
            $"Emergency escape must flee Wave 0 eastward instead of being projected back by Wave +1, got {res.TargetPoint}.");
    }

    [Fact]
    public void NonTurretCastingMeleeInsideImminentUnavoidableHazardStillSetsMustInterruptCast()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 15f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { TurretModeEnabled = false, SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.30f };

        // 模拟武士读条居合（剩余 1.1s，未入滑步窗）且脚下 0.30s 后判定的大圈进入 Unavoidable。
        var castingSamurai = new SolverPlayerState
        {
            Position = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 1.1f,
            CurrentCastTotalSec = 1.3f,
            SlidecastWindowActive = false,
            EffectiveGcdSec = 2.15f
        };
        var combatValue = CombatValueField.CreateMelee(new Vector2(0f, -2f), 2.0f) with
        {
            IsCasting = true,
            RemainingCastSec = 1.1f,
            SlidecastReachYalms = 2.7f
        };
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 8f, startSec: 0.30f, endSec: 1.50f, id: 301u)
        ];

        var res = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, in combatValue, in castingSamurai, nowSec: 0f, in cfg);

        Assert.Equal(SolveTier.Unavoidable, res.Tier);
        Assert.True(res.NeedsMove);
        Assert.True(res.MustInterruptCast, "Casting melee inside an imminent Unavoidable hazard must interrupt cast to survive.");
    }

    [Fact]
    public void CrossTierHysteresisPreventsL0AndL2OscillationAcrossConsecutiveFrames()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 16f, 16f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.30f };
        var combatValue = CombatValueField.CreateMelee(new Vector2(0f, 0f), targetHitboxRadiusYalms: 2.0f);

        // 构造绕过中心半圆毒池贴近近战环的多帧序列，验证求解层级不在 L0Analytic <-> L2AnalyticRefined 之间高频翻转。
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(0f, 4.0f), radiusYalms: 3.5f, startSec: 0f, endSec: 10f, id: 401u)
        ];

        var pos = new Vector2(0.05f, 8.2f);
        var prevTier = SolveTier.None;
        var tierFlips = 0;
        for (var frame = 0; frame < 8; frame++)
        {
            var t = frame * 0.05f;
            var player = SolverPlayerState.Standing(pos, 6.0f);
            var res = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, in combatValue, in player, nowSec: t, in cfg);
            Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
            if (prevTier != SolveTier.None && res.Tier != prevTier && res.NeedsMove)
                tierFlips++;
            prevTier = res.Tier;

            if (res.NeedsMove)
            {
                var step = res.NextWaypoint - pos;
                var len = step.Length();
                if (len > 0.01f)
                    pos += (step / len) * MathF.Min(len, 6.0f * 0.05f);
            }
        }

        Assert.True(tierFlips <= 1, $"Expected stable tier commitment without L0<->L2 oscillation, observed {tierFlips} flips.");
    }

    [Fact]
    public void SyncRealtimeGuardDoesNotStopOrDeclareCompletedSafeOnEdgeOfDelayedSnapshotAoe()
    {
        var guard = new SyncRealtimeGuard();
        var budget = new LatencyBudgetModel(60f, hasRttSample: true);
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.30f };
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateRect(Vector2.Zero, 15f, 15f));

        // 延迟快照 AoE：中心 (0,0)，半径 5.0y，EndSec=4.0s，StartSec=3.65s（远超 0.30s ImminentHazardHorizonSec）。
        // 计划终点 (5.28, 0) 仅距边缘 0.28y；当玩家在 (5.00, 0) 距终点 0.28y <= ArrivalDeadband(0.30y) 时，
        // 玩家实际处于 rawSDF = 0.00y（AoE 边缘内侧，未达 0.25y 安全裕度）。
        ReadOnlySpan<HazardPrimitive> delayedAoe =
        [
            HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 5.0f, startSec: 3.65f, endSec: 4.00f, id: 501u)
        ];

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
            TargetPointXZ = new Vector2(5.28f, 0f),
            NextWaypointXZ = new Vector2(5.28f, 0f),
            SegmentCount = 1
        };
        plan.Segments[0] = new TrajectorySegment
        {
            StartXZ = new Vector2(3.5f, 0f),
            EndXZ = new Vector2(5.28f, 0f),
            ArriveAtSec = 1.30f,
            DepartAtSec = 1.30f,
            MoveMode = TrajectoryMoveMode.Run,
            Flags = TrajectorySegmentFlags.IsTerminalOfStage
        };

        // 1. t=1.25s（尚未到达计划 EndSec），玩家在 (5.00, 0) 落入终点死区但 rawSDF=0.00y < 0.25y：严禁提前停步！
        var inputAtEdge = new RealtimeGuardInput
        {
            CurrentEpoch = 1UL,
            SampledAtMs = 1_100L,
            NowSec = 1.25f,
            SelfPositionXZ = new Vector2(5.00f, 0f),
            MoveSpeedYalmsPerSec = 6.0f,
            LatencyBudget = budget,
            WalkableDomain = domain,
            Goal = GoalSpec.None(),
            SolverConfig = cfg
        };
        var decEdge = guard.Evaluate(in inputAtEdge, delayedAoe, ReadOnlySpan<ForbiddenFacingArc>.Empty, plan);
        Assert.True(decEdge.NeedsMove, "Guard must NOT stop in final deadband while rawSDF=0.00y < SafetyMargin on a delayed-snapshot AoE.");

        // 2. t=1.35s（刚过计划 EndSec=1.30s，在 CompletedPlanGraceSec 0.50s 内），玩家仍停在 (5.00, 0)：严禁误判 CompletedSafe！
        var inputAfterEnd = inputAtEdge with { SampledAtMs = 1_120L, NowSec = 1.35f };
        var decAfterEnd = guard.Evaluate(in inputAfterEnd, delayedAoe, ReadOnlySpan<ForbiddenFacingArc>.Empty);
        Assert.NotEqual(RealtimeGuardReason.CompletedSafe, decAfterEnd.Reason);
    }

    [Fact]
    public void AnalyticRefinerIsSegmentClearPermitsMidWalkEscapeWhenDelayedSnapshotActivatesDuringTravel()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, SnapshotCushionSec = 0.45f, ArrivalDeadbandYalms = 0.30f };

        // AoE 半径 8y，StartSec=1.15s（StartSec - SnapshotCushionSec = 0.70s 落于 [0.0s, 0.85s] 行走途中）。
        // 玩家在 (4, 0) 直线走到圈外（>= 8.55y）耗时 ~0.78s，途经 t=0.70s 时尚未完全出圈但始终单调远离圆心。
        var aoe = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 8.0f, startSec: 1.15f, endSec: 1.50f, id: 601u);
        ReadOnlySpan<HazardPrimitive> hazards = [aoe];
        var player = SolverPlayerState.Standing(new Vector2(4.0f, 0f), 6.0f);

        var l0Res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec: 0.0f, in cfg);

        Assert.Equal(SolveTier.L0Analytic, l0Res.Tier);
        Assert.True(l0Res.NeedsMove);
        Assert.True(
            aoe.SignedDistance(l0Res.TargetPoint) >= cfg.SafetyMarginYalms + cfg.ArrivalDeadbandYalms - 0.01f,
            $"Valid monotonic L0 escape must succeed past ArrivalDeadband, got tier={l0Res.Tier} rawSDF={aoe.SignedDistance(l0Res.TargetPoint):F3}.");

        // 验证存在 CombatValueField 时，绕障逃离活跃危险经 L1/L2 精修后绝不把目标压回 SafetyMargin + ArrivalDeadband 内侧。
        solver.ResetHysteresis();
        var combat = CombatValueField.CreateMelee(Vector2.Zero, targetHitboxRadiusYalms: 2.0f);
        var aoeL2 = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 8.0f, startSec: 2.0f, endSec: 2.8f, id: 603u);
        var blocker = HazardPrimitive.CreateCircle(new Vector2(8.5f, 0f), radiusYalms: 2.0f, startSec: 0f, endSec: 5.0f, id: 602u);
        ReadOnlySpan<HazardPrimitive> multiHazards = [aoeL2, blocker];
        var l2Res = solver.Solve(ws, in domain, multiHazards, HardConstraintBuffer.Empty, in combat, in player, nowSec: 0.0f, in cfg);

        Assert.NotEqual(SolveTier.Unavoidable, l2Res.Tier);
        Assert.True(l2Res.NeedsMove);
        Assert.True(
            aoeL2.SignedDistance(l2Res.TargetPoint) >= cfg.SafetyMarginYalms + cfg.ArrivalDeadbandYalms - 0.05f,
            $"Escape with active CombatValueField must preserve ArrivalDeadband margin outside AoE, got tier={l2Res.Tier} rawSDF={aoeL2.SignedDistance(l2Res.TargetPoint):F3}.");
    }

    [Fact]
    public void MovingAllySpreadEmitsLeadCapsuleAndDoesNotPreemptInFlightP0Solves()
    {
        var arenaSpec = ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 10f, 10f, 0f);
        var module = new TestEncounterModule(arenaSpec);
        var spread = new SpreadFromIconComponent(module, iconId: 376u, radiusYalms: 5.5f, durationSec: 5.3f, clearActionId: 37752u);
        var sink = new RecordingMechanicSink();

        var self = new EncounterActor { EntityId = SelfId, PositionYalms = new Vector3(95f, 0f, 100f), Role = JobRole.MeleeDps };
        var runnerStart = new EncounterActor { EntityId = 201UL, PositionYalms = new Vector3(104f, 0f, 100f), Role = JobRole.Healer };
        var stationary = new EncounterActor { EntityId = 202UL, PositionYalms = new Vector3(100f, 0f, 92f), Role = JobRole.RangedDps };

        spread.OnEventIcon(in self, 376u, self.EntityId, nowSec: 10.0f);
        spread.OnEventIcon(in runnerStart, 376u, runnerStart.EntityId, nowSec: 10.0f);
        spread.OnEventIcon(in stationary, 376u, stationary.EntityId, nowSec: 10.0f);

        // 连续 3 帧模拟队友 201 以 6y/s 向西直奔玩家，队友 202 静止不动。
        for (var step = 0; step < 3; step++)
        {
            var t = 10.0f + (step * 0.10f);
            var runner = runnerStart with { PositionYalms = new Vector3(104f - (step * 0.6f), 0f, 100f) };
            EncounterActor[] party = [self, runner, stationary];
            var world = new EncounterWorldView
            {
                NowSec = t,
                DeltaSec = 0.10f,
                Player = self,
                PlayerSlot = 0,
                Party = party,
                Actors = party,
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            sink.Clear();
            spread.Update(in world);
            spread.Emit(in world, sink);
        }

        Assert.Equal(2, sink.Hazards.Count);
        var movingHz = Assert.Single(sink.Hazards, h => h.OwnerEntityId == 201UL);
        var staticHz = Assert.Single(sink.Hazards, h => h.OwnerEntityId == 202UL);
        Assert.Equal(HazardShape.Capsule, movingHz.Shape);
        Assert.True(movingHz.SuppressSpatialPreemptionJitter);
        Assert.True(movingHz.SecondaryXZ.X < movingHz.OriginXZ.X - 0.5f, "Moving ally capsule must lead westward along ally velocity.");
        Assert.Equal(HazardShape.Circle, staticHz.Shape);
        Assert.True(staticHz.SuppressSpatialPreemptionJitter);

        // 验证 7 名移动队友携带型分散圈（SuppressSpatialPreemptionJitter=true）每帧漂移 >0.5y 绝不会改变 PreemptionEdgeHash 或打断在途 P0 求解。
        var clock = new StubComputeClock();
        using var kernel = new BlockingTestKernel();
        using var host = new AsyncTacticalComputeHost(kernel, clock);
        host.Start();

        var first = host.BeginSubmit();
        first.ArenaSummary = new TacticalArenaSummary { Arena = arenaSpec.ToArenaBounds() };
        first.HazardCount = 7;
        for (var i = 0; i < 7; i++)
        {
            first.Hazards[i] = HazardPrimitive.CreateCircle(
                new Vector2(94f + i, 100f), 5.5f, 14.95f, 15.30f,
                HazardCertainty.DeterministicStatic, ownerEntityId: (ulong)(201 + i), id: (uint)(1000 + i)) with
            {
                SuppressSpatialPreemptionJitter = true
            };
        }
        var hash0 = first.ComputePreemptionEdgeHash();
        host.CommitSubmit(ComputeTriggerPriority.P0Critical, sampledAtMs: 10_000L, nowSec: 10.0f);

        try
        {
            Assert.True(kernel.WaitUntilEntered());
            for (var frame = 1; frame <= 10; frame++)
            {
                var next = host.BeginSubmit();
                next.ArenaSummary = new TacticalArenaSummary { Arena = arenaSpec.ToArenaBounds() };
                next.HazardCount = 7;
                for (var i = 0; i < 7; i++)
                {
                    // 每帧移动 0.7y 跨过 0.5y 量化格。
                    next.Hazards[i] = HazardPrimitive.CreateCircle(
                        new Vector2(94f + i - (frame * 0.7f), 100f), 5.5f, 14.95f, 15.30f,
                        HazardCertainty.DeterministicStatic, ownerEntityId: (ulong)(201 + i), id: (uint)(1000 + i)) with
                    {
                        SuppressSpatialPreemptionJitter = true
                    };
                }
                Assert.Equal(hash0, next.ComputePreemptionEdgeHash());
                host.CommitSubmit(ComputeTriggerPriority.P0Critical, sampledAtMs: 10_000L + (frame * 16L), nowSec: 10.0f + (frame * 0.016f));
            }
        }
        finally
        {
            kernel.Release();
        }

        Assert.True(SpinWait.SpinUntil(() => host.CompletedSolveCount >= 1, 5000));
        Assert.Equal(0, kernel.CancelObserved);
        Assert.Equal(0L, host.PreemptedSolveCount);
        host.Stop();
    }

    [Fact]
    public void CooperativeHazardResolverRetainsUnavoidableSingleAllyDynamicHazardForMobilityAndSprint()
    {
        var resolver = new CooperativeHazardResolver();
        var kinematics = new AllyKinematicsTracker();
        var allyId = 301UL;
        AllySnapshot[] t0 = [new() { EntityId = allyId, Position = Vector2.Zero, Role = JobRole.Healer }];
        kinematics.Update(t0, Vector2.Zero, nowSec: 9.8f);
        kinematics.Update(t0, Vector2.Zero, nowSec: 10.0f);

        // 单个队友大圈（半径 12y，0.40s 后判定）：纯步行/疾跑均无法走出（UnavoidableByWalking = true），
        // 但仍须保留输出到 outResolvedHazards，避免向 MobilityEdgePlanner / 冲刺逻辑隐身。
        ReadOnlySpan<HazardPrimitive> raw =
        [
            HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 12.0f, startSec: 10.40f, endSec: 10.75f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: allyId, id: 701u)
        ];
        Span<HazardPrimitive> resolved = new HazardPrimitive[4];
        Span<CooperativeHazardVisual> visuals = stackalloc CooperativeHazardVisual[4];

        var output = resolver.Resolve(raw, kinematics, SrdResolverOptions.Default, selfPos: Vector2.Zero, 6.0f, nowSec: 10.0f, 0.25f, resolved, visuals);

        Assert.True(output.AnyUnavoidableByWalking);
        Assert.Equal(1, output.ResolvedHazardCount);
        Assert.Equal(HazardCertainty.DeterministicStatic, resolved[0].Certainty);
        Assert.Equal(701u, resolved[0].Id);
    }

    [Fact]
    public void ActiveDistantHazardWithMeleeSlightlyOutsideAttackRangeStillMovesAndTucksInsideDeadband()
    {
        // 复现 #10 A2：远处存在活跃危险，近战站在 hitboxDist = 3.05y（仅超出 2.85y 有效近战环 0.20y <= 0.30y 到达死区）。
        // 求解器必须返回 NeedsMove=true 且将目标内收至到达死区以内，使 MovementArbiter 实际将玩家拉进近战环。
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 15.5f, 15.5f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.30f };

        var bossPos = Vector2.Zero;
        const float combinedHitbox = 6.50f; // 6.0y boss + 0.5y player
        const float meleeReach = 2.85f;
        var combatValue = CombatValueField.CreateMelee(bossPos, combinedHitbox, targetFacingRad: 0f, meleeReachYalms: meleeReach);

        // 玩家站在 hitboxDist = 3.05y（centerDist = 9.55y，超出 effectiveMax = 9.35y 仅 0.20y）。
        var playerPos = new Vector2(0f, combinedHitbox + 3.05f);
        var player = SolverPlayerState.Standing(playerPos, 6.0f);

        // 远处活跃危险（不影响 Boss 周边近战区）。
        ReadOnlySpan<HazardPrimitive> distantHazard =
        [
            HazardPrimitive.CreateCircle(new Vector2(-12f, -12f), radiusYalms: 3.0f, startSec: 2.0f, endSec: 4.0f, id: 801u)
        ];

        var res = solver.Solve(ws, in domain, distantHazard, HardConstraintBuffer.Empty, in combatValue, in player, nowSec: 0f, in cfg);

        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(res.NeedsMove, "Melee at hitboxDist=3.05y with active distant hazard must walk back into melee range.");
        var moveDist = Vector2.Distance(playerPos, res.TargetPoint);
        Assert.True(
            moveDist > cfg.ArrivalDeadbandYalms,
            $"Move target must exceed ArrivalDeadband ({cfg.ArrivalDeadbandYalms:F2}y) so MovementArbiter actually moves, got {moveDist:F3}y.");
        var targetHitboxDist = Vector2.Distance(res.TargetPoint, bossPos) - combinedHitbox;
        Assert.True(
            targetHitboxDist <= meleeReach - cfg.ArrivalDeadbandYalms + 0.05f,
            $"Tucked melee target should leave deadband margin inside {meleeReach:F2}y, got hitboxDist={targetHitboxDist:F3}y.");
    }

    [Fact]
    public void ChainedLookaheadFourAlternatingHalfRoomsAppendsStage1AndStage2()
    {
        var kernel = new TacticalPipelineKernel();
        var input = new TacticalInputSlot();
        var plan = new CommittedTrajectoryPlan();
        var cancelSource = new SolveCancellationSource();
        var token = cancelSource.CreateToken(cancelSource.CurrentGeneration);

        var arena = ArenaBounds.CreateRect(Vector2.Zero, 12f, 12f);
        input.ArenaSummary = new TacticalArenaSummary { Arena = arena };
        input.SolverConfig = SolverConfig.Default;
        input.NowSec = 0f;
        input.SelfPositionXZ = new Vector2(-4f, 0f);
        input.ExtrapolatedSelfXZ = new Vector2(-4f, 0f);
        input.MoveSpeedYalmsPerSec = 6.0f;

        input.Hazards[0] = HazardPrimitive.CreateRect(new Vector2(-6f, 0f), 0f, 12f, 6f, 12f, startSec: 0.8f, endSec: 1.2f, id: 1u);
        input.HazardCount = 1;
        input.FutureHazards[0] = HazardPrimitive.CreateRect(new Vector2(6f, 0f), 0f, 12f, 6f, 12f, startSec: 2.1f, endSec: 2.5f, id: 2u);
        input.FutureHazards[1] = HazardPrimitive.CreateRect(new Vector2(-6f, 0f), 0f, 12f, 6f, 12f, startSec: 3.4f, endSec: 3.8f, id: 3u);
        input.FutureHazards[2] = HazardPrimitive.CreateRect(new Vector2(6f, 0f), 0f, 12f, 6f, 12f, startSec: 4.5f, endSec: 4.9f, id: 4u);
        input.FutureHazardCount = 3;

        kernel.Solve(input, plan, ref token);

        Assert.True(plan.IsValid);
        var stage0Count = plan.GetStage0SegmentCount();
        Assert.True(
            plan.SegmentCount > stage0Count,
            $"Expected future lookahead segments after Stage 0; tier={plan.Tier}, target={plan.TargetPointXZ}, stage0Count={stage0Count}, segCount={plan.SegmentCount}, seg0End={(plan.SegmentCount > 0 ? plan.Segments[0].EndXZ : Vector2.Zero)}, seg0Arr={(plan.SegmentCount > 0 ? plan.Segments[0].ArriveAtSec : -1f):F3}.");

        byte maxStage = 0;
        var hasStage1 = false;
        var hasStage2 = false;
        for (var i = stage0Count; i < plan.SegmentCount; i++)
        {
            ref readonly var seg = ref plan.Segments[i];
            Assert.True((seg.Flags & TrajectorySegmentFlags.IsFutureLookahead) != 0);
            if (seg.StageIndex == 1) hasStage1 = true;
            if (seg.StageIndex == 2) hasStage2 = true;
            if (seg.StageIndex > maxStage) maxStage = seg.StageIndex;
        }
        Assert.True(hasStage1, "Expected Stage +1 future lookahead segment.");
        Assert.True(hasStage2, "Expected Stage +2 future lookahead segment.");
        Assert.True(maxStage <= 2, $"Future lookahead must be capped at 2 stages, got StageIndex={maxStage}.");
    }

    [Fact]
    public void CasterTurretAlternatingWavesPreservesZeroInterruptsAndShortTravel()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 20f, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.CasterTurret with { SafetyMarginYalms = 0.25f, ExtraSafetyClearanceYalms = 1.0f };

        var wave1Chariot = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 4.2f, startSec: 2.2f, endSec: 2.8f, id: 201u);
        var wave2West = HazardPrimitive.CreateRect(new Vector2(-8.75f, 0f), 0f, 20f, 11.25f, 20f, startSec: 7.4f, endSec: 8.0f, id: 202u);
        var wave2SouthEdge = HazardPrimitive.CreateRect(new Vector2(0f, 10.75f), 0f, 9.25f, 20f, 9.25f, startSec: 10.0f, endSec: 10.8f, id: 203u);

        var pos = new Vector2(0f, 3.80f);
        var leyLinesCenter = new Vector2(0f, 3.80f);
        var activeBuf = new HazardPrimitive[4];
        var futureBuf = new HazardPrimitive[4];
        const long stepMs = 50L;
        const float stepSec = 0.05f;
        const float walkSpeed = 6.0f;
        const long castTotalMs = 2_000L;
        const long slidecastWindowMs = 450L;
        const long gcdCycleMs = 2_500L;

        var isCasting = true;
        var castRemainMs = castTotalMs;
        var gcdCooldownMs = 0L;
        var interrupts = 0;
        var totalMove = 0f;
        var firstInterruptInfo = string.Empty;

        for (long atMs = 0L; atMs <= 11_500L; atMs += stepMs)
        {
            var nowSec = atMs * 0.001f;
            var activeCount = 0;
            var futureCount = 0;
            if (nowSec < 2.8f)
            {
                activeBuf[activeCount++] = wave1Chariot;
            }
            else if (nowSec >= 3.2f && nowSec < 8.0f)
            {
                activeBuf[activeCount++] = wave2West;
                futureBuf[futureCount++] = wave2SouthEdge;
            }
            else if (nowSec >= 8.0f && nowSec < 10.8f)
            {
                activeBuf[activeCount++] = wave2SouthEdge;
            }

            var slidecastOpen = isCasting && castRemainMs <= slidecastWindowMs;
            var zones = SpatialValueZoneSet.Empty;
            if (nowSec < 2.8f)
            {
                var z = SpatialValueZone.CreateCircle(
                    1u, leyLinesCenter, radiusYalms: 2.85f, leaveCliffPenalty: 30f,
                    ZonePriorityLayer.SelfAnchor,
                    ZoneFlags.IsPrimarySelfAnchor | ZoneFlags.SampleBoundaryRing | ZoneFlags.IntersectActiveHazards | ZoneFlags.SuppressExtraClearance | ZoneFlags.RelaxNonExactGoal,
                    edgeSoftWeightScale: 0.15f, safeHorizonSec: 10f, boundarySampleCount: 12);
                zones.TryAdd(in z);
            }

            var player = new SolverPlayerState
            {
                Position = pos,
                MoveSpeedYalmsPerSec = walkSpeed,
                IsCasting = isCasting,
                RemainingCastSec = isCasting ? castRemainMs * 0.001f : 0f,
                SlidecastWindowActive = slidecastOpen,
                EffectiveGcdSec = 2.5f,
                CurrentCastTotalSec = isCasting ? castTotalMs * 0.001f : 0f,
                NextCastDurationSec = castTotalMs * 0.001f,
                ValueZones = zones
            };

            var earliestActiveStart = float.PositiveInfinity;
            for (var ai = 0; ai < activeCount; ai++)
                earliestActiveStart = MathF.Min(earliestActiveStart, activeBuf[ai].StartSec);
            var availableRatchetSteps = float.IsFinite(earliestActiveStart)
                ? Math.Clamp((int)MathF.Floor(MathF.Max(0f, earliestActiveStart - nowSec - cfg.SnapshotCushionSec) / 2.5f) + 1, 1, 2)
                : 1;
            var slidecastReach = 2.7f * availableRatchetSteps;
            var cv = CombatValueField.CreateCaster(
                Vector2.Zero, targetHitboxRadiusYalms: 2.0f,
                isCasting: isCasting, remainingCastSec: player.RemainingCastSec,
                slidecastReachYalms: slidecastReach, valueZones: zones);

            var res = solver.Solve(ws, in domain, activeBuf.AsSpan(0, activeCount), HardConstraintBuffer.Empty, in cv, in player, nowSec, in cfg, futureBuf.AsSpan(0, futureCount));
            var prevPos = pos;
            if (res.NeedsMove && res.MovePermittedNow)
            {
                var delta = res.NextWaypoint - pos;
                var d = delta.Length();
                if (d > 1e-5f)
                    pos = d <= walkSpeed * stepSec ? res.NextWaypoint : pos + ((delta / d) * (walkSpeed * stepSec));
            }

            var movedDist = Vector2.Distance(prevPos, pos);
            totalMove += movedDist;
            if (movedDist > 0.02f && isCasting && !slidecastOpen)
            {
                interrupts++;
                if (firstInterruptInfo.Length == 0)
                    firstInterruptInfo = $"t={nowSec:F2}s pos={prevPos} target={res.TargetPoint} tier={res.Tier} regime={res.Regime} slack={res.SlackToDeadlineSec:F2} pathLen={res.PathLengthYalms:F2} mustInt={res.MustInterruptCast}";
                isCasting = false;
                castRemainMs = 0L;
                gcdCooldownMs = 300L;
            }
            else if (isCasting)
            {
                castRemainMs -= stepMs;
                if (castRemainMs <= 0L)
                {
                    isCasting = false;
                    gcdCooldownMs = gcdCycleMs - castTotalMs;
                }
            }
            else
            {
                gcdCooldownMs -= stepMs;
                if (gcdCooldownMs <= 0L)
                {
                    isCasting = true;
                    castRemainMs = castTotalMs;
                }
            }
        }

        Assert.True(interrupts == 0, $"Expected 0 involuntary interrupts on S1B Caster, got {interrupts} (totalMove={totalMove:F2}y; first: {firstInterruptInfo}).");
        Assert.True(totalMove < 9.0f, $"Expected totalMove < 9.0y (>15% below 10.8y baseline), got {totalMove:F2}y.");
    }

    [Fact]
    public void EnemyOwnedRotatingConeAndRectAndMovingBossCircleAlwaysChangePreemptionEdgeHash()
    {
        const ulong bossEntityId = 0x4000_9999UL;
        const ulong allyEntityId = 0x1000_0201UL;

        var slot = new TacticalInputSlot();
        slot.ArenaSummary = new TacticalArenaSummary { Arena = ArenaBounds.CreateRect(Vector2.Zero, 15f, 15f) };
        slot.Allies[0] = new TacticalAllyPose { EntityId = allyEntityId, PositionXZ = new Vector2(4f, 0f), IsAlive = true };
        slot.AllyCount = 1;

        // 1. 敌方 Boss 读条扇形（OwnerEntityId != 0）：朝向旋转必须改变 P0 抢占边沿哈希。
        slot.Hazards[0] = HazardPrimitive.CreateCone(
            Vector2.Zero, facingRadians: 0f, radiusYalms: 20f, halfAngleRadians: MathF.PI * 0.25f,
            startSec: 1.0f, endSec: 4.0f, ownerEntityId: bossEntityId, id: 5001u);
        slot.HazardCount = 1;
        var coneHashA = slot.ComputePreemptionEdgeHash();

        slot.Hazards[0] = HazardPrimitive.CreateCone(
            Vector2.Zero, facingRadians: MathF.PI * 0.5f, radiusYalms: 20f, halfAngleRadians: MathF.PI * 0.25f,
            startSec: 1.0f, endSec: 4.0f, ownerEntityId: bossEntityId, id: 5001u);
        var coneHashB = slot.ComputePreemptionEdgeHash();
        Assert.NotEqual(coneHashA, coneHashB);

        // 2. 敌方 Boss 复用稳定 ID 的半场矩形（如 HalfFull 0x120300u，OwnerEntityId != 0）：翻转朝向必须改变哈希。
        slot.Hazards[0] = HazardPrimitive.CreateRect(
            Vector2.Zero, facingRadians: 0f, lengthYalms: 20f, halfWidthYalms: 10f, backLengthYalms: 0f,
            startSec: 1.0f, endSec: 4.0f, ownerEntityId: bossEntityId, id: 0x120300u);
        var rectHashA = slot.ComputePreemptionEdgeHash();

        slot.Hazards[0] = HazardPrimitive.CreateRect(
            Vector2.Zero, facingRadians: MathF.PI, lengthYalms: 20f, halfWidthYalms: 10f, backLengthYalms: 0f,
            startSec: 1.0f, endSec: 4.0f, ownerEntityId: bossEntityId, id: 0x120300u);
        var rectHashB = slot.ComputePreemptionEdgeHash();
        Assert.NotEqual(rectHashA, rectHashB);

        // 3. 敌方 Boss 圆形 AoE（OwnerEntityId = bossEntityId 不在小队中且未设抖动抑制）：原点变化必须改变哈希。
        slot.Hazards[0] = HazardPrimitive.CreateCircle(
            new Vector2(0f, 0f), radiusYalms: 6f, startSec: 1.0f, endSec: 4.0f,
            ownerEntityId: bossEntityId, id: 6001u);
        var bossCircleHashA = slot.ComputePreemptionEdgeHash();

        slot.Hazards[0] = HazardPrimitive.CreateCircle(
            new Vector2(5f, 0f), radiusYalms: 6f, startSec: 1.0f, endSec: 4.0f,
            ownerEntityId: bossEntityId, id: 6001u);
        var bossCircleHashB = slot.ComputePreemptionEdgeHash();
        Assert.NotEqual(bossCircleHashA, bossCircleHashB);

        // 4. 队友携带分散圈（OwnerEntityId 在 Allies 中或 SuppressSpatialPreemptionJitter=true）：0.5y 连续移动不刷新 P0 哈希。
        slot.Hazards[0] = HazardPrimitive.CreateCircle(
            new Vector2(4.0f, 0f), radiusYalms: 5.5f, startSec: 4.65f, endSec: 5.0f,
            ownerEntityId: allyEntityId, id: 7001u);
        var allyCircleHashA = slot.ComputePreemptionEdgeHash();

        slot.Hazards[0] = HazardPrimitive.CreateCircle(
            new Vector2(4.6f, 0f), radiusYalms: 5.5f, startSec: 4.65f, endSec: 5.0f,
            ownerEntityId: allyEntityId, id: 7001u);
        var allyCircleHashB = slot.ComputePreemptionEdgeHash();
        Assert.Equal(allyCircleHashA, allyCircleHashB);
    }

    [Fact]
    public void SyncRealtimeGuardTracksWave0RelaxedPlanWithoutReflexSpamWhenWave1HitsTargetLater()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 15f, 15f);
        var domain = WalkableDomain.FromArena(arena);
        var guard = new SyncRealtimeGuard();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, SnapshotCushionSec = 0.45f, ArrivalDeadbandYalms = 0.30f };

        // 模拟 Wave 0 阶段降级解：玩家在 (0, 0) 躲避 T+0.50s 覆盖西半场的 Wave 0，逃生至 (+2.40, 0)（EndSec = T+0.40s）；
        // Wave +1 在 T+1.80s 覆盖东半场（覆盖目标点 (+2.40, 0)，但在到达后 1.40s 才判定）。
        var plan = new CommittedTrajectoryPlan
        {
            Epoch = 1UL,
            Generation = 1L,
            InputSampledAtMs = 1_000L,
            SolvedAtSec = 0.0f,
            CommitAtSec = 0.0f,
            IsValid = true,
            Tier = SolveTier.L0Analytic,
            PlanNeedsMove = true,
            NeedsMove = true,
            TargetPointXZ = new Vector2(2.40f, 0f),
            NextWaypointXZ = new Vector2(2.40f, 0f),
            SegmentCount = 1
        };
        plan.Segments[0] = new TrajectorySegment
        {
            StartXZ = Vector2.Zero,
            EndXZ = new Vector2(2.40f, 0f),
            ArriveAtSec = 0.40f,
            DepartAtSec = 0.40f,
            MoveMode = TrajectoryMoveMode.Run,
            StageIndex = 0,
            DeadlineSec = 0.50f,
            Flags = TrajectorySegmentFlags.IsTerminalOfStage
        };

        ReadOnlySpan<HazardPrimitive> wave0AndWave1 =
        [
            HazardPrimitive.CreateRect(new Vector2(-7.5f, 0f), 0f, 15f, 7.5f, 15f, startSec: 0.50f, endSec: 0.85f, id: 901u),
            HazardPrimitive.CreateRect(new Vector2(7.5f, 0f), 0f, 15f, 7.5f, 15f, startSec: 1.80f, endSec: 2.15f, id: 902u)
        ];

        // 1. 步行途中（t=0.15s，位于 (+0.90, 0)）：Wave +1 在 T+1.80s 远超到达即时窗，必须保持 TrackingCommittedPlan 而非误熔断回退。
        var midWalkInput = new RealtimeGuardInput
        {
            CurrentEpoch = 1UL,
            SampledAtMs = 1_100L,
            NowSec = 0.15f,
            SelfPositionXZ = new Vector2(0.90f, 0f),
            MoveSpeedYalmsPerSec = 6.0f,
            LatencyBudget = LatencyBudgetModel.Default,
            WalkableDomain = domain,
            Goal = GoalSpec.None(),
            SolverConfig = cfg
        };
        var midDec = guard.Evaluate(in midWalkInput, wave0AndWave1, ReadOnlySpan<ForbiddenFacingArc>.Empty, plan);
        Assert.Equal(RealtimeGuardReason.TrackingCommittedPlan, midDec.Reason);
        Assert.False(midDec.GuardFallbackActive);
        Assert.True(midDec.NeedsMove);

        // 2. 若新刷出即时危险在到达时刻附近（T+0.55s）直接覆盖计划目标 (+2.40, 0)，仍须立即熔断至 ImminentHazardReflexFallback。
        ReadOnlySpan<HazardPrimitive> compromisedTargetHazards =
        [
            wave0AndWave1[0],
            HazardPrimitive.CreateCircle(new Vector2(2.40f, 0f), radiusYalms: 3.0f, startSec: 0.55f, endSec: 0.90f, id: 903u)
        ];
        var compDec = guard.Evaluate(in midWalkInput, compromisedTargetHazards, ReadOnlySpan<ForbiddenFacingArc>.Empty);
        Assert.Equal(RealtimeGuardReason.ImminentHazardReflexFallback, compDec.Reason);
        Assert.True(compDec.GuardFallbackActive);
    }

    [Fact]
    public void Wave0StageRelaxation_WaitsOutsideEarlierBlockingBandBeforeEnteringLaterDonutSafeCenter()
    {
        var arena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 18f, 15f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;
        var goal = GoalSpec.None();
        var player = new SolverPlayerState { Position = new Vector2(88.4f, 107.3f), MoveSpeedYalmsPerSec = 6f };

        // Wave 0: active sweep band Z in [95, 105] resolving at t=5.07s (does NOT hit player at Z=107.3).
        // Wave 1: donut centered at (100, 100) (safe interior r<=3 completely inside Wave 0 band) resolving at t=6.89s.
        var hazards = new[]
        {
            HazardPrimitive.CreateRect(new Vector2(82f, 100f), MathF.PI * 0.5f, 36f, 5f, 0f, startSec: 3.57f, endSec: 5.07f, id: 1001u, dangerWeight: 5f),
            HazardPrimitive.CreateDonut(new Vector2(100f, 100f), 3f, 50f, startSec: 6.39f, endSec: 6.89f, id: 1002u, dangerWeight: 3.5f)
        };

        var res = solver.Solve(ws, in domain, hazards, in goal, in player, nowSec: 3.70f, in cfg);
        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(res.TargetPoint.Y >= 105.0f,
            $"Solver must stay outside active Wave 0 band Z in [95,105] while pre-positioning, got {res.TargetPoint}.");
    }

    [Fact]
    public void Wave0StageRelaxation_LongPersistentVoidzoneDoesNotDeferEarlierResolvingDonut()
    {
        var arena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 18f, 15f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;
        var goal = GoalSpec.None();
        var player = new SolverPlayerState { Position = new Vector2(90f, 100f), MoveSpeedYalmsPerSec = 6f };

        // Persistent voidzone far away (EndSec=60s) must NOT act as an earlier-resolving Wave 0 deferring the donut.
        var hazards = new[]
        {
            HazardPrimitive.CreateCircle(new Vector2(114f, 112f), 4f, startSec: 0f, endSec: 60f, id: 2001u, dangerWeight: 5f),
            HazardPrimitive.CreateDonut(new Vector2(100f, 100f), 3f, 50f, startSec: 2.5f, endSec: 3.0f, id: 2002u, dangerWeight: 3.5f)
        };

        var res = solver.Solve(ws, in domain, hazards, in goal, in player, nowSec: 1.0f, in cfg);
        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(Vector2.Distance(res.TargetPoint, new Vector2(100f, 100f)) <= 3.0f,
            $"Expected solver to enter donut safe center (100,100), got {res.TargetPoint}.");
    }
}
