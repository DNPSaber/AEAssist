using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>多波机制组件发射 Stage +1/+2 FutureHazards、求解器端到端联动与零堆分配业务行为测试。</summary>
[Collection(AllocationMeasurementCollection.Name)]
public sealed class MultiWaveFutureHazardsComponentTests
{
    private sealed class CountingMechanicSink : IMechanicSink
    {
        public int HazardCount;
        public int FutureHazardCount;
        public int TrailingWaveCount;
        public float Checksum;

        public void ResetCounts()
        {
            HazardCount = 0;
            FutureHazardCount = 0;
            TrailingWaveCount = 0;
            Checksum = 0f;
        }

        public void SubmitHazard(in HazardSpec hazard)
        {
            HazardCount++;
            Checksum += hazard.EndSec;
        }

        public void SubmitFutureHazard(in HazardSpec hazard)
        {
            FutureHazardCount++;
            Checksum += hazard.StartSec + hazard.EndSec;
        }

        public void SetArenaBounds(in ArenaBoundsSpec bounds) { }
        public void SubmitGoal(in GoalHintSpec goal) { }
        public void SubmitSlotAssignment(in SlotAssignmentSpec assignment) { }
        public void SubmitCoupledBand(in CoupledBandSpec band) { }
        public void SubmitTemporalAnchor(in TemporalAnchorSpec anchor) { }
        public void SubmitCloneProjection(in CloneProjectionSpec clone) { }
        public void SubmitDebuffWave(in DebuffWaveSpec wave) { }
        public void SubmitTrailingWave(in TrailingWaveSpec wave) => TrailingWaveCount++;
        public void SubmitKinematicsOverride(in KinematicsSpec kinematics) { }
        public void SubmitSprintWindow(in SprintWindowSpec sprintWindow) { }
        public void SubmitPriorityTarget(in PriorityTargetSpec priorityTarget) { }
        public void SubmitRadarMarker(in RadarMarkerSpec marker) { }
        public void SubmitCombatHint(in CombatHintSpec hint) { }
        public void SetBranchState(byte activeBranchMask, bool hasResolvedBranch, byte resolvedBranchId) { }
    }

    [Fact]
    public void IMechanicSink_DefaultSubmitFutureHazard_IsBackwardCompatibleNoOp()
    {
        IMechanicSink sink = NoOpMechanicSink.Instance;
        var spec = HazardSpec.Circle(new Vector2(3f, 4f), 5f, 1.5f, 2.0f, id: 901u);
        sink.SubmitFutureHazard(in spec);
        Assert.NotNull(sink);
    }

