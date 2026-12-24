using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 3D 场景引导求解器与轨迹前瞻核心单测：覆盖绕毒池（含动态危险）、身处毒池逃生、折线宽裕度、
/// 7 级紧迫度、读条预告保真、SIPP 中间等待与多段链式前瞻（最多 2 未来阶段）、战士死斗 409、
/// 4 态防击退免疫与击退落点安全判定。
/// </summary>
public sealed class MechanicsSceneGuideSolverTests
{
    private static readonly WalkableDomain CircleArena20 =
        WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));

    private static readonly WalkableDomain RectArena14 =
        WalkableDomain.FromArena(ArenaBounds.CreateRect(Vector2.Zero, 14f, 14f));

    [Fact]
    public void PuddleDetourNeverCutsStraightThroughPoisonEvenWhenDynamicHazardIsActive()
    {
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.25f };

        // 静态中央毒池挡在玩家 (-8, 0) 与目标 (+8, 0) 之间，同时远处存在一条旋转/移动动态危险。
        var puddle = HazardPrimitive.CreateCircle(Vector2.Zero, 4.5f, startSec: 0f, endSec: 30f, id: 1u);
        var farRotating = HazardPrimitive.CreateCone(
            origin: new Vector2(0f, 13f),
            facingRadians: 0f,
            radiusYalms: 3.5f,
            halfAngleRadians: 0.4f,
            startSec: 0f,
            endSec: 8f,
            id: 2u,
            isMovingOrRotating: true,
            angularVelocityRadPerSec: 0.5f,
            motionRefSec: 0f);
        ReadOnlySpan<HazardPrimitive> hazards = [puddle, farRotating];

        var goal = GoalSpec.CreatePointAnchor(new Vector2(8f, 0f), deadbandYalms: 0.5f, anchorWeight: 8f);
        var player = SolverPlayerState.Standing(new Vector2(-8f, 0f), 6.0f);

        var res = solver.Solve(ws, in RectArena14, hazards, in goal, in player, nowSec: 0f, in cfg);

        Assert.Equal(SolveTier.L2AnalyticRefined, res.Tier);
        Assert.True(res.NeedsMove);
        Assert.True(res.WaypointCount >= 2, $"Expected multi-waypoint puddle detour, got {res.WaypointCount}");

        // 逐段抽样校验整条精修折线绝不穿过中央毒池。
        var prev = player.Position;
        var wps = ws.RefinedWaypoints;
        for (var i = 0; i < wps.Length; i++)
        {
            var cur = wps[i];
            for (var s = 0; s <= 20; s++)
            {
                var sample = Vector2.Lerp(prev, cur, s / 20f);
                var sdf = puddle.SignedDistance(sample) - cfg.SafetyMarginYalms;
                Assert.True(sdf >= -0.02f, $"Detour segment {i} cut into poison puddle at {sample}, sdf={sdf:F3}");
            }
            prev = cur;
        }
    }

    [Fact]
    public void StartingInsideActivePuddleExitsMonotonicallyWithoutEnteringSecondPuddle()
    {
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.25f };

        // 玩家在 t=5s 时正踩在已经生效的持续毒池内，右侧另有第二个毒池封路。
        var occupiedPuddle = HazardPrimitive.CreateCircle(Vector2.Zero, 4.5f, startSec: 0f, endSec: 30f, id: 10u);
        var blockingPuddle = HazardPrimitive.CreateCircle(new Vector2(7.5f, 0f), 3.5f, startSec: 0f, endSec: 30f, id: 11u);
        ReadOnlySpan<HazardPrimitive> hazards = [occupiedPuddle, blockingPuddle];

        var player = SolverPlayerState.Standing(new Vector2(1.5f, 0f), 6.0f);
        var res = solver.Solve(ws, in CircleArena20, hazards, GoalSpec.None(), in player, nowSec: 5.0f, in cfg);

        Assert.True(res.NeedsMove);
        Assert.True(ws.WaypointCount >= 1);
        Assert.True(occupiedPuddle.SignedDistance(res.TargetPoint) >= cfg.SafetyMarginYalms - 0.02f);
        Assert.True(blockingPuddle.SignedDistance(res.TargetPoint) >= cfg.SafetyMarginYalms - 0.02f);
        // 活跃毒池已命中当前站位，有效死线应为 nowSec（而非旧的 startSec=0 或 endSec=30），宽裕秒数为负且紧迫度为 Unavoidable。
        Assert.Equal(5.0f, res.EarliestThreatSec, 1e-3f);
        Assert.True(res.SlackToDeadlineSec < 0f);
        Assert.Equal(GuideUrgencyTier.Unavoidable, res.UrgencyTier);

        // 校验整条逃生路径：对已踩中活跃毒池单调改善，且全程绝不踏入第二个毒池。
        var prevPt = player.Position;
        var prevOccSdf = occupiedPuddle.SignedDistance(prevPt) - cfg.SafetyMarginYalms;
        var escWps = ws.RefinedWaypoints;
        for (var i = 0; i < escWps.Length; i++)
        {
            var cur = escWps[i];
            for (var s = 1; s <= 20; s++)
            {
                var sample = Vector2.Lerp(prevPt, cur, s / 20f);
                var occSdf = occupiedPuddle.SignedDistance(sample) - cfg.SafetyMarginYalms;
                if (prevOccSdf < 0f)
                    Assert.True(occSdf >= prevOccSdf - 0.05f, $"Escape regressed deeper into occupied puddle: {prevOccSdf:F3} -> {occSdf:F3}");
                prevOccSdf = occSdf;

                var blockSdf = blockingPuddle.SignedDistance(sample) - cfg.SafetyMarginYalms;
                Assert.True(blockSdf >= -0.02f, $"Escape path entered second puddle at {sample}, sdf={blockSdf:F3}");
            }
            prevPt = cur;
        }
    }

    [Fact]
    public void PolylinePathLengthDrivesTravelTimeAndSlackRatherThanChordDistance()
    {
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.25f, SnapshotCushionSec = 0.45f };

        // 毒池挡路迫使绕行；强目标带 4.0s 截止死线。
        var puddle = HazardPrimitive.CreateCircle(Vector2.Zero, 4.5f, startSec: 0f, endSec: 30f, id: 20u);
        ReadOnlySpan<HazardPrimitive> hazards = [puddle];
        var goal = GoalSpec.CreatePointAnchor(new Vector2(8f, 0f), deadbandYalms: 0.5f, anchorWeight: 8f) with
        {
            DeadlineSec = 4.0f
        };
        var player = SolverPlayerState.Standing(new Vector2(-8f, 0f), 6.0f);

        var res = solver.Solve(ws, in RectArena14, hazards, in goal, in player, nowSec: 0f, in cfg);

        var chord = Vector2.Distance(player.Position, res.TargetPoint);
        Assert.Equal(SolveTier.L2AnalyticRefined, res.Tier);
        Assert.True(res.PathLengthYalms > chord + 0.8f, $"Expected polyline ({res.PathLengthYalms:F2}) > chord ({chord:F2})");
        var expectedTravel = MathF.Max(0f, res.PathLengthYalms - cfg.ArrivalDeadbandYalms) / 6.0f;
        Assert.Equal(expectedTravel, res.EstimatedTravelSec, 1e-3f);

        var expectedSlack = 4.0f - 0f - expectedTravel - cfg.SnapshotCushionSec;
        Assert.Equal(expectedSlack, res.SlackToDeadlineSec, 1e-2f);
    }

    [Fact]
    public void SafeTargetHysteresisPreventsSymmetricLeftRightFlippingAroundCircularPuddle()
    {
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.25f };

        var puddle = HazardPrimitive.CreateCircle(Vector2.Zero, 4.5f, startSec: 0f, endSec: 30f, id: 30u);
        ReadOnlySpan<HazardPrimitive> hazards = [puddle];
        var goal = GoalSpec.CreatePointAnchor(new Vector2(8f, 0f), deadbandYalms: 0.5f, anchorWeight: 8f);

        // 第 1 帧偏北 0.1y，第 2 帧微偏移至偏南 0.1y：轻度迟滞 (-0.35y) 应保持同一绕行侧或相同安全落点侧不抖动。
        var p1 = SolverPlayerState.Standing(new Vector2(-8f, 0.10f), 6.0f);
        var r1 = solver.Solve(ws, in RectArena14, hazards, in goal, in p1, nowSec: 1.0f, in cfg);
        Assert.True(r1.NeedsMove);
        var side1 = MathF.Sign(ws.RefinedWaypoints[0].Y);

        var p2 = SolverPlayerState.Standing(new Vector2(-8f, -0.05f), 6.0f);
        var r2 = solver.Solve(ws, in RectArena14, hazards, in goal, in p2, nowSec: 1.1f, in cfg);
        Assert.True(r2.NeedsMove);
        var side2 = MathF.Sign(ws.RefinedWaypoints[0].Y);

        Assert.Equal(side1, side2);
    }

    [Fact]
    public void GuideUrgencyTierMapsAllSevenStatesCleanlyFromSlackAndSprint()
    {
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.25f, SnapshotCushionSec = 0.45f };
        var budget = LatencyBudgetModel.Default;

        // 1. None（原地安全）
        var solver = new HybridAvoidanceSolver();
        var safePlayer = SolverPlayerState.Standing(new Vector2(12f, 0f), 6.0f);
        var rNone = solver.Solve(ws, in CircleArena20, ReadOnlySpan<HazardPrimitive>.Empty, GoalSpec.None(), in safePlayer, 0f, in cfg);
        Assert.Equal(GuideUrgencyTier.None, rNone.UrgencyTier);
        Assert.Equal(0f, rNone.Urgency01, 1e-4f);

        // 2. PreviewHold（读条炮台在 TurretHold 等待期，PlanNeedsMove=true 但 NeedsMove=false）
        solver = new HybridAvoidanceSolver();
        var casterCfg = SolverConfig.CasterTurret;
        ReadOnlySpan<HazardPrimitive> casterAoe = [HazardPrimitive.CreateCircle(Vector2.Zero, 6.5f, startSec: 5.0f, endSec: 6.0f, id: 1u)];
        var castingPlayer = new SolverPlayerState
        {
            Position = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 2.0f,
            SlidecastWindowActive = false,
            EffectiveGcdSec = 2.5f
        };
        var rPreview = solver.Solve(ws, in CircleArena20, casterAoe, GoalSpec.None(), in castingPlayer, 0f, in casterCfg);
        Assert.True(rPreview.PlanNeedsMove);
        Assert.False(rPreview.NeedsMove);
        Assert.Equal(GuideUrgencyTier.PreviewHold, rPreview.UrgencyTier);

        // 以下场景使用距离 ~6.0y 的圆心 AoE（travel ~0.96s, cushion 0.45s => 步行需 ~1.41s, 疾跑需 ~0.74s + 0.45s = 1.19s）。
        var centerPlayer = SolverPlayerState.Standing(Vector2.Zero, 6.0f);

        // 3. Comfortable（deadline=4.0s => slack ~2.59s > 1.5s）
        solver = new HybridAvoidanceSolver();
        ReadOnlySpan<HazardPrimitive> aoeComf = [HazardPrimitive.CreateCircle(Vector2.Zero, 5.5f, startSec: 4.0f, endSec: 5.0f, id: 2u)];
        var rComf = solver.Solve(ws, in CircleArena20, aoeComf, GoalSpec.None(), in centerPlayer, 0f, in cfg, null, default, 0, 0, float.PositiveInfinity, in budget);
        Assert.Equal(GuideUrgencyTier.Comfortable, rComf.UrgencyTier);
        Assert.True(rComf.Urgency01 <= 0.25f);

        // 4. Tightening（deadline=2.3s => slack ~0.89s in (0.35, 1.5]）
        solver = new HybridAvoidanceSolver();
        ReadOnlySpan<HazardPrimitive> aoeTight = [HazardPrimitive.CreateCircle(Vector2.Zero, 5.5f, startSec: 2.3f, endSec: 3.3f, id: 3u)];
        var rTight = solver.Solve(ws, in CircleArena20, aoeTight, GoalSpec.None(), in centerPlayer, 0f, in cfg, null, default, 0, 0, float.PositiveInfinity, in budget);
        Assert.Equal(GuideUrgencyTier.Tightening, rTight.UrgencyTier);
        Assert.InRange(rTight.Urgency01, 0.25f, 0.85f);

        // 5. Critical（deadline=1.65s => slack ~0.24s in [0, 0.35]）
        solver = new HybridAvoidanceSolver();
        ReadOnlySpan<HazardPrimitive> aoeCrit = [HazardPrimitive.CreateCircle(Vector2.Zero, 5.5f, startSec: 1.65f, endSec: 2.65f, id: 4u)];
        var rCrit = solver.Solve(ws, in CircleArena20, aoeCrit, GoalSpec.None(), in centerPlayer, 0f, in cfg, null, default, 0, 0, float.PositiveInfinity, in budget);
        Assert.Equal(GuideUrgencyTier.Critical, rCrit.UrgencyTier);
        Assert.True(rCrit.Urgency01 >= 0.80f);

        // 6. SprintRequired（r=8.0y，步行约 1.85s、疾跑约 1.48s，deadline=1.65s 落入疾跑救回区间）
        solver = new HybridAvoidanceSolver();
        ReadOnlySpan<HazardPrimitive> aoeSprint = [HazardPrimitive.CreateCircle(Vector2.Zero, 8.0f, startSec: 1.65f, endSec: 2.65f, id: 5u)];
        var rSprint = solver.Solve(ws, in CircleArena20, aoeSprint, GoalSpec.None(), in centerPlayer, 0f, in cfg, null, default, 0, 0, float.PositiveInfinity, in budget);
        Assert.True(rSprint.WantSprint, $"Expected WantSprint=true, pathLen={rSprint.PathLengthYalms:F2}, slack={rSprint.SlackToDeadlineSec:F2}");
        Assert.Equal(GuideUrgencyTier.SprintRequired, rSprint.UrgencyTier);
        Assert.Equal(1f, rSprint.Urgency01, 1e-4f);

        // 7. Unavoidable（deadline=0.80s => 疾跑也无法救回）
        solver = new HybridAvoidanceSolver();
        ReadOnlySpan<HazardPrimitive> aoeUnav = [HazardPrimitive.CreateCircle(Vector2.Zero, 5.5f, startSec: 0.80f, endSec: 1.80f, id: 6u)];
        var rUnav = solver.Solve(ws, in CircleArena20, aoeUnav, GoalSpec.None(), in centerPlayer, 0f, in cfg, null, default, 0, 0, float.PositiveInfinity, in budget);
        Assert.Equal(GuideUrgencyTier.Unavoidable, rUnav.UrgencyTier);
        Assert.Equal(1f, rUnav.Urgency01, 1e-4f);
    }

    [Fact]
    public void CasterPreviewPreservesTrajectorySegmentsForOverlayWithoutMovingDuringCast()
    {
        var kernel = new TacticalPipelineKernel();
        var input = new TacticalInputSlot();
        var plan = new CommittedTrajectoryPlan();
        var cancelSource = new SolveCancellationSource();
        var token = cancelSource.CreateToken(cancelSource.CurrentGeneration);

        input.ArenaSummary = new TacticalArenaSummary { Arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f) };
        input.SolverConfig = SolverConfig.CasterTurret;
        input.NowSec = 0f;
        input.SelfPositionXZ = Vector2.Zero;
        input.ExtrapolatedSelfXZ = Vector2.Zero;
        input.MoveSpeedYalmsPerSec = 6.0f;
        input.IsCasting = true;
        input.RemainingCastSec = 2.0f;
        input.SlidecastWindowActive = false;
        input.EffectiveGcdSec = 2.5f;
        input.Hazards[0] = HazardPrimitive.CreateCircle(Vector2.Zero, 6.5f, startSec: 5.0f, endSec: 6.0f, id: 100u);
        input.HazardCount = 1;

        kernel.Solve(input, plan, ref token);

        Assert.True(plan.IsValid);
        Assert.True(plan.PlanNeedsMove);
        Assert.False(plan.NeedsMove);
        Assert.Equal(GuideUrgencyTier.PreviewHold, plan.UrgencyTier);
        Assert.True(plan.SegmentCount >= 1);
        Assert.True((plan.Segments[0].Flags & TrajectorySegmentFlags.IsPreviewOnly) != 0);
        Assert.True(Vector2.Distance(plan.Segments[0].EndXZ, Vector2.Zero) > 5.0f);

        // 采样器不得把 IsPreviewOnly 预告段当成当前移动指令驱动角色断条。
        Assert.True(plan.EvaluateAt(0.25f, out var sample));
        Assert.Equal(TrajectoryMoveMode.Stop, sample.MoveMode);
        Assert.Equal(Vector2.Zero, sample.PositionXZ);
    }

    [Fact]
    public void ChainedLookaheadPlansUpToTwoFutureStagesAndNeverPollutesPreemptionHash()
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

        // 4 波交替左右半场 AoE（Wave0 在活跃缓冲，Wave1/2/3 在未来前瞻缓冲，波间留 ~0.9s 穿越窗）：
        // Stage 0 躲左侧 (t=0.8..1.2) -> 到右侧；
        // Stage +1 躲右侧 (t=2.1..2.5) -> 回左侧；
        // Stage +2 躲左侧 (t=3.4..3.8) -> 到右侧；
        // Wave 3 (t=4.5..4.9) 必须被“最多 2 个未来阶段”上限截断。
        var leftHalf0 = HazardPrimitive.CreateRect(new Vector2(-6f, 0f), 0f, 12f, 6f, 12f, startSec: 0.8f, endSec: 1.2f, id: 1u);
        var rightHalf1 = HazardPrimitive.CreateRect(new Vector2(6f, 0f), 0f, 12f, 6f, 12f, startSec: 2.1f, endSec: 2.5f, id: 2u);
        var leftHalf2 = HazardPrimitive.CreateRect(new Vector2(-6f, 0f), 0f, 12f, 6f, 12f, startSec: 3.4f, endSec: 3.8f, id: 3u);
        var rightHalf3 = HazardPrimitive.CreateRect(new Vector2(6f, 0f), 0f, 12f, 6f, 12f, startSec: 4.5f, endSec: 4.9f, id: 4u);

        input.Hazards[0] = leftHalf0;
        input.HazardCount = 1;
        var hashBeforeFuture = input.ComputePreemptionEdgeHash();

        input.FutureHazards[0] = rightHalf1;
        input.FutureHazards[1] = leftHalf2;
        input.FutureHazards[2] = rightHalf3;
        input.FutureHazardCount = 3;
        var hashAfterFuture = input.ComputePreemptionEdgeHash();

        // 仅修改 FutureHazards 绝不能改变 P0 抢占边沿哈希。
        Assert.Equal(hashBeforeFuture, hashAfterFuture);

        kernel.Solve(input, plan, ref token);

        Assert.True(plan.IsValid);
        var stage0Count = plan.GetStage0SegmentCount();
        Assert.True(stage0Count >= 1);
        Assert.True(plan.SegmentCount > stage0Count, "Expected future lookahead segments appended after Stage 0.");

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
    public void DeclarativeEngineCollectDeferredSequenceHazardsExposesQueuedWavesSortedWithoutPollutingEmit()
    {
        var doc = new DutyMechanicsDocument
        {
            DutyKey = "test_seq_duty",
            DefaultArena = new ArenaBoundsDto { Shape = ArenaShape.Circle, CenterX = 0f, CenterZ = 0f, HalfWidthOrRadius = 20f },
            Stages =
            [
                new MechanicStageDef
                {
                    StageId = "P1",
                    Rules =
                    [
                        new MechanicRuleDef
                        {
                            RuleId = "seq_1",
                            Trigger = new MechanicTriggerDef { Kind = MechanicTriggerKind.CastStarted, Id = 5001u },
                            Action = MechanicActionKind.Hazard,
                            Shape = MechanicShapeKind.Cone,
                            OriginSource = MechanicOriginSource.FixedPoint,
                            FixedOrigin = new Vec2Dto { X = 0f, Z = 0f },
                            Param1 = 20f,
                            Param2 = 1.0f,
                            DurationSec = 0.5f,
                            DelayAfterTriggerSec = 4.0f,
                            SequenceStepDeltaSec = 0.5f,
                            SequenceGroup = "combo_sweep"
                        },
                        new MechanicRuleDef
                        {
                            RuleId = "seq_2",
                            Trigger = new MechanicTriggerDef { Kind = MechanicTriggerKind.CastStarted, Id = 5002u },
                            Action = MechanicActionKind.Hazard,
                            Shape = MechanicShapeKind.Cone,
                            OriginSource = MechanicOriginSource.FixedPoint,
                            FixedOrigin = new Vec2Dto { X = 0f, Z = 0f },
                            Param1 = 20f,
                            Param2 = 1.0f,
                            DurationSec = 0.5f,
                            DelayAfterTriggerSec = 6.0f,
                            SequenceStepDeltaSec = 0.5f,
                            SequenceGroup = "combo_sweep"
                        },
                        new MechanicRuleDef
                        {
                            RuleId = "seq_3",
                            Trigger = new MechanicTriggerDef { Kind = MechanicTriggerKind.CastStarted, Id = 5003u },
                            Action = MechanicActionKind.Hazard,
                            Shape = MechanicShapeKind.Cone,
                            OriginSource = MechanicOriginSource.FixedPoint,
                            FixedOrigin = new Vec2Dto { X = 0f, Z = 0f },
                            Param1 = 20f,
                            Param2 = 1.0f,
                            DurationSec = 0.5f,
                            DelayAfterTriggerSec = 8.0f,
                            SequenceStepDeltaSec = 0.5f,
                            SequenceGroup = "combo_sweep"
                        }
                    ]
                }
            ]
        };

        var engine = new DeclarativeEncounterEngine(doc);
        var world = new EncounterWorldView { NowSec = 0f, Player = new EncounterActor { EntityId = 99UL } };
        var frame = new CombatFrame
        {
            Events = new CombatEventBatch(
                WindowStartMs: 0L,
                WindowEndMs: 100L,
                Loss: new EventLoss(EventLossKind.Complete, null),
                Events: new CombatEvent[]
                {
                    new(Kind: CombatEventKind.CastStarted, ActorObjectId: 1UL, ActionId: 5001u, ObservedAtMs: 0L, SourceOrdinal: 1, SourceSequence: 1),
                    new(Kind: CombatEventKind.CastStarted, ActorObjectId: 1UL, ActionId: 5002u, ObservedAtMs: 10L, SourceOrdinal: 1, SourceSequence: 2),
                    new(Kind: CombatEventKind.CastStarted, ActorObjectId: 1UL, ActionId: 5003u, ObservedAtMs: 20L, SourceOrdinal: 1, SourceSequence: 3)
                })
        };

        engine.ProcessFrame(in frame, in world);

        var sink = new EncounterMechanicSink();
        sink.BeginFrame(0f);
        engine.Emit(in world, sink);
        Assert.Equal(1, sink.Hazards.Length);

        Span<HazardPrimitive> deferred = stackalloc HazardPrimitive[8];
        var count = engine.CollectDeferredSequenceHazards(nowSec: 0d, lookaheadSec: 10d, deferred);
        Assert.Equal(2, count);
        Assert.True(deferred[0].StartSec <= deferred[1].StartSec);
    }

    [Fact]
    public void Holmgang409AndFourStateKnockbackImmunityClassificationAreExact()
    {
        Assert.True(KnockbackPreImage.IsAntiKnockbackImmunityStatus(KnockbackPreImage.HolmgangStatusId));
        Assert.True(KnockbackPreImage.IsAntiKnockbackImmunityStatus(409u));
        Assert.True(KnockbackPreImage.IsAntiKnockbackImmunityStatus(KnockbackPreImage.ArmsLengthStatusId));
        Assert.True(KnockbackPreImage.IsAntiKnockbackImmunityStatus(KnockbackPreImage.SurecastStatusId));

        // 1. NotImmune
        Assert.Equal(
            KnockbackImmunityState.NotImmune,
            KnockbackPreImage.EvaluateImmunityState(immuneCanNegate: true, hasImmunityBuff: false, immunityRemainingSec: 0f, kbRemainingSec: 3.0f));

        // 2. ImmuneCovered (buff 3.5s >= kb 3.0s + 0.30s buffer)
        Assert.Equal(
            KnockbackImmunityState.ImmuneCovered,
            KnockbackPreImage.EvaluateImmunityState(immuneCanNegate: true, hasImmunityBuff: true, immunityRemainingSec: 3.5f, kbRemainingSec: 3.0f));

        // 3. ImmunityExpiringBeforeImpact (buff 3.1s < kb 3.0s + 0.30s buffer)
        Assert.Equal(
            KnockbackImmunityState.ImmunityExpiringBeforeImpact,
            KnockbackPreImage.EvaluateImmunityState(immuneCanNegate: true, hasImmunityBuff: true, immunityRemainingSec: 3.1f, kbRemainingSec: 3.0f));

        // 4. Unblockable (ignores immunity even with long buff)
        Assert.Equal(
            KnockbackImmunityState.Unblockable,
            KnockbackPreImage.EvaluateImmunityState(immuneCanNegate: false, hasImmunityBuff: true, immunityRemainingSec: 10.0f, kbRemainingSec: 2.0f));

        // Knockback 组件即使玩家持有死斗 409 也必须继续发射 KinematicsSpec 供 UI 区分 4 态免疫。
        var module = new TestKbEncounterModule();
        var kbComp = new Knockback(module, actionId: 9100u, distanceYalms: 15f, isRadial: true, ignoreImmunity: false);
        var caster = new EncounterActor { EntityId = 10UL, PositionYalms = Vector3.Zero };
        var cast = new ActorCastInfo { ActionId = 9100u, LocationXZ = Vector2.Zero, EndSec = 4.0f };
        kbComp.OnCastStarted(in caster, in cast, nowSec: 1.0f);

        var statuses = new[]
        {
            new EncounterStatus { StatusId = 409u, TargetEntityId = 99UL, RemainingSec = 8.0f }
        };
        var worldWithHolmgang = new EncounterWorldView
        {
            NowSec = 1.5f,
            Player = new EncounterActor { EntityId = 99UL },
            Statuses = statuses,
            RunState = module.RunState
        };
        Assert.True(worldWithHolmgang.HasKnockbackImmunity(99UL, 2.5f));

        var sink = new EncounterMechanicSink();
        sink.BeginFrame(1.5f);
        kbComp.Emit(in worldWithHolmgang, sink);
        Assert.Equal(1, sink.Knockbacks.Length);
    }

    [Fact]
    public void EvaluateLandingSafetyHandlesSafeOobLandsInHazardPullClampAndAmbiguousOrigin()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var kbSpec = new KinematicsSpec
        {
            Kind = KinematicsKind.Knockback,
            OriginXZ = Vector2.Zero,
            DistanceYalms = 12f,
            IsRadial = true,
            StartSec = 0f,
            EndSec = 3.0f,
            ImmuneCanNegate = true
        };

        // 1. Safe：从 (4, 0) 径向推 12y -> 落点 (16, 0)，在 r=19.5 内且无危险。
        var sSafe = KnockbackPreImage.EvaluateLandingSafety(
            in kbSpec, new Vector2(4f, 0f), in arena, ReadOnlySpan<HazardPrimitive>.Empty, nowSec: 0d,
            out var predSafe, out var clampSafe);
        Assert.Equal(KnockbackLandingSafety.Safe, sSafe);
        Assert.Equal(new Vector2(16f, 0f), predSafe);
        Assert.Equal(predSafe, clampSafe);

        // 2. OutOfBounds：从 (10, 0) 径向推 12y -> 落点 (22, 0) 出界，clamped 被钳回场地内。
        var sOob = KnockbackPreImage.EvaluateLandingSafety(
            in kbSpec, new Vector2(10f, 0f), in arena, ReadOnlySpan<HazardPrimitive>.Empty, nowSec: 0d,
            out var predOob, out var clampOob);
        Assert.Equal(KnockbackLandingSafety.OutOfBounds, sOob);
        Assert.Equal(new Vector2(22f, 0f), predOob);
        Assert.True(arena.ContainsPlayer(clampOob));

        // 3. LandsInHazard：落点 (16, 0) 在场地内但落入并发毒池。
        ReadOnlySpan<HazardPrimitive> landingPuddle =
        [
            HazardPrimitive.CreateCircle(new Vector2(16f, 0f), 4.0f, startSec: 0f, endSec: 10f, id: 77u)
        ];
        var sHaz = KnockbackPreImage.EvaluateLandingSafety(
            in kbSpec, new Vector2(4f, 0f), in arena, landingPuddle, nowSec: 0d,
            out _, out _);
        Assert.Equal(KnockbackLandingSafety.LandsInHazard, sHaz);

        // 4. Radial Pull（负距离吸引）钳位在原点不穿出。
        var pullSpec = kbSpec with { DistanceYalms = -50f };
        var sPull = KnockbackPreImage.EvaluateLandingSafety(
            in pullSpec, new Vector2(8f, 0f), in arena, ReadOnlySpan<HazardPrimitive>.Empty, nowSec: 0d,
            out var predPull, out _);
        Assert.Equal(KnockbackLandingSafety.Safe, sPull);
        Assert.Equal(Vector2.Zero, predPull);

        // 5. AmbiguousOrigin（站在径向推开原点 < 0.15y）。
        var sAmb = KnockbackPreImage.EvaluateLandingSafety(
            in kbSpec, new Vector2(0.05f, 0.05f), in arena, ReadOnlySpan<HazardPrimitive>.Empty, nowSec: 0d,
            out _, out _);
        Assert.Equal(KnockbackLandingSafety.AmbiguousOrigin, sAmb);
    }

    [Fact]
    public void SolverAvoidsKnockbackPreImageThatLandsInsideConcurrentHazard()
    {
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f };

        var kb = KnockbackPreImage.CreateRadial(Vector2.Zero, distanceYalms: 12f, impactSec: 3.5f);
        var kbHazard = kb.ToHazardPrimitive(in arena, id: 500u);
        var eastPuddle = HazardPrimitive.CreateCircle(new Vector2(16f, 0f), 5.0f, startSec: 0f, endSec: 10f, id: 501u);
        ReadOnlySpan<HazardPrimitive> hazards = [kbHazard, eastPuddle];

        // 玩家在 (4, 0) 原地击退会落到 (16, 0)（场地内，但正中东侧毒池）。
        var player = SolverPlayerState.Standing(new Vector2(4f, 0f), 6.0f);
        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec: 0f, in cfg);

        Assert.NotEqual(SolveTier.L0Stay, res.Tier);
        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(res.NeedsMove);

        var finalLanding = kb.ComputeLandingPoint(res.TargetPoint);
        Assert.True(arena.ContainsPlayer(finalLanding), $"Final KB landing {finalLanding} left arena.");
        Assert.True(
            eastPuddle.SignedDistance(finalLanding) >= cfg.SafetyMarginYalms - 0.05f,
            $"Final KB landing {finalLanding} still landed inside east puddle (sdf={eastPuddle.SignedDistance(finalLanding):F2}).");
    }

    [Fact]
    public void KernelPreservesSippIntermediateWaitAndNextStageSlotLookahead()
    {
        var kernel = new TacticalPipelineKernel();
        var input = new TacticalInputSlot();
        var plan = new CommittedTrajectoryPlan();
        var cancelSource = new SolveCancellationSource();
        var token = cancelSource.CreateToken(cancelSource.CurrentGeneration);

        var arena = ArenaBounds.CreateRect(Vector2.Zero, 10f, 10f);
        input.ArenaSummary = new TacticalArenaSummary { Arena = arena };
        input.SolverConfig = SolverConfig.Default;
        input.NowSec = 0f;
        input.SelfPositionXZ = new Vector2(-6f, 0f);
        input.ExtrapolatedSelfXZ = new Vector2(-6f, 0f);
        input.MoveSpeedYalmsPerSec = 6.0f;

        // Stage 0 躲左侧 AoE 到右侧，且 3.0s 后存在次阶段槽位锚点 (0, 7)。
        input.Hazards[0] = HazardPrimitive.CreateRect(new Vector2(-5f, 0f), 0f, 10f, 5f, 10f, startSec: 1.5f, endSec: 2.2f, id: 600u);
        input.HazardCount = 1;
        input.NextStageSlotAnchors[0] = new Vector2(0f, 7f);
        input.NextStageSlotDeadlines[0] = 3.5f;
        input.NextStageSlotCount = 1;

        kernel.Solve(input, plan, ref token);

        Assert.True(plan.IsValid);
        var stage0Count = plan.GetStage0SegmentCount();
        Assert.True(plan.SegmentCount > stage0Count, "Expected NextStageSlotAnchors to produce Stage +1 lookahead.");

        var foundSlotStage = false;
        for (var i = stage0Count; i < plan.SegmentCount; i++)
        {
            if (plan.Segments[i].StageIndex == 1
                && (plan.Segments[i].Flags & TrajectorySegmentFlags.IsFutureLookahead) != 0
                && Vector2.Distance(plan.Segments[i].EndXZ, new Vector2(0f, 7f)) <= 1.2f)
            {
                foundSlotStage = true;
                break;
            }
        }
        Assert.True(foundSlotStage, "Expected Stage +1 lookahead to target NextStageSlotAnchors[0].");
    }

    private sealed class TestKbEncounterModule : EncounterModule
    {
        public TestKbEncounterModule() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 20f)) { }

        protected override EncounterStateMachine BuildStateMachine()
        {
            var builder = new EncounterStateMachineBuilder();
            builder.Phase("P1", b => b.Timeout(1u, 999f, "p1_idle"));
            return builder.Build();
        }
    }
}