    [Fact]
    public void ExaflareComponent_EmitsStagePlus1AndPlus2FutureHazards_AndReducesSolverTotalTravel()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 18f, 18f);
        var domain = WalkableDomain.FromArena(arena);
        var cfg = SolverConfig.Default;

        var module = new TestEncounterModule(ArenaBoundsSpec.Rect(Vector2.Zero, 18f, 18f));
        var exa = new ExaflareComponent(
            module,
            firstActionId: 30001u,
            restActionId: 30002u,
            radiusYalms: 5.0f,
            stepDistanceYalms: 5.0f,
            intervalSec: 1.5f,
            totalExplosions: 5);

        // 地火从 (0, 0) 朝正东 (+X，RotationRad = +π/2) 连续推进 5 步，每步前进 5y、间隔 1.5s。
        var caster = new EncounterActor { EntityId = 10UL, PositionYalms = Vector3.Zero };
        var cast = new ActorCastInfo
        {
            ActionId = 30001u,
            LocationXZ = Vector2.Zero,
            HasLocation = true,
            RotationRad = MathF.PI * 0.5f,
            EndSec = 2.0f
        };
        exa.OnCastStarted(in caster, in cast, nowSec: 0f);

        var sink = new RecordingMechanicSink();
        var world = new EncounterWorldView { NowSec = 0f, RunState = module.RunState };
        exa.Emit(in world, sink);

        var wave = Assert.Single(sink.TrailingWaves);
        Assert.Equal(5, wave.RemainingSteps);
        Assert.Equal(2, sink.FutureHazards.Count);

        // Stage +1 中心 (+5, 0)，命中 3.5s -> 窗口 [3.15, 3.65]；Stage +2 中心 (+10, 0)，命中 5.0s -> 窗口 [4.65, 5.15]。
        Assert.Equal(HazardShape.Circle, sink.FutureHazards[0].Shape);
        Assert.True(Vector2.Distance(new Vector2(5f, 0f), sink.FutureHazards[0].OriginXZ) < 0.01f);
        Assert.Equal(3.15f, sink.FutureHazards[0].StartSec, precision: 2);
        Assert.Equal(3.65f, sink.FutureHazards[0].EndSec, precision: 2);
        Assert.Equal(unchecked(wave.WaveId + 1u), sink.FutureHazards[0].Id);
        Assert.True(sink.FutureHazards[0].IsTrailingWave);

        Assert.True(Vector2.Distance(new Vector2(10f, 0f), sink.FutureHazards[1].OriginXZ) < 0.01f);
        Assert.Equal(4.65f, sink.FutureHazards[1].StartSec, precision: 2);
        Assert.Equal(5.15f, sink.FutureHazards[1].EndSec, precision: 2);
        Assert.Equal(unchecked(wave.WaveId + 2u), sink.FutureHazards[1].Id);

        // 构造 Stage 0 与后续波次原语，端到端对比盲解 vs 馈入 FutureHazards 的求解结果。
        var stage0 = HazardPrimitive.CreateCircle(
            wave.OriginXZ, wave.RadiusYalms,
            startSec: MathF.Max(0f, wave.FirstHitAtSec - 0.35f),
            endSec: wave.FirstHitAtSec + 0.15f,
            id: wave.WaveId);
        var future1 = sink.FutureHazards[0].ToPrimitive();
        var future2 = sink.FutureHazards[1].ToPrimitive();
        ReadOnlySpan<HazardPrimitive> active = [stage0];
        ReadOnlySpan<HazardPrimitive> future = [future1, future2];

        // 玩家在 (+2.8, +1.5)：距东侧圆边仅 ~2.5y（但正落在地火推进轨道上），距北侧侧移约 ~3.8y（一步离开整条轨道）。
        var startPos = new Vector2(2.8f, 1.5f);
        var player = SolverPlayerState.Standing(startPos, 6.0f);

        var blindSolver = new HybridAvoidanceSolver();
        var blindWs = new SolverWorkspace();
        var blindStep0 = blindSolver.Solve(blindWs, in domain, active, HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty);
        var blindPlayer1 = SolverPlayerState.Standing(blindStep0.TargetPoint, 6.0f);
        var blindStep1 = blindSolver.Solve(blindWs, in domain, [future1], HardConstraintBuffer.Empty, CombatValueField.None, in blindPlayer1, nowSec: 2.2f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty);
        var blindPlayer2 = SolverPlayerState.Standing(blindStep1.TargetPoint, 6.0f);
        var blindStep2 = blindSolver.Solve(blindWs, in domain, [future2], HardConstraintBuffer.Empty, CombatValueField.None, in blindPlayer2, nowSec: 3.7f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty);
        var blindTotalDist = Vector2.Distance(startPos, blindStep0.TargetPoint)
            + Vector2.Distance(blindStep0.TargetPoint, blindStep1.TargetPoint)
            + Vector2.Distance(blindStep1.TargetPoint, blindStep2.TargetPoint);

        var jointSolver = new HybridAvoidanceSolver();
        var jointWs = new SolverWorkspace();
        var jointStep0 = jointSolver.Solve(jointWs, in domain, active, HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec: 0f, in cfg, future);
        var jointPlayer1 = SolverPlayerState.Standing(jointStep0.TargetPoint, 6.0f);
        var jointStep1 = jointSolver.Solve(jointWs, in domain, [future1], HardConstraintBuffer.Empty, CombatValueField.None, in jointPlayer1, nowSec: 2.2f, in cfg, [future2]);
        var jointPlayer2 = SolverPlayerState.Standing(jointStep1.TargetPoint, 6.0f);
        var jointStep2 = jointSolver.Solve(jointWs, in domain, [future2], HardConstraintBuffer.Empty, CombatValueField.None, in jointPlayer2, nowSec: 3.7f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty);
        var jointTotalDist = Vector2.Distance(startPos, jointStep0.TargetPoint)
            + Vector2.Distance(jointStep0.TargetPoint, jointStep1.TargetPoint)
            + Vector2.Distance(jointStep1.TargetPoint, jointStep2.TargetPoint);

        Assert.NotEqual(SolveTier.Unavoidable, jointStep0.Tier);
        Assert.Equal(0f, jointStep0.Stage1CostToGoYalms, precision: 2);
        Assert.True(future1.SignedDistance(jointStep0.TargetPoint) >= cfg.SafetyMarginYalms - 0.01f,
            $"Joint Stage 0 target {jointStep0.TargetPoint} should already clear Exaflare Stage +1.");
        Assert.True(future2.SignedDistance(jointStep0.TargetPoint) >= cfg.SafetyMarginYalms - 0.01f,
            $"Joint Stage 0 target {jointStep0.TargetPoint} should already clear Exaflare Stage +2.");
        Assert.False(jointStep1.PlanNeedsMove, "After single sideways dodge, Stage +1 should require zero extra move.");
        Assert.False(jointStep2.PlanNeedsMove, "After single sideways dodge, Stage +2 should require zero extra move.");
        Assert.True(jointTotalDist < blindTotalDist - 0.5f,
            $"Expected multi-wave Exaflare travel ({jointTotalDist:F2}y) strictly shorter than blind greedy ({blindTotalDist:F2}y).");

        // 同步验证 TacticalPipelineKernel 接收 Exaflare FutureHazards 后直接一步清出推进轨道。
        var kernel = new TacticalPipelineKernel();
        var kInput = new TacticalInputSlot
        {
            ArenaSummary = new TacticalArenaSummary { Arena = arena },
            SolverConfig = cfg,
            NowSec = 0f,
            SelfPositionXZ = startPos,
            ExtrapolatedSelfXZ = startPos,
            MoveSpeedYalmsPerSec = 6.0f
        };
        kInput.Hazards[0] = stage0;
        kInput.HazardCount = 1;
        kInput.FutureHazards[0] = future1;
        kInput.FutureHazards[1] = future2;
        kInput.FutureHazardCount = 2;
        var kPlan = new CommittedTrajectoryPlan();
        var cancel = new SolveCancellationToken();
        kernel.Solve(kInput, kPlan, ref cancel);
        Assert.True(kPlan.IsValid);
        Assert.Equal(0f, kPlan.Stage1CostToGoYalms, precision: 2);
        Assert.True(future1.SignedDistance(kPlan.TargetPointXZ) >= cfg.SafetyMarginYalms - 0.01f);
        Assert.True(future2.SignedDistance(kPlan.TargetPointXZ) >= cfg.SafetyMarginYalms - 0.01f);

        // 边界校验：逐次推进至剩余 2 步 -> 仅发 1 个 FutureHazard；剩余 1 步 -> 发 0 个 FutureHazard。
        exa.OnEventCast(in caster, new ActorCastInfo { ActionId = 30001u, LocationXZ = Vector2.Zero, HasLocation = true }, nowSec: 2.0f);
        exa.OnEventCast(in caster, new ActorCastInfo { ActionId = 30002u, LocationXZ = new Vector2(5f, 0f), HasLocation = true }, nowSec: 3.5f);
        exa.OnEventCast(in caster, new ActorCastInfo { ActionId = 30002u, LocationXZ = new Vector2(10f, 0f), HasLocation = true }, nowSec: 5.0f);
        sink.Clear();
        exa.Emit(new EncounterWorldView { NowSec = 5.2f, RunState = module.RunState }, sink);
        Assert.Single(sink.FutureHazards);

        exa.OnEventCast(in caster, new ActorCastInfo { ActionId = 30002u, LocationXZ = new Vector2(15f, 0f), HasLocation = true }, nowSec: 6.5f);
        sink.Clear();
        exa.Emit(new EncounterWorldView { NowSec = 6.7f, RunState = module.RunState }, sink);
        Assert.Empty(sink.FutureHazards);

        // 已过期时刻不误报 FutureHazards。
        sink.Clear();
        exa.Emit(new EncounterWorldView { NowSec = 20.0f, RunState = module.RunState }, sink);
        Assert.Empty(sink.FutureHazards);
    }

    [Fact]
    public void ConcentricAoeComponent_EmitsFutureRings_DrivesAftermathAndMinimalMoveInBothDirections()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var cfg = SolverConfig.Default;

        var module = new TestEncounterModule(ArenaBoundsSpec.Circle(Vector2.Zero, 20f));
        // 内圆 (0..6) -> 中月环 (6..12) -> 外月环 (12..20)，每环间隔 2.0s。
        var concentric = new ConcentricAoeComponent(
            module,
            actionIds: [40001u, 40002u, 40003u],
            innerRadii: [0f, 6f, 12f],
            outerRadii: [6f, 12f, 20f],
            intervalSec: 2.0f,
            reverseOrder: false);

        var boss = new EncounterActor { EntityId = 20UL, PositionYalms = Vector3.Zero };
        concentric.OnCastStarted(in boss, new ActorCastInfo { ActionId = 40001u, LocationXZ = Vector2.Zero, HasLocation = true, EndSec = 1.2f }, nowSec: 0f);

        var sink = new RecordingMechanicSink();
        concentric.Emit(new EncounterWorldView { NowSec = 0f, RunState = module.RunState }, sink);

        var ring0Spec = Assert.Single(sink.Hazards);
        Assert.Equal(HazardShape.Circle, ring0Spec.Shape);
        Assert.Equal(6f, ring0Spec.Param1);
        Assert.Equal(1.2f, ring0Spec.EndSec, precision: 2);

        Assert.Equal(2, sink.FutureHazards.Count);
        var ring1Spec = sink.FutureHazards[0];
        var ring2Spec = sink.FutureHazards[1];
        Assert.Equal(HazardShape.Donut, ring1Spec.Shape);
        Assert.Equal(6f, ring1Spec.Param2);
        Assert.Equal(12f, ring1Spec.Param1);
        Assert.Equal(2.85f, ring1Spec.StartSec, precision: 2);
        Assert.Equal(3.20f, ring1Spec.EndSec, precision: 2);
        Assert.Equal(40002u, ring1Spec.Id);

        Assert.Equal(HazardShape.Donut, ring2Spec.Shape);
        Assert.Equal(12f, ring2Spec.Param2);
        Assert.Equal(20f, ring2Spec.Param1);
        Assert.Equal(4.85f, ring2Spec.StartSec, precision: 2);
        Assert.Equal(5.20f, ring2Spec.EndSec, precision: 2);
        Assert.Equal(40003u, ring2Spec.Id);

        // 1. 玩家站在中环 (0, 7.0)，近战打原点 Boss (hitbox=2y)：
        //    内圆 1.2s 后即将炸完腾出内圈，中月环 2.85..3.2s 随后判定；
        //    将组件发射的内圆 + 下一环中月环 + 下两环外月环馈入求解器，自然激活火中取栗（Aftermath）一步跨入刚炸完的内环！
        var ring0 = ring0Spec.ToPrimitive();
        var ring1 = ring1Spec.ToPrimitive();
        var ring2 = ring2Spec.ToPrimitive();

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var melee = CombatValueField.CreateMelee(Vector2.Zero, targetHitboxRadiusYalms: 2.0f);
        var playerMid = SolverPlayerState.Standing(new Vector2(0f, 7.0f), 6.0f);
        var resAftermath = solver.Solve(ws, in domain, [ring0, ring1], HardConstraintBuffer.Empty, in melee, in playerMid, nowSec: 0f, in cfg, [ring2]);

        Assert.NotEqual(SolveTier.Unavoidable, resAftermath.Tier);
        Assert.True(resAftermath.UsedAftermathCandidate, "Concentric future ring should activate Aftermath step-in.");
        Assert.True(resAftermath.HasSippWait);
        Assert.True(resAftermath.WaitDurationSec >= 1.2f, $"Expected wait >= 1.2s for inner ring resolution, got {resAftermath.WaitDurationSec:F2}s.");
        Assert.True(resAftermath.TargetPoint.Length() < 5.8f, $"Expected step-in inside vacated inner ring (r<5.8), got {resAftermath.TargetPoint}.");
        Assert.True(ring1.SignedDistance(resAftermath.TargetPoint) >= cfg.SafetyMarginYalms - 0.01f);
        Assert.True(ring2.SignedDistance(resAftermath.TargetPoint) >= cfg.SafetyMarginYalms - 0.01f);
        Assert.True(resAftermath.RequiredMoveDistanceYalms < 2.5f,
            $"Aftermath inward step ({resAftermath.RequiredMoveDistanceYalms:F2}y) must beat >5.3y outward escape.");

        // 2. 验证反向收缩环（reverseOrder = true：外 -> 中 -> 内）准确按逆序发射未来环且末环发射 0 个 FutureHazard。
        var reverseConcentric = new ConcentricAoeComponent(
            module,
            actionIds: [40101u, 40102u, 40103u],
            innerRadii: [0f, 6f, 12f],
            outerRadii: [6f, 12f, 20f],
            intervalSec: 2.0f,
            reverseOrder: true);
        reverseConcentric.OnCastStarted(in boss, new ActorCastInfo { ActionId = 40101u, LocationXZ = Vector2.Zero, HasLocation = true, EndSec = 2.0f }, nowSec: 0f);

        sink.Clear();
        reverseConcentric.Emit(new EncounterWorldView { NowSec = 0f, RunState = module.RunState }, sink);
        Assert.Equal(2, sink.FutureHazards.Count);
        Assert.Equal(HazardShape.Donut, sink.FutureHazards[0].Shape);
        Assert.Equal(6f, sink.FutureHazards[0].Param2);
        Assert.Equal(12f, sink.FutureHazards[0].Param1);
        Assert.Equal(HazardShape.Circle, sink.FutureHazards[1].Shape);
        Assert.Equal(6f, sink.FutureHazards[1].Param1);

        // 推进至中环 -> 仅发 1 个内圆未来环；推进至末环 -> 发 0 个未来环。
        reverseConcentric.OnEventCast(in boss, new ActorCastInfo { ActionId = 40103u }, nowSec: 2.0f);
        sink.Clear();
        reverseConcentric.Emit(new EncounterWorldView { NowSec = 2.1f, RunState = module.RunState }, sink);
        var lastFuture = Assert.Single(sink.FutureHazards);
        Assert.Equal(HazardShape.Circle, lastFuture.Shape);

        reverseConcentric.OnEventCast(in boss, new ActorCastInfo { ActionId = 40102u }, nowSec: 4.0f);
        sink.Clear();
        reverseConcentric.Emit(new EncounterWorldView { NowSec = 4.1f, RunState = module.RunState }, sink);
        Assert.Empty(sink.FutureHazards);

        // 已过期时刻不误报已结束环。
        sink.Clear();
        concentric.Emit(new EncounterWorldView { NowSec = 20.0f, RunState = module.RunState }, sink);
        Assert.Empty(sink.Hazards);
        Assert.Empty(sink.FutureHazards);
    }

    [Fact]
    public void RotatingAoeComponent_EmitsFutureRotations_EliminatesReverseDetourForConeRectAndCross()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 18f);
        var domain = WalkableDomain.FromArena(arena);
        var cfg = SolverConfig.Default;

        var module = new TestEncounterModule(ArenaBoundsSpec.Circle(Vector2.Zero, 18f));
        // 顺时针 (+45°) 旋转扇形：半径 16y、半角 30°、间隔 1.6s、共 5 跳。
        var rotatingCone = new RotatingAoeComponent(
            module,
            startActionId: 50001u,
            stepActionId: 50002u,
            shape: HazardShape.Cone,
            param1: 16f,
            param2: MathF.PI / 6f,
            incrementRad: MathF.PI / 4f,
            timeBetweenActivationsSec: 1.6f,
            maxRotations: 5);

        var boss = new EncounterActor { EntityId = 30UL, PositionYalms = Vector3.Zero };
        rotatingCone.OnCastStarted(in boss, new ActorCastInfo { ActionId = 50001u, LocationXZ = Vector2.Zero, HasLocation = true, RotationRad = 0f, EndSec = 2.2f }, nowSec: 0f);

        var sink = new RecordingMechanicSink();
        rotatingCone.Emit(new EncounterWorldView { NowSec = 0f, RunState = module.RunState }, sink);

        var step0Spec = Assert.Single(sink.Hazards);
        Assert.Equal(HazardShape.Cone, step0Spec.Shape);
        Assert.Equal(0f, step0Spec.FacingRad, precision: 3);
        Assert.Equal(1.85f, step0Spec.StartSec, precision: 2);
        Assert.Equal(2.20f, step0Spec.EndSec, precision: 2);
        Assert.Equal(2, sink.FutureHazards.Count);
        Assert.Equal(MathF.PI / 4f, sink.FutureHazards[0].FacingRad, precision: 3);
        Assert.Equal(3.45f, sink.FutureHazards[0].StartSec, precision: 2);
        Assert.Equal(3.80f, sink.FutureHazards[0].EndSec, precision: 2);
        Assert.Equal(MathF.PI / 2f, sink.FutureHazards[1].FacingRad, precision: 3);
        Assert.Equal(5.05f, sink.FutureHazards[1].StartSec, precision: 2);
        Assert.Equal(5.40f, sink.FutureHazards[1].EndSec, precision: 2);

        var step0 = step0Spec.ToPrimitive();
        var step1 = sink.FutureHazards[0].ToPrimitive();
        var step2 = sink.FutureHazards[1].ToPrimitive();

        // 玩家在 +5° 处（距离 8y，即 (+0.70, +7.97)）：
        // 盲解贪心会往更近的 +30° 边缘逃逸（顺着旋转前方跑），随后被 +45° 扇形追打而被迫折返；
        // 馈入 FutureHazards 后，求解器一步撤至 -34° 旋转尾后安全区，后续 2 跳零移动且总位移严格更短！
        var startAngle = 5f * (MathF.PI / 180f);
        var startPos = MechanicsMath.DirectionFromFacing(startAngle) * 8.0f;
        var player = SolverPlayerState.Standing(startPos, 6.0f);

        var blindSolver = new HybridAvoidanceSolver();
        var blindWs = new SolverWorkspace();
        var blind0 = blindSolver.Solve(blindWs, in domain, [step0], HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty);
        var blind1 = blindSolver.Solve(blindWs, in domain, [step1], HardConstraintBuffer.Empty, CombatValueField.None, SolverPlayerState.Standing(blind0.TargetPoint, 6.0f), nowSec: 2.3f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty);
        var blind2 = blindSolver.Solve(blindWs, in domain, [step2], HardConstraintBuffer.Empty, CombatValueField.None, SolverPlayerState.Standing(blind1.TargetPoint, 6.0f), nowSec: 3.9f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty);
        var blindTotalDist = Vector2.Distance(startPos, blind0.TargetPoint)
            + Vector2.Distance(blind0.TargetPoint, blind1.TargetPoint)
            + Vector2.Distance(blind1.TargetPoint, blind2.TargetPoint);

        var jointSolver = new HybridAvoidanceSolver();
        var jointWs = new SolverWorkspace();
        var joint0 = jointSolver.Solve(jointWs, in domain, [step0], HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec: 0f, in cfg, [step1, step2]);
        var joint1 = jointSolver.Solve(jointWs, in domain, [step1], HardConstraintBuffer.Empty, CombatValueField.None, SolverPlayerState.Standing(joint0.TargetPoint, 6.0f), nowSec: 2.3f, in cfg, [step2]);
        var joint2 = jointSolver.Solve(jointWs, in domain, [step2], HardConstraintBuffer.Empty, CombatValueField.None, SolverPlayerState.Standing(joint1.TargetPoint, 6.0f), nowSec: 3.9f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty);
        var jointTotalDist = Vector2.Distance(startPos, joint0.TargetPoint)
            + Vector2.Distance(joint0.TargetPoint, joint1.TargetPoint)
            + Vector2.Distance(joint1.TargetPoint, joint2.TargetPoint);

        Assert.True(blind0.TargetPoint.X > 0f, $"Blind greedy solver expected to step clockwise into +X, got {blind0.TargetPoint}.");
        Assert.True(joint0.TargetPoint.X < 0f, $"Multi-wave rotating solver expected to step behind CW sweep into -X, got {joint0.TargetPoint}.");
        Assert.Equal(0f, joint0.Stage1CostToGoYalms, precision: 2);
        Assert.False(joint1.PlanNeedsMove, "Stage +1 rotation should need zero extra movement after stepping behind sweep.");
        Assert.False(joint2.PlanNeedsMove, "Stage +2 rotation should need zero extra movement after stepping behind sweep.");
        Assert.True(jointTotalDist < blindTotalDist - 1.0f,
            $"Expected rotating lookahead travel ({jointTotalDist:F2}y) strictly shorter than blind ({blindTotalDist:F2}y).");

        // 验证 Rect 与 Cross 形状及末步边界（剩余 2 步发 1 个，剩余 1 步发 0 个）。
        var rotatingCross = new RotatingAoeComponent(module, 50101u, 50102u, HazardShape.Cross, 20f, 4f, -MathF.PI / 8f, 2.0f, maxRotations: 2);
        rotatingCross.OnCastStarted(in boss, new ActorCastInfo { ActionId = 50101u, LocationXZ = Vector2.Zero, HasLocation = true, RotationRad = 0f, EndSec = 2.0f }, nowSec: 0f);
        sink.Clear();
        rotatingCross.Emit(new EncounterWorldView { NowSec = 0f, RunState = module.RunState }, sink);
        var crossFuture = Assert.Single(sink.FutureHazards);
        Assert.Equal(HazardShape.Cross, crossFuture.Shape);
        Assert.Equal(-MathF.PI / 8f, crossFuture.FacingRad, precision: 3);

        rotatingCross.OnEventCast(in boss, new ActorCastInfo { ActionId = 50101u }, nowSec: 2.0f);
        sink.Clear();
        rotatingCross.Emit(new EncounterWorldView { NowSec = 2.1f, RunState = module.RunState }, sink);
        Assert.Empty(sink.FutureHazards);

        var rotatingRect = new RotatingAoeComponent(module, 50201u, 50202u, HazardShape.Rect, 20f, 3f, MathF.PI / 6f, 1.5f, maxRotations: 3);
        rotatingRect.OnCastStarted(in boss, new ActorCastInfo { ActionId = 50201u, LocationXZ = Vector2.Zero, HasLocation = true, RotationRad = 0f, EndSec = 1.5f }, nowSec: 0f);
        sink.Clear();
        rotatingRect.Emit(new EncounterWorldView { NowSec = 0f, RunState = module.RunState }, sink);
        Assert.Equal(2, sink.FutureHazards.Count);
        Assert.Equal(HazardShape.Rect, sink.FutureHazards[0].Shape);
        Assert.Equal(MathF.PI / 6f, sink.FutureHazards[0].FacingRad, precision: 3);
        Assert.Equal(MathF.PI / 3f, sink.FutureHazards[1].FacingRad, precision: 3);

        // 已过期时刻不误报已结束旋转步。
        sink.Clear();
        rotatingRect.Emit(new EncounterWorldView { NowSec = 20.0f, RunState = module.RunState }, sink);
        Assert.Empty(sink.Hazards);
        Assert.Empty(sink.FutureHazards);
    }

    [Fact]
    public void ChasingAoeComponent_EmitsPredictedFutureDrops_ForMovingAllyAndStationarySelf()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 18f, 18f);
        var domain = WalkableDomain.FromArena(arena);
        var cfg = SolverConfig.Default;

        var module = new TestEncounterModule(ArenaBoundsSpec.Rect(Vector2.Zero, 18f, 18f));
        var chasing = new ChasingAoeComponent(module, firstActionId: 60001u, repeatActionId: 60002u, radiusYalms: 4.0f, intervalSec: 1.5f, numHits: 4, iconId: 197u);

        var playerActor = new EncounterActor { EntityId = 1UL, PositionYalms = new Vector3(2.3f, 0f, 1.0f), IsPlayer = true };
        var allyFrame0 = new EncounterActor { EntityId = 2UL, PositionYalms = new Vector3(0f, 0f, 0f) };
        var allyFrame1 = new EncounterActor { EntityId = 2UL, PositionYalms = new Vector3(0.3f, 0f, 0f) }; // +X 方向 3 y/s 匀速拉圈

        chasing.OnEventIcon(in allyFrame0, iconId: 197u, targetEntityId: 2UL, nowSec: 0f);
        chasing.Update(new EncounterWorldView { NowSec = 0f, DeltaSec = 0.1f, Player = playerActor, Actors = [playerActor, allyFrame0], RunState = module.RunState });
        chasing.Update(new EncounterWorldView { NowSec = 0.1f, DeltaSec = 0.1f, Player = playerActor, Actors = [playerActor, allyFrame1], RunState = module.RunState });

        var sink = new RecordingMechanicSink();
        chasing.Emit(new EncounterWorldView { NowSec = 0.1f, DeltaSec = 0.1f, Player = playerActor, Actors = [playerActor, allyFrame1], RunState = module.RunState }, sink);

        var curDrop = Assert.Single(sink.Hazards);
        Assert.Equal(1.15f, curDrop.StartSec, precision: 2);
        Assert.Equal(1.50f, curDrop.EndSec, precision: 2);
        Assert.Equal(2, sink.FutureHazards.Count);
        // 预测落点沿队友 +X 速度（3 y/s）前推（前推上限 2.5s）：Step +1 ≈ (4.8, 0)，Step +2 ≈ (7.8, 0)。
        Assert.True(Vector2.Distance(new Vector2(4.8f, 0f), sink.FutureHazards[0].OriginXZ) < 0.05f,
            $"Expected predicted +1 drop near (4.8, 0), got {sink.FutureHazards[0].OriginXZ}.");
        Assert.True(Vector2.Distance(new Vector2(7.8f, 0f), sink.FutureHazards[1].OriginXZ) < 0.05f,
            $"Expected predicted +2 drop near (7.8, 0), got {sink.FutureHazards[1].OriginXZ}.");
        Assert.Equal(2.65f, sink.FutureHazards[0].StartSec, precision: 2);
        Assert.Equal(3.00f, sink.FutureHazards[0].EndSec, precision: 2);
        Assert.Equal(4.15f, sink.FutureHazards[1].StartSec, precision: 2);
        Assert.Equal(4.50f, sink.FutureHazards[1].EndSec, precision: 2);

        // 玩家在 (+2.3, +1.0)：馈入预测 FutureHazards 后，求解器避开队友 +X 路径，落点不再踩入预测的 +1 落点。
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var curPrim = curDrop.ToPrimitive();
        var f1Prim = sink.FutureHazards[0].ToPrimitive();
        var f2Prim = sink.FutureHazards[1].ToPrimitive();
        var res = solver.Solve(ws, in domain, [curPrim], HardConstraintBuffer.Empty, CombatValueField.None, SolverPlayerState.Standing(playerActor.PosXZ, 6.0f), nowSec: 0.1f, in cfg, [f1Prim, f2Prim]);
        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.Equal(0f, res.Stage1CostToGoYalms, precision: 2);
        Assert.True(f1Prim.SignedDistance(res.TargetPoint) >= cfg.SafetyMarginYalms - 0.01f,
            $"Solver should avoid predicted ally chasing +1 drop, got {res.TargetPoint}.");

        // 自身被点名时发射原地余波未来窗，并检验末跳（HitsRemaining == 1）发射 0 个 FutureHazard。
        chasing.Reset();
        chasing.OnEventIcon(in playerActor, iconId: 197u, targetEntityId: 1UL, nowSec: 0f);
        chasing.Update(new EncounterWorldView { NowSec = 0f, DeltaSec = 0.1f, Player = playerActor, Actors = [playerActor], RunState = module.RunState });
        var movedSelf = playerActor with { PositionYalms = new Vector3(2.8f, 0f, 1.2f) };
        chasing.Update(new EncounterWorldView { NowSec = 0.1f, DeltaSec = 0.1f, Player = movedSelf, Actors = [movedSelf], RunState = module.RunState });
        sink.Clear();
        chasing.Emit(new EncounterWorldView { NowSec = 0.1f, DeltaSec = 0.1f, Player = movedSelf, Actors = [movedSelf], RunState = module.RunState }, sink);
        Assert.Equal(2, sink.FutureHazards.Count);
        Assert.Equal(movedSelf.PosXZ, sink.FutureHazards[0].OriginXZ);

        // 连续结算 3 次剩余 1 跳 -> 0 FutureHazards。
        chasing.OnEventCast(in movedSelf, new ActorCastInfo { ActionId = 60001u, TargetEntityId = 1UL, LocationXZ = movedSelf.PosXZ, HasLocation = true }, nowSec: 1.5f);
        chasing.OnEventCast(in movedSelf, new ActorCastInfo { ActionId = 60002u, TargetEntityId = 1UL, LocationXZ = movedSelf.PosXZ, HasLocation = true }, nowSec: 3.0f);
        chasing.OnEventCast(in movedSelf, new ActorCastInfo { ActionId = 60002u, TargetEntityId = 1UL, LocationXZ = movedSelf.PosXZ, HasLocation = true }, nowSec: 4.5f);
        sink.Clear();
        chasing.Emit(new EncounterWorldView { NowSec = 4.6f, DeltaSec = 0.1f, Player = movedSelf, Actors = [movedSelf], RunState = module.RunState }, sink);
        Assert.Empty(sink.FutureHazards);
    }

    [Fact]
    public void SimpleAoeComponent_StaggeredDelayedQueue_EmitsFutureHazardsForSubsequentWaves()
    {
        var module = new TestEncounterModule();
        var delayed = new SimpleAoeComponent(
            module,
            actionId: 70001u,
            shape: HazardShape.Rect,
            param1: 20f,
            param2: 4f,
            defaultDurationSec: 1.0f,
            delayAfterCastSec: 2.0f,
            staggerStepSec: 1.5f);

        var caster = new EncounterActor { EntityId = 40UL, PositionYalms = Vector3.Zero };
        delayed.OnCastStarted(in caster, new ActorCastInfo { ActionId = 70001u, RotationRad = 0f, EndSec = 1.0f }, nowSec: 0f);
        delayed.OnCastStarted(in caster, new ActorCastInfo { ActionId = 70001u, RotationRad = MathF.PI * 0.5f, EndSec = 1.0f }, nowSec: 0.05f);
        delayed.OnCastStarted(in caster, new ActorCastInfo { ActionId = 70001u, RotationRad = MathF.PI, EndSec = 1.0f }, nowSec: 0.10f);
        delayed.OnCastStarted(in caster, new ActorCastInfo { ActionId = 70001u, RotationRad = -MathF.PI * 0.5f, EndSec = 1.0f }, nowSec: 0.15f);

        var sink = new RecordingMechanicSink();
        delayed.Emit(new EncounterWorldView { NowSec = 0.2f, RunState = module.RunState }, sink);

        // 主威胁向后兼容保留全部 4 条延迟队列项，未来威胁精确发射紧随的 2 波且复用同一 HazardId 便于零重复合并。
        Assert.Equal(4, sink.Hazards.Count);
        Assert.Equal(2, sink.FutureHazards.Count);
        Assert.Equal(sink.Hazards[1].Id, sink.FutureHazards[0].Id);
        Assert.Equal(sink.Hazards[2].Id, sink.FutureHazards[1].Id);
        Assert.True(sink.FutureHazards[0].StartSec > sink.Hazards[0].StartSec + 0.25f);
        Assert.True(sink.FutureHazards[1].StartSec > sink.FutureHazards[0].StartSec + 0.25f);
    }

    [Fact]
    public void AllMultiWaveComponents_EmitFutureHazardsWithZeroHeapAllocationInHotPath()
    {
        var module = new TestEncounterModule(ArenaBoundsSpec.Circle(Vector2.Zero, 20f));
        var exa = new ExaflareComponent(module, 30001u, 30002u, 5f, 5f, 1.5f, totalExplosions: 5);
        var concentric = new ConcentricAoeComponent(module, [40001u, 40002u, 40003u], [0f, 6f, 12f], [6f, 12f, 20f], intervalSec: 2.0f);
        var rotating = new RotatingAoeComponent(module, 50001u, 50002u, HazardShape.Cone, 16f, MathF.PI / 6f, MathF.PI / 4f, 1.6f, maxRotations: 5);
        var chasing = new ChasingAoeComponent(module, 60001u, 60002u, 4f, intervalSec: 1.0f, numHits: 4, iconId: 197u);
        var delayed = new SimpleAoeComponent(module, 70001u, HazardShape.Rect, 20f, 4f, defaultDurationSec: 1.0f, delayAfterCastSec: 2.0f, staggerStepSec: 1.5f);

        var boss = new EncounterActor { EntityId = 10UL, PositionYalms = Vector3.Zero };
        var player = new EncounterActor { EntityId = 1UL, PositionYalms = new Vector3(2f, 0f, 2f), IsPlayer = true };
        var ally0 = new EncounterActor { EntityId = 2UL, PositionYalms = new Vector3(0f, 0f, 0f) };
        var ally1 = new EncounterActor { EntityId = 2UL, PositionYalms = new Vector3(0.5f, 0f, 0f) };

        exa.OnCastStarted(in boss, new ActorCastInfo { ActionId = 30001u, LocationXZ = Vector2.Zero, HasLocation = true, RotationRad = MathF.PI * 0.5f, EndSec = 2.0f }, nowSec: 0f);
        concentric.OnCastStarted(in boss, new ActorCastInfo { ActionId = 40001u, LocationXZ = Vector2.Zero, HasLocation = true, EndSec = 2.0f }, nowSec: 0f);
        rotating.OnCastStarted(in boss, new ActorCastInfo { ActionId = 50001u, LocationXZ = Vector2.Zero, HasLocation = true, RotationRad = 0f, EndSec = 2.0f }, nowSec: 0f);
        chasing.OnEventIcon(in ally0, 197u, 2UL, nowSec: 0f);
        delayed.OnCastStarted(in boss, new ActorCastInfo { ActionId = 70001u, RotationRad = 0f, EndSec = 1.0f }, nowSec: 0f);
        delayed.OnCastStarted(in boss, new ActorCastInfo { ActionId = 70001u, RotationRad = 1.0f, EndSec = 1.0f }, nowSec: 0.05f);
        delayed.OnCastStarted(in boss, new ActorCastInfo { ActionId = 70001u, RotationRad = 2.0f, EndSec = 1.0f }, nowSec: 0.10f);

        EncounterActor[] actors0 = [player, ally0, boss];
        EncounterActor[] actors1 = [player, ally1, boss];
        var world0 = new EncounterWorldView { NowSec = 0.0f, DeltaSec = 0.1f, Player = player, Actors = actors0, RunState = module.RunState };
        var world1 = new EncounterWorldView { NowSec = 0.1f, DeltaSec = 0.1f, Player = player, Actors = actors1, RunState = module.RunState };

        chasing.Update(in world0);
        chasing.Update(in world1);

        var sink = new CountingMechanicSink();

        // 预热 >= 64 轮，跨过 Tiered JIT 晋升阈值。
        for (var i = 0; i < 64; i++)
        {
            exa.Update(in world1);
            chasing.Update(in world1);
            delayed.Update(in world1);
            exa.Emit(in world1, sink);
            concentric.Emit(in world1, sink);
            rotating.Emit(in world1, sink);
            chasing.Emit(in world1, sink);
            delayed.Emit(in world1, sink);
        }

        sink.ResetCounts();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 500; i++)
        {
            exa.Update(in world1);
            chasing.Update(in world1);
            delayed.Update(in world1);
            exa.Emit(in world1, sink);
            concentric.Emit(in world1, sink);
            rotating.Emit(in world1, sink);
            chasing.Emit(in world1, sink);
            delayed.Emit(in world1, sink);
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
        // 5 个组件每轮各发 2 个 FutureHazard = 每轮 10 个，500 轮共 5000 个。
        Assert.Equal(5000, sink.FutureHazardCount);
        Assert.True(sink.TrailingWaveCount == 500 && sink.HazardCount > 0 && sink.Checksum > 0f);
    }
}
