using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>分层目标（多硬约束交集 + 全职业连续输出价值场）、统一防击退仲裁与多波连续 AOE 联合优化业务行为测试。</summary>
[Collection(AllocationMeasurementCollection.Name)]
public sealed class LayeredObjectiveAndMultiWaveTests
{
    [Fact]
    public void HardConstraintBuffer_IntersectsTowerStackAndDirectionalParryExclusion()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 15f, 15f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;

        // 两个圆心互不在对方圆内的硬约束（左塔 (-2, 0) r=3，右分摊 (+2, 0) r=3），交集透镜位于 X≈0, |Z|<=2.23。
        // 同时叠加 Boss 正前方 (+Z，角 0，半角 60°) 的定向格挡扇区避让，迫使落点进入交集透镜北半部 (Z < 0)。
        var hard = HardConstraintBuffer.Empty;
        Assert.True(hard.TryAddGoal(GoalSpec.CreateSoakDisk(new Vector2(-2f, 0f), 3.0f), HardConstraintPriority.Critical, id: 1u));
        Assert.True(hard.TryAddGoal(GoalSpec.CreateSoakDisk(new Vector2(2f, 0f), 3.0f), HardConstraintPriority.High, id: 2u));
        Assert.True(hard.TryAddDirectionalParryExclusion(
            sourcePositionXZ: Vector2.Zero,
            parryArc: new ForbiddenFacingArc { CenterAngleRad = 0f, HalfAngleRad = MathF.PI / 3f, ActivateAtSec = 0f, ExpireAtSec = 10f },
            priority: HardConstraintPriority.High,
            id: 3u));

        var combat = CombatValueField.CreateMelee(Vector2.Zero, targetHitboxRadiusYalms: 2.0f, targetFacingRad: 0f);
        var player = SolverPlayerState.Standing(new Vector2(0f, 5f), 6.0f);

        var res = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, in hard, in combat, in player, nowSec: 0.5f, in cfg);

        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.Equal(3, res.TotalHardConstraintCount);
        Assert.Equal(3, res.SatisfiedHardConstraintCount);
        Assert.True(hard.IsAllSatisfiedAt(res.TargetPoint, inActiveStationAnchor: false, nowSec: 0.5f),
            $"Expected target {res.TargetPoint} to satisfy all 3 hard constraints.");
        Assert.True(Vector2.Distance(res.TargetPoint, new Vector2(-2f, 0f)) <= 3.02f);
        Assert.True(Vector2.Distance(res.TargetPoint, new Vector2(2f, 0f)) <= 3.02f);
        var angleFromBoss = MechanicsMath.FacingFromDirection(res.TargetPoint);
        Assert.True(MathF.Abs(MechanicsMath.AngleDelta(0f, angleFromBoss)) >= (MathF.PI / 3f) - 0.01f,
            $"Expected target outside ±60° +Z parry arc, got {res.TargetPoint} (angle={angleFromBoss:F3}).");
    }

    [Fact]
    public void HardConstraintBuffer_PriorityArbitrationPrefersCriticalWhenDisjoint()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 15f, 15f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();

        // 两个互不相交的圆盘约束：Critical 踩塔位于 (-6, 0)，Normal 参考锚点位于 (+6, 0)。
        // 即使玩家紧邻 Normal 锚点 (+5, 0)，优先级裁决也必须强制进入 Critical 塔内。
        var hard = HardConstraintBuffer.Empty;
        hard.TryAddGoal(GoalSpec.CreatePointAnchor(new Vector2(6f, 0f), deadbandYalms: 1.5f), HardConstraintPriority.Normal, id: 10u);
        hard.TryAddGoal(GoalSpec.CreateSoakDisk(new Vector2(-6f, 0f), 2.0f), HardConstraintPriority.Critical, id: 20u);

        Assert.Equal(HardConstraintPriority.Critical, hard[0].Priority);
        Assert.Equal(HardConstraintPriority.Normal, hard[1].Priority);

        var player = SolverPlayerState.Standing(new Vector2(5f, 0f), 6.0f);
        var res = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, in hard, CombatValueField.None, in player, nowSec: 0f, SolverConfig.Default);

        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(Vector2.Distance(res.TargetPoint, new Vector2(-6f, 0f)) <= 2.05f,
            $"Critical tower must dominate disjoint Normal anchor, got {res.TargetPoint}.");
    }

    [Fact]
    public void HardConstraintBuffer_TryComputeSafeFacingAvoidsMultipleSimultaneousGazes()
    {
        var hard = HardConstraintBuffer.Empty;
        hard.TryAddForbiddenFacing(new ForbiddenFacingArc { CenterAngleRad = 0f, HalfAngleRad = MathF.PI / 3f, ActivateAtSec = 0f, ExpireAtSec = 5f }, HardConstraintPriority.High, id: 1u);
        hard.TryAddForbiddenFacing(new ForbiddenFacingArc { CenterAngleRad = MathF.PI * 0.5f, HalfAngleRad = MathF.PI / 3f, ActivateAtSec = 0f, ExpireAtSec = 5f }, HardConstraintPriority.High, id: 2u);

        Assert.False(hard.IsFacingAllowed(0.2f, nowSec: 1.0f));
        Assert.False(hard.IsFacingAllowed(MathF.PI * 0.45f, nowSec: 1.0f));
        Assert.True(hard.TryComputeSafeFacing(desiredFacingRad: 0.1f, nowSec: 1.0f, out var safeFacing));
        Assert.True(hard.IsFacingAllowed(safeFacing, nowSec: 1.0f),
            $"Computed facing {safeFacing:F3} must lie outside both active gaze arcs.");
    }

    [Fact]
    public void ZeroDpsLoss_ExtraSafetyClearanceNeverPushesMeleeOutOfHitboxPlus3yRange()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();

        // Boss 在 (0,0)，hitbox = 2.0y，近战最大攻击环 = 2.0 + 3.0 = 5.0y。
        // 脚下钢铁圆半径 4.2y：硬边距 0.25y 下安全近战环为 [4.45y, 5.0y]；
        // 但 ExtraSafetyClearanceYalms = 1.0y 会把期望半径推到 5.45y > 5.0y。
        // 严守零 DPS 损失原则：求解器必须自动收敛额外软余量，把近战稳稳留在 hitbox + 3y 内且满足硬安全边距！
        var chariot = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 4.2f, startSec: 2.0f, endSec: 3.0f, id: 100u);
        ReadOnlySpan<HazardPrimitive> hazards = [chariot];

        var combat = CombatValueField.CreateMelee(Vector2.Zero, targetHitboxRadiusYalms: 2.0f, targetFacingRad: 0f);
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ExtraSafetyClearanceYalms = 1.0f };
        var player = SolverPlayerState.Standing(new Vector2(0f, 3.8f), 6.0f);

        var res = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, in combat, in player, nowSec: 0f, in cfg);

        var distToBoss = Vector2.Distance(res.TargetPoint, Vector2.Zero);
        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(chariot.SignedDistance(res.TargetPoint) >= cfg.SafetyMarginYalms - 0.01f,
            $"Target {res.TargetPoint} must respect hard safety margin (dist={distToBoss:F2}).");
        Assert.True(combat.IsWithinAttackRange(res.TargetPoint),
            $"Zero-DPS-loss violated: melee pushed out of 5.0y range to dist={distToBoss:F2}y by extra clearance.");
    }

    [Fact]
    public void ZeroDpsLoss_ExtraSafetyClearanceDoesNotBreakCasterCast()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();

        // 钢铁半径 4.2y，硬边距 0.25y -> 4.45y。法系站在 4.65y 读条中（已安全 0.20y）。
        // 即使配置 ExtraSafetyClearanceYalms = 1.0y，也绝不得把法系推出去打断读条。
        var aoe = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 4.2f, startSec: 2.0f, endSec: 3.0f, id: 101u);
        ReadOnlySpan<HazardPrimitive> hazards = [aoe];

        var combat = CombatValueField.CreateCaster(
            Vector2.Zero, targetHitboxRadiusYalms: 2.0f,
            isCasting: true, remainingCastSec: 1.5f, slidecastReachYalms: 2.7f);
        var cfg = SolverConfig.CasterTurret with { SafetyMarginYalms = 0.25f, ExtraSafetyClearanceYalms = 1.0f };
        var player = new SolverPlayerState
        {
            Position = new Vector2(0f, 4.65f),
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 1.5f,
            EffectiveGcdSec = 2.5f
        };

        var res = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, in combat, in player, nowSec: 0f, in cfg);

        Assert.Equal(SolveTier.L0Stay, res.Tier);
        Assert.False(res.NeedsMove);
        Assert.False(res.MustInterruptCast);

        // 即使法系在圈内 (3.8y) 需要滑步微调，额外 2.2y 软余量也不得把所需位移拉爆 2.7y 滑步预算而断条。
        var playerInside = player with { Position = new Vector2(0f, 3.8f) };
        var cfgHugeExtra = SolverConfig.CasterTurret with { SafetyMarginYalms = 0.25f, ExtraSafetyClearanceYalms = 2.2f };
        var resInside = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, in combat, in playerInside, nowSec: 0f, in cfgHugeExtra);

        Assert.NotEqual(SolveTier.Unavoidable, resInside.Tier);
        Assert.False(resInside.MustInterruptCast, "Extra safety clearance must relax rather than interrupt cast.");
        Assert.True(resInside.RequiredMoveDistanceYalms <= 2.75f,
            $"Expected slidecast-compatible move <=2.75y, got {resInside.RequiredMoveDistanceYalms:F2}y.");
    }

    [Fact]
    public void CombatValueField_TrueNorthCouplingGovernsPositionalWalkVsMinimalMove()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;

        // Boss 在原点面向 +Z (facing=0)，背面在 -Z；近战站在右侧 (+3.5, 0)，要求打背面身位。
        var noTrueNorth = CombatValueField.CreateMelee(
            Vector2.Zero, targetHitboxRadiusYalms: 2.0f, targetFacingRad: 0f,
            desiredPositional: PositionalSide.Rear, trueNorthAvailableWeight: 0f);
        var halfTrueNorth = noTrueNorth with { TrueNorthAvailableWeight = 0.5f };
        var fullTrueNorth = noTrueNorth with { TrueNorthAvailableWeight = 1.0f };

        // 真北可用权重越高，有效硬走身位权重严格单调下降。
        Assert.True(noTrueNorth.ComputeEffectivePositionalWeight() > halfTrueNorth.ComputeEffectivePositionalWeight());
        Assert.True(halfTrueNorth.ComputeEffectivePositionalWeight() > fullTrueNorth.ComputeEffectivePositionalWeight());

        var player = SolverPlayerState.Standing(new Vector2(3.5f, 0f), 6.0f);

        // 无真北时：主动绕入背面扇区且保持在近战环内。
        var resNoTn = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, HardConstraintBuffer.Empty, in noTrueNorth, in player, nowSec: 0f, in cfg);
        Assert.True(resNoTn.PlanNeedsMove, "Without True North, melee should walk into Rear sector.");
        Assert.True(noTrueNorth.IsWithinAttackRange(resNoTn.TargetPoint));
        Assert.True(noTrueNorth.IsWithinPositionalSector(resNoTn.TargetPoint),
            $"Expected target {resNoTn.TargetPoint} inside Rear sector when TrueNorthAvailableWeight=0.");

        // 有真北充能/激活时：抑制硬走身位，原地保持最小移动。
        solver.ResetHysteresis();
        var resWithTn = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, HardConstraintBuffer.Empty, in fullTrueNorth, in player, nowSec: 0f, in cfg);
        Assert.False(resWithTn.PlanNeedsMove, $"With TrueNorthAvailableWeight=1, melee should stay put instead of moving to {resWithTn.TargetPoint}.");
    }

    [Fact]
    public void CombatValueField_AvoidsDirectionalParryAndRetainsBeneficialAnchor()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();

        // 1. 无地面 AOE 但近战位于 Boss 正面定向格挡弧 (+Z ±45°) 内：必须自动绕出格挡扇区且保近战环。
        var meleeParry = CombatValueField.CreateMelee(Vector2.Zero, targetHitboxRadiusYalms: 2.0f, targetFacingRad: 0f)
            .WithDirectionalParry(Vector2.Zero, centerAngleRad: 0f, halfAngleRad: MathF.PI * 0.25f);
        var meleePlayer = SolverPlayerState.Standing(new Vector2(0f, 3.5f), 6.0f);

        var resParry = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, HardConstraintBuffer.Empty, in meleeParry, in meleePlayer, nowSec: 0f, SolverConfig.Default);
        Assert.True(resParry.PlanNeedsMove);
        Assert.True(meleeParry.IsWithinAttackRange(resParry.TargetPoint));
        Assert.False(meleeParry.IsInsideDirectionalParry(resParry.TargetPoint),
            $"Target {resParry.TargetPoint} must exit Boss directional parry arc.");

        // 2. 法系位于增益地面锚点（如黑魔纹/庇护所中心 (0,0) 半径 2.85y），西半侧被 AOE 切入时优先留驻锚点东侧。
        solver.ResetHysteresis();
        var westClip = HazardPrimitive.CreateRect(new Vector2(-6f, 0f), 0f, 15f, 5.5f, 15f, startSec: 1.5f, endSec: 2.5f, id: 105u);
        ReadOnlySpan<HazardPrimitive> hazards = [westClip];
        var zones = SpatialValueZoneSet.Empty;
        var anchorZone = SpatialValueZone.CreateCircle(
            1u,
            Vector2.Zero,
            radiusYalms: 2.85f,
            leaveCliffPenalty: 40f,
            ZonePriorityLayer.SelfAnchor,
            ZoneFlags.IsPrimarySelfAnchor | ZoneFlags.SampleBoundaryRing | ZoneFlags.IntersectActiveHazards,
            boundarySampleCount: 12);
        zones.TryAdd(in anchorZone);
        var casterAnchor = CombatValueField.CreateCaster(
            new Vector2(0f, -8f), targetHitboxRadiusYalms: 2.0f,
            isCasting: false, remainingCastSec: 0f, slidecastReachYalms: 2.7f,
            valueZones: zones);
        var casterPlayer = new SolverPlayerState
        {
            Position = new Vector2(-1.0f, 0f),
            MoveSpeedYalmsPerSec = 6.0f,
            EffectiveGcdSec = 2.5f,
            ValueZones = zones
        };

        var resAnchor = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, in casterAnchor, in casterPlayer, nowSec: 0f, SolverConfig.Default);
        Assert.NotEqual(SolveTier.Unavoidable, resAnchor.Tier);
        Assert.True(anchorZone.Contains(resAnchor.TargetPoint),
            $"Expected target {resAnchor.TargetPoint} to stay inside beneficial anchor radius 2.85y.");
    }

    [Fact]
    public void KnockbackArbitrator_PlanAWinsForMeleeAndFallsBackUnder1Point2SecWithoutObservedBuff()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var kb = KnockbackPreImage.CreateRadial(Vector2.Zero, distanceYalms: 14f, impactSec: 3.0f, canBePreventedByAntiKnockback: true);
        var meleeValue = CombatValueField.CreateMelee(Vector2.Zero, targetHitboxRadiusYalms: 2.0f, targetFacingRad: 0f);

        // 1. 距击退 3.0s，防击退就绪：Plan A 胜出（原地保近战输出 + 抑制击退逆像拉离 + 净省移动距离与 GCD）。
        var inputPlanA = new KnockbackArbitrationInput
        {
            Knockback = kb,
            PlayerPositionXZ = new Vector2(0f, 3.5f),
            PlayerMoveSpeedYps = 6.0f,
            EffectiveGcdSec = 2.5f,
            NowSec = 0f,
            HasObservedImmunityBuff = false,
            IsAntiKnockbackSkillReady = true,
            CombatValue = meleeValue
        };
        var planA = KnockbackArbitrator.Evaluate(in inputPlanA, in arena, ReadOnlySpan<HazardPrimitive>.Empty);

        Assert.Equal(KnockbackArbitrationMode.PlanA_UseAntiKnockback, planA.Mode);
        Assert.True(planA.ShouldRequestAntiKnockback);
        Assert.True(planA.SuppressKnockbackPreImage);
        Assert.False(planA.ShouldFallbackToAvoidance);
        Assert.True(planA.NetSavedMoveDistanceYalms > 8.0f, $"Expected >8y saved move, got {planA.NetSavedMoveDistanceYalms:F2}y.");
        Assert.True(planA.NetSavedGcds > 0.5f, $"Expected >0.5 saved GCDs, got {planA.NetSavedGcds:F2}.");

        // 2. 倒计时跌破 1.2s (剩余 0.9s) 且仍未观测到免疫 Buff：必须立刻回退避险保命！
        var inputFallback = inputPlanA with { NowSec = 2.1f, IsAntiKnockbackScheduled = true, HasObservedImmunityBuff = false };
        var planFallback = KnockbackArbitrator.Evaluate(in inputFallback, in arena, ReadOnlySpan<HazardPrimitive>.Empty);

        Assert.Equal(KnockbackArbitrationMode.PlanA_FallbackPrePosition, planFallback.Mode);
        Assert.False(planFallback.SuppressKnockbackPreImage);
        Assert.True(planFallback.ShouldFallbackToAvoidance);

        // 3. 倒计时 0.9s 但已真实观测到足够时长的免疫 Buff：保持 AlreadyImmuneStay，继续抑制预定位。
        var inputImmune = inputFallback with { HasObservedImmunityBuff = true, ObservedImmunityRemainingSec = 4.0f };
        var planImmune = KnockbackArbitrator.Evaluate(in inputImmune, in arena, ReadOnlySpan<HazardPrimitive>.Empty);

        Assert.Equal(KnockbackArbitrationMode.AlreadyImmuneStay, planImmune.Mode);
        Assert.True(planImmune.SuppressKnockbackPreImage);
        Assert.False(planImmune.ShouldFallbackToAvoidance);
    }

    [Fact]
    public void KnockbackArbitrator_PlanBRideWinsWhenKnockbackPushesDirectlyToBossAndNextSafeZone()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 18f, 18f);
        // 玩家位于南侧 (0, -11)，定向击退朝 +Z 推送 14y，恰好将玩家直接顺推至 (0, +3) 的 Boss 脚下及下一安全区！
        var kb = KnockbackPreImage.CreateDirectional(new Vector2(0f, 1f), distanceYalms: 14f, impactSec: 3.0f, canBePreventedByAntiKnockback: true);
        var meleeValue = CombatValueField.CreateMelee(new Vector2(0f, 3f), targetHitboxRadiusYalms: 2.0f);

        var input = new KnockbackArbitrationInput
        {
            Knockback = kb,
            PlayerPositionXZ = new Vector2(0f, -11f),
            PlayerMoveSpeedYps = 6.0f,
            EffectiveGcdSec = 2.5f,
            NowSec = 0f,
            IsAntiKnockbackSkillReady = true,
            CombatValue = meleeValue,
            HasNextSafeZoneTarget = true,
            NextSafeZoneCenterXZ = new Vector2(0f, 3f),
            NextSafeZoneRadiusYalms = 4.0f
        };

        var plan = KnockbackArbitrator.Evaluate(in input, in arena, ReadOnlySpan<HazardPrimitive>.Empty);

        Assert.Equal(KnockbackArbitrationMode.PlanB_RideKnockback, plan.Mode);
        Assert.False(plan.ShouldRequestAntiKnockback);
        Assert.False(plan.SuppressKnockbackPreImage);
        Assert.True(plan.PlanBFeasible);
        Assert.True(plan.PlanBLandsInTargetOrNextSafeZone);
        Assert.True(plan.NetSavedMoveDistanceYalms > 6.0f,
            $"Riding KB into boss/safe-zone should save >6y vs staying and walking, got {plan.NetSavedMoveDistanceYalms:F2}y.");
    }

    [Fact]
    public void MultiWaveJointSelection_DualAlternatingWavesReducesTotalMoveDistanceInSolverAndKernel()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 14f, 14f);
        var domain = WalkableDomain.FromArena(arena);
        var cfg = SolverConfig.Default;

        // 玩家在 (-3, -4)（西北象限）。
        // Stage 0：西半场刀 (X <= 0, t=2.0..2.8)；
        // Stage +1：北半场刀 (Z <= 0, t=3.6..4.6)。
        // 盲解 Stage 0 会直奔 (+0.6, -4)（东北象限），下一波再往南跑 4.6y 到 (+0.6, +0.6)，总行程 ~8.2y；
        // 联合 2-step Cost-to-Go 直接斜插东南交集 (+0.6, +0.6)，一次走位约 5.8y，总距离显著下降且 Stage +1 无需二次位移！
        var stage0West = HazardPrimitive.CreateRect(new Vector2(-7f, 0f), 0f, 14f, 7f, 14f, startSec: 2.0f, endSec: 2.8f, id: 201u);
        var stage1North = HazardPrimitive.CreateRect(new Vector2(0f, -7f), 0f, 7f, 14f, 7f, startSec: 3.6f, endSec: 4.6f, id: 202u);

        var startPos = new Vector2(-3f, -4f);
        var player = SolverPlayerState.Standing(startPos, 6.0f);
        ReadOnlySpan<HazardPrimitive> activeHazards = [stage0West];
        ReadOnlySpan<HazardPrimitive> futureHazards = [stage1North];

        var solverBlind = new HybridAvoidanceSolver();
        var wsBlind = new SolverWorkspace();
        var blindRes = solverBlind.Solve(wsBlind, in domain, activeHazards, HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty);
        var blindStage1Escape = stage1North.SignedDistance(blindRes.TargetPoint) >= cfg.SafetyMarginYalms
            ? 0f
            : MathF.Max(0f, (cfg.SafetyMarginYalms - stage1North.SignedDistance(blindRes.TargetPoint)) + 0.35f);
        var blindTotalDist = Vector2.Distance(startPos, blindRes.TargetPoint) + blindStage1Escape;

        var solverJoint = new HybridAvoidanceSolver();
        var wsJoint = new SolverWorkspace();
        var jointRes = solverJoint.Solve(wsJoint, in domain, activeHazards, HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec: 0f, in cfg, futureHazards);
        var jointStage1Escape = stage1North.SignedDistance(jointRes.TargetPoint) >= cfg.SafetyMarginYalms
            ? 0f
            : MathF.Max(0f, (cfg.SafetyMarginYalms - stage1North.SignedDistance(jointRes.TargetPoint)) + 0.35f);
        var jointTotalDist = Vector2.Distance(startPos, jointRes.TargetPoint) + jointStage1Escape;

        Assert.True(jointRes.TargetPoint.X > 0f && jointRes.TargetPoint.Y > 0f,
            $"Expected joint Stage 0 target in East-South safe intersection (X>0, Z>0), got {jointRes.TargetPoint}.");
        Assert.Equal(0f, jointRes.Stage1CostToGoYalms, precision: 2);
        Assert.True(jointTotalDist < blindTotalDist - 1.0f,
            $"Expected joint 2-wave travel ({jointTotalDist:F2}y) strictly shorter than blind ({blindTotalDist:F2}y).");

        // 验证 TacticalPipelineKernel 同样把 FutureHazards 反作用于 Stage 0 选点。
        var kernel = new TacticalPipelineKernel();
        var input = new TacticalInputSlot();
        var plan = new CommittedTrajectoryPlan();
        var cancel = new SolveCancellationToken();
        input.ArenaSummary = new TacticalArenaSummary { Arena = arena };
        input.SolverConfig = cfg;
        input.NowSec = 0f;
        input.SelfPositionXZ = startPos;
        input.ExtrapolatedSelfXZ = startPos;
        input.MoveSpeedYalmsPerSec = 6.0f;
        input.Hazards[0] = stage0West;
        input.HazardCount = 1;
        input.FutureHazards[0] = stage1North;
        input.FutureHazardCount = 1;

        kernel.Solve(input, plan, ref cancel);

        Assert.True(plan.IsValid);
        Assert.True(plan.TargetPointXZ.X > 0f && plan.TargetPointXZ.Y > 0f,
            $"Kernel Stage 0 target should land directly in Stage 0 ∩ Stage +1 intersection, got {plan.TargetPointXZ}.");
        Assert.Equal(0f, plan.Stage1CostToGoYalms, precision: 2);
    }

    [Fact]
    public void StaggeredAoe_AftermathBeatsBlindL0DetourAndKeepsMeleeUptime()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 16f, 16f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;

        // Boss 在原点，hitbox=2y，近战最大攻击环=5.0y；玩家在 (-1.0, 2.5)（近战环内）。
        // 错峰威胁 A（东半场 X >= 0）：t=0.0..1.2s（1.2s < 2.2s 后即将结算腾出近战安全区）；
        // 错峰威胁 B（宽西半场 -11 <= X <= 0）：t=2.8..4.2s（2.8s 才命中玩家）。
        // 若盲目走 L0 直线立刻逃生，必须往西绕行 >10y 彻底断近战；
        // 火中取栗（Aftermath）等待 1.28s 待东半场结算后跨步 1.6y 进入 (+0.6, 2.5)，零断近战且极短移动！
        var eastExpiring = HazardPrimitive.CreateRect(new Vector2(8f, 0f), 0f, 16f, 8f, 16f, startSec: 0.0f, endSec: 1.2f, id: 301u);
        var westLater = HazardPrimitive.CreateRect(new Vector2(-5.5f, 0f), 0f, 16f, 5.5f, 16f, startSec: 2.8f, endSec: 4.2f, id: 302u);
        ReadOnlySpan<HazardPrimitive> hazards = [eastExpiring, westLater];

        var combat = CombatValueField.CreateMelee(Vector2.Zero, targetHitboxRadiusYalms: 2.0f, targetFacingRad: 0f);
        var player = SolverPlayerState.Standing(new Vector2(-1.0f, 2.5f), 6.0f);

        var res = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, in combat, in player, nowSec: 0f, in cfg);

        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(res.UsedAftermathCandidate, "Expected solver to select Aftermath wait-then-step-in solution.");
        Assert.True(res.HasSippWait, "Aftermath solution must carry a wait phase until the expiring hazard resolves.");
        Assert.True(res.WaitDurationSec >= 1.2f, $"Wait duration {res.WaitDurationSec:F2}s must wait past expiring hazard end 1.2s.");
        Assert.True(res.TargetPoint.X > 0f, $"Expected target stepped into freshly vacated East zone (X>0), got {res.TargetPoint}.");
        Assert.True(combat.IsWithinAttackRange(res.TargetPoint),
            $"Aftermath target {res.TargetPoint} should remain inside 5.0y melee range.");
        Assert.True(res.RequiredMoveDistanceYalms < 3.5f,
            $"Aftermath move distance ({res.RequiredMoveDistanceYalms:F2}y) should massively beat >10y blind L0 detour.");

        // 安全性边界：若后续威胁提前至 t=1.6s（扣除 0.45s 快照缓冲后 1.15s < 1.2s），等待必吃招，必须拒绝火中取栗并立刻避险。
        solver.ResetHysteresis();
        var westTooEarly = HazardPrimitive.CreateRect(new Vector2(-3.0f, 0f), 0f, 16f, 3.0f, 16f, startSec: 1.6f, endSec: 3.0f, id: 303u);
        ReadOnlySpan<HazardPrimitive> tightHazards = [eastExpiring, westTooEarly];
        var resTight = solver.Solve(ws, in domain, tightHazards, HardConstraintBuffer.Empty, in combat, in player, nowSec: 0f, in cfg);

        Assert.False(resTight.UsedAftermathCandidate, "Must reject Aftermath when waiting would miss snapshot cushion.");
        Assert.True(resTight.TargetPoint.X < -6.0f, $"Expected immediate West escape when Aftermath is unsafe, got {resTight.TargetPoint}.");
    }

    [Fact]
    public void UnifiedBidding_L1SippBeatsDamagedL0DetourAroundPuddleIntoMeleeRange()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 15f, 15f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { CoarseResolutionYalms = 1.5f };

        // Boss 位于 (+6, 0)，hitbox=2y，近战攻击环半径 5.0y（X >= +1）。
        // 玩家位于 (-4, 0)；一道宽毒池/墙位于 (0, 0) 半径 3.5y 阻挡直线通向 Boss，同时西侧 (-4, 0) 有一条 t=3.5s 才生效的危险区。
        // L0 直线能直接往西逃到 (-10, 0)（完全脱离近战环！），但不能直线穿过 (0, 0) 毒池；
        // 取消 L0 盲目短路后，L1 SIPP 绕过 (0, 0) 毒池进入 Boss 近战环并在统一代价竞价中胜出！
        var middlePuddle = HazardPrimitive.CreateCircle(new Vector2(0f, 0f), radiusYalms: 3.5f, startSec: 0f, endSec: 8f, id: 401u);
        var westThreat = HazardPrimitive.CreateRect(new Vector2(-6f, 0f), 0f, 15f, 2.5f, 15f, startSec: 3.5f, endSec: 5.0f, id: 402u);
        ReadOnlySpan<HazardPrimitive> hazards = [middlePuddle, westThreat];

        var combat = CombatValueField.CreateMelee(new Vector2(6f, 0f), targetHitboxRadiusYalms: 2.0f, targetFacingRad: 0f);
        var player = SolverPlayerState.Standing(new Vector2(-4f, 0f), 6.0f);

        var res = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, in combat, in player, nowSec: 0f, in cfg);

        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.Equal(SolveTier.L2AnalyticRefined, res.Tier);
        Assert.True(combat.IsWithinAttackRange(res.TargetPoint),
            $"L1 SIPP bidding should route around middle puddle into Boss melee range, got {res.TargetPoint} (dist={Vector2.Distance(res.TargetPoint, new Vector2(6f, 0f)):F2}y).");
    }

    [Fact]
    public void HotPath_LayeredObjectiveMultiWaveAndKnockbackArbitratorAllocateZeroBytes()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 16f, 16f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var kernel = new TacticalPipelineKernel();
        var input = new TacticalInputSlot();
        var plan = new CommittedTrajectoryPlan();
        var cancel = new SolveCancellationToken();
        var cfg = SolverConfig.Default with { ExtraSafetyClearanceYalms = 1.0f };

        var hard = HardConstraintBuffer.Empty;
        hard.TryAddGoal(GoalSpec.CreateSoakDisk(new Vector2(1.5f, 2.0f), 3.0f), HardConstraintPriority.High, id: 1u);
        hard.TryAddDirectionalParryExclusion(Vector2.Zero, new ForbiddenFacingArc { CenterAngleRad = MathF.PI, HalfAngleRad = 0.6f, ActivateAtSec = 0f, ExpireAtSec = 10f }, HardConstraintPriority.High, id: 2u);

        var combat = CombatValueField.CreateMelee(Vector2.Zero, targetHitboxRadiusYalms: 2.0f, targetFacingRad: 0f,
            desiredPositional: PositionalSide.Rear, trueNorthAvailableWeight: 0.25f);

        var h0 = HazardPrimitive.CreateRect(new Vector2(8f, 0f), 0f, 16f, 8f, 16f, startSec: 0f, endSec: 1.2f, id: 501u);
        var h1 = HazardPrimitive.CreateRect(new Vector2(-5.5f, 0f), 0f, 16f, 5.5f, 16f, startSec: 2.8f, endSec: 4.2f, id: 502u);
        var f0 = HazardPrimitive.CreateRect(new Vector2(0f, -8f), 0f, 8f, 16f, 8f, startSec: 4.8f, endSec: 6.0f, id: 503u);
        ReadOnlySpan<HazardPrimitive> activeHazards = [h0, h1];
        ReadOnlySpan<HazardPrimitive> futureHazards = [f0];

        var kbInput = new KnockbackArbitrationInput
        {
            Knockback = KnockbackPreImage.CreateRadial(Vector2.Zero, 14f, 3.0f),
            PlayerPositionXZ = new Vector2(-1f, 2.5f),
            PlayerMoveSpeedYps = 6.0f,
            EffectiveGcdSec = 2.5f,
            NowSec = 0f,
            IsAntiKnockbackSkillReady = true,
            CombatValue = combat
        };
        var player = SolverPlayerState.Standing(new Vector2(-1f, 2.5f), 6.0f);

        input.ArenaSummary = new TacticalArenaSummary { Arena = arena };
        input.SolverConfig = cfg;
        input.HardConstraints = hard;
        input.CombatValue = combat;
        input.SelfPositionXZ = player.Position;
        input.ExtrapolatedSelfXZ = player.Position;
        input.MoveSpeedYalmsPerSec = 6.0f;
        input.Hazards[0] = h0;
        input.Hazards[1] = h1;
        input.HazardCount = 2;
        input.FutureHazards[0] = f0;
        input.FutureHazardCount = 1;

        // 预热 JIT 与所有静态初始化路径（>=64 轮跨过 Tiered JIT 晋升阈值）。
        for (var i = 0; i < 64; i++)
        {
            _ = solver.Solve(ws, in domain, activeHazards, in hard, in combat, in player, nowSec: 0f, in cfg, futureHazards);
            _ = KnockbackArbitrator.Evaluate(in kbInput, in arena, activeHazards);
            kernel.Solve(input, plan, ref cancel);
            _ = input.ComputePreemptionEdgeHash();
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 200; i++)
        {
            var r = solver.Solve(ws, in domain, activeHazards, in hard, in combat, in player, nowSec: 0f, in cfg, futureHazards);
            var kb = KnockbackArbitrator.Evaluate(in kbInput, in arena, activeHazards);
            kernel.Solve(input, plan, ref cancel);
            var hash = input.ComputePreemptionEdgeHash();
            if (r.Tier == SolveTier.None || kb.Mode == KnockbackArbitrationMode.None || hash == 0UL)
                throw new InvalidOperationException("Unexpected empty hot-path output.");
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
    }

    [Fact]
    public void MultiWaveJointSelection_ChariotThenDynamoWithHalfRoomEliminatesBacktracking()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 18f);
        var domain = WalkableDomain.FromArena(arena);
        var cfg = SolverConfig.Default;

        // 钢铁月环 + 半场交替：
        // Stage 0：脚下钢铁圆 r=7.0 (t=2.0..2.8)；
        // Stage +1：月环内径 5.5 外径 18.0 + 西半场刀 (X <= 0) (t=3.8..4.8)。
        // 玩家在 (-1.5, 2.0)（偏西）：盲解 Stage 0 会往西北贴近 (-4.5, 6.0) 躲钢铁，下一波却撞进西半场刀被迫绕远；
        // 联合前瞻直接偏向东侧钢铁边缘（X > 0 且紧贴 r <= 9.0），大幅缩短下一波进月环东侧安全区的距离！
        var stage0Chariot = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 7.0f, startSec: 2.0f, endSec: 2.8f, id: 601u);
        var stage1Dynamo = HazardPrimitive.CreateDonut(Vector2.Zero, innerRadiusYalms: 5.5f, outerRadiusYalms: 18.0f, startSec: 3.8f, endSec: 4.8f, id: 602u);
        var stage1West = HazardPrimitive.CreateRect(new Vector2(-9f, 0f), 0f, 18f, 9f, 18f, startSec: 3.8f, endSec: 4.8f, id: 603u);

        var startPos = new Vector2(-1.5f, 2.0f);
        var player = SolverPlayerState.Standing(startPos, 6.0f);
        var melee = CombatValueField.CreateMelee(Vector2.Zero, targetHitboxRadiusYalms: 2.0f);
        ReadOnlySpan<HazardPrimitive> active = [stage0Chariot];
        ReadOnlySpan<HazardPrimitive> future = [stage1Dynamo, stage1West];

        var solverBlind = new HybridAvoidanceSolver();
        var wsBlind = new SolverWorkspace();
        var blindRes = solverBlind.Solve(wsBlind, in domain, active, HardConstraintBuffer.Empty, in melee, in player, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty);

        var solverJoint = new HybridAvoidanceSolver();
        var wsJoint = new SolverWorkspace();
        var jointRes = solverJoint.Solve(wsJoint, in domain, active, HardConstraintBuffer.Empty, in melee, in player, nowSec: 0f, in cfg, future);

        // 东侧月环安全区最近锚点位于 (+0.6, 4.9)（r=4.94 <= 5.25 且 X=+0.6 >= +0.25）。
        var stage1SafeTarget = new Vector2(0.6f, 4.9f);
        var blindTotalDist = Vector2.Distance(startPos, blindRes.TargetPoint) + Vector2.Distance(blindRes.TargetPoint, stage1SafeTarget);
        var jointTotalDist = Vector2.Distance(startPos, jointRes.TargetPoint) + Vector2.Distance(jointRes.TargetPoint, stage1SafeTarget);

        Assert.NotEqual(SolveTier.Unavoidable, jointRes.Tier);
        Assert.True(stage0Chariot.SignedDistance(jointRes.TargetPoint) >= cfg.SafetyMarginYalms - 0.01f);
        Assert.True(jointRes.TargetPoint.X > blindRes.TargetPoint.X + 2.5f,
            $"Joint Chariot->Dynamo+West should pull Stage 0 strongly East compared to blind ({blindRes.TargetPoint} -> {jointRes.TargetPoint}).");
        Assert.True(jointRes.TargetPoint.Length() <= 8.5f,
            $"Stage 0 should hug Chariot outer rim to minimize Stage +1 Dynamo re-entry, got radius={jointRes.TargetPoint.Length():F2}y.");
        Assert.True(jointTotalDist < blindTotalDist - 1.5f,
            $"Expected joint 2-wave travel ({jointTotalDist:F2}y) significantly shorter than blind ({blindTotalDist:F2}y).");
    }

    [Fact]
    public void KnockbackArbitrator_HandlesUnblockableAndCooldownUnavailableDeterministically()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var melee = CombatValueField.CreateMelee(Vector2.Zero, targetHitboxRadiusYalms: 2.0f);

        // 1. 不可免疫强制击退：即使技能就绪且观测到免疫 Buff，也必须走强制预定位（不可抑制 KnockbackPreImage）。
        var unblockableKb = KnockbackPreImage.CreateRadial(Vector2.Zero, distanceYalms: 15f, impactSec: 4.0f, canBePreventedByAntiKnockback: false);
        var unblockableInput = new KnockbackArbitrationInput
        {
            Knockback = unblockableKb,
            PlayerPositionXZ = new Vector2(0f, 3.5f),
            PlayerMoveSpeedYps = 6.0f,
            EffectiveGcdSec = 2.5f,
            NowSec = 0f,
            HasObservedImmunityBuff = true,
            ObservedImmunityRemainingSec = 6.0f,
            IsAntiKnockbackSkillReady = true,
            CombatValue = melee
        };
        var unblockablePlan = KnockbackArbitrator.Evaluate(in unblockableInput, in arena, ReadOnlySpan<HazardPrimitive>.Empty);
        Assert.Equal(KnockbackImmunityState.Unblockable, unblockablePlan.ImmunityState);
        Assert.Equal(KnockbackArbitrationMode.PlanB_PrePositionMandatory, unblockablePlan.Mode);
        Assert.False(unblockablePlan.SuppressKnockbackPreImage);
        Assert.True(unblockablePlan.ShouldFallbackToAvoidance);

        // 2. 可免疫击退但防击退技能在冷却中且未排程：必须走强制预定位。
        var onCdKb = KnockbackPreImage.CreateRadial(Vector2.Zero, distanceYalms: 14f, impactSec: 4.0f, canBePreventedByAntiKnockback: true);
        var onCdInput = unblockableInput with
        {
            Knockback = onCdKb,
            HasObservedImmunityBuff = false,
            ObservedImmunityRemainingSec = 0f,
            IsAntiKnockbackSkillReady = false,
            IsAntiKnockbackScheduled = false
        };
        var onCdPlan = KnockbackArbitrator.Evaluate(in onCdInput, in arena, ReadOnlySpan<HazardPrimitive>.Empty);
        Assert.Equal(KnockbackArbitrationMode.PlanB_PrePositionMandatory, onCdPlan.Mode);
        Assert.False(onCdPlan.ShouldRequestAntiKnockback);
        Assert.False(onCdPlan.SuppressKnockbackPreImage);
        Assert.True(onCdPlan.ShouldFallbackToAvoidance);
    }

    [Fact]
    public void HardConstraintBuffer_FullBufferEvictsLowestPriorityAndKeepsSortedOrder()
    {
        var hard = HardConstraintBuffer.Empty;
        Assert.True(hard.TryAddGoal(GoalSpec.CreatePointAnchor(new Vector2(1f, 0f)), HardConstraintPriority.Low, id: 1u));
        Assert.True(hard.TryAddGoal(GoalSpec.CreatePointAnchor(new Vector2(2f, 0f)), HardConstraintPriority.Normal, id: 2u));
        Assert.True(hard.TryAddGoal(GoalSpec.CreatePointAnchor(new Vector2(3f, 0f)), HardConstraintPriority.High, id: 3u));
        Assert.True(hard.TryAddGoal(GoalSpec.CreatePointAnchor(new Vector2(4f, 0f)), HardConstraintPriority.Normal, id: 4u));
        Assert.Equal(HardConstraintBuffer.MaxConstraints, hard.Count);

        // 满槽时新增 Critical 应淘汰 Low（id=1）并排到槽位 0。
        Assert.True(hard.TryAddGoal(GoalSpec.CreateSoakDisk(new Vector2(5f, 0f), 2.0f), HardConstraintPriority.Critical, id: 5u));
        Assert.Equal(HardConstraintBuffer.MaxConstraints, hard.Count);
        Assert.Equal(5u, hard[0].Id);
        Assert.Equal(HardConstraintPriority.Critical, hard[0].Priority);
        Assert.Equal(HardConstraintPriority.High, hard[1].Priority);
        Assert.Equal(HardConstraintPriority.Normal, hard[2].Priority);
        Assert.Equal(HardConstraintPriority.Normal, hard[3].Priority);

        // 满槽时试图插入更低优先级 Low 必须被拒绝。
        Assert.False(hard.TryAddGoal(GoalSpec.CreatePointAnchor(new Vector2(9f, 0f)), HardConstraintPriority.Low, id: 6u));
    }

    [Fact]
    public void SafePlayerWithDistantHazard_DoesNotPingPongAcrossHorizonBoundary()
    {
        var arena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 21f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;

        // 复现 DSW2 环形 AOE：玩家已安全立于内圈 (r=2.0y)，目标 Boss 在 14.5y 外，Donut 会在 3.6s 后判定。
        var pos = new Vector2(100f, 100f);
        var donut = HazardPrimitive.CreateDonut(new Vector2(100f, 100f), innerRadiusYalms: 2.0f, outerRadiusYalms: 35.0f, startSec: 3.6f, endSec: 5.0f, id: 9001u);
        ReadOnlySpan<HazardPrimitive> hazards = [donut];
        var meleeValue = CombatValueField.CreateMelee(new Vector2(89f, 111f), targetHitboxRadiusYalms: 3.0f);

        var hasPrevDir = false;
        var prevDir = Vector2.Zero;
        var reversals = 0;

        for (var tick = 0; tick < 20; tick++)
        {
            var nowSec = tick * 0.05f;
            var player = SolverPlayerState.Standing(pos, 6.0f);
            var res = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, in meleeValue, in player, nowSec, in cfg);

            if (res.HasSippWait)
            {
                Assert.True(donut.SignedDistance(res.WaitPoint) >= cfg.SafetyMarginYalms - 0.02f,
                    $"tick={tick}: wait point {res.WaitPoint} entered Donut (sdf={donut.SignedDistance(res.WaitPoint):F3})");
                var arriveTargetSec = nowSec + res.WaitDurationSec + (Vector2.Distance(res.WaitPoint, res.TargetPoint) / 6.0f);
                Assert.True(arriveTargetSec >= donut.EndSec - 0.05f,
                    $"tick={tick}: post-wait target {res.TargetPoint} arrives at {arriveTargetSec:F2}s before Donut ends at {donut.EndSec:F2}s");
            }
            else
            {
                Assert.True(donut.SignedDistance(res.TargetPoint) >= cfg.SafetyMarginYalms - 0.02f,
                    $"tick={tick}: target {res.TargetPoint} entered Donut (sdf={donut.SignedDistance(res.TargetPoint):F3})");
            }
            Assert.True(donut.SignedDistance(pos) >= 0f,
                $"tick={tick}: player {pos} stepped into Donut (sdf={donut.SignedDistance(pos):F3})");

            if (res.NeedsMove)
            {
                var toWp = res.NextWaypoint - pos;
                var d = toWp.Length();
                if (d > 0.02f)
                {
                    var dir = toWp / d;
                    if (hasPrevDir && Vector2.Dot(dir, prevDir) < -0.5f)
                        reversals++;
                    prevDir = dir;
                    hasPrevDir = true;
                    pos += dir * MathF.Min(d, 6.0f * 0.05f);
                }
            }
        }

        Assert.Equal(0, reversals);
    }

    [Fact]
    public void NonTurretMeleeCasting_HoldsMoveWhenSlackAllows_BreaksImmediatelyWhenEmergency()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { TurretModeEnabled = false };

        var player = new SolverPlayerState
        {
            Position = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 1.1f,
            SlidecastWindowActive = false,
            EffectiveGcdSec = 2.5f
        };
        var meleeCv = CombatValueField.CreateMelee(Vector2.Zero, targetHitboxRadiusYalms: 2.0f) with
        {
            IsCasting = true,
            RemainingCastSec = 1.1f,
            SlidecastReachYalms = 2.7f,
            CastInterruptPenalty = CombatValueField.DefaultCastInterruptPenalty
        };

        // 1. 宽裕时间充足（AoE 6.0s 后判定，移动约 1s，剩余读条 wait ~0.65s）：暂缓非应急移动，保住读条。
        var distantAoe = HazardPrimitive.CreateCircle(Vector2.Zero, 5.0f, startSec: 6.0f, endSec: 7.0f, id: 9101u);
        ReadOnlySpan<HazardPrimitive> laxHazards = [distantAoe];
        var resLax = solver.Solve(ws, in domain, laxHazards, HardConstraintBuffer.Empty, in meleeCv, in player, nowSec: 0f, in cfg);
        Assert.True(resLax.PlanNeedsMove);
        Assert.False(resLax.NeedsMove);
        Assert.False(resLax.MustInterruptCast);
        Assert.Equal(CasterMovementRegime.TurretHold, resLax.Regime);

        // 2. 可逃生紧急威胁（AoE 1.6s 后判定，可逃生但无法读完再走）：立刻打断读条并移动逃生。
        solver.ResetHysteresis();
        var urgentAoe = HazardPrimitive.CreateCircle(Vector2.Zero, 5.0f, startSec: 1.6f, endSec: 2.6f, id: 9102u);
        ReadOnlySpan<HazardPrimitive> urgentHazards = [urgentAoe];
        var resUrgent = solver.Solve(ws, in domain, urgentHazards, HardConstraintBuffer.Empty, in meleeCv, in player, nowSec: 0f, in cfg);
        Assert.True(resUrgent.NeedsMove);
        Assert.True(resUrgent.MustInterruptCast);
        Assert.Equal(CasterMovementRegime.EmergencyBreak, resUrgent.Regime);

        // 3. 贴脸不可避开型紧急威胁（AoE 0.6s 后判定）：立刻强断移动。
        solver.ResetHysteresis();
        var imminentAoe = HazardPrimitive.CreateCircle(Vector2.Zero, 5.0f, startSec: 0.6f, endSec: 1.6f, id: 9103u);
        ReadOnlySpan<HazardPrimitive> imminentHazards = [imminentAoe];
        var resImminent = solver.Solve(ws, in domain, imminentHazards, HardConstraintBuffer.Empty, in meleeCv, in player, nowSec: 0f, in cfg);
        Assert.True(resImminent.NeedsMove);
        Assert.Equal(CasterMovementRegime.EmergencyBreak, resImminent.Regime);
    }

    [Fact]
    public void ArenaBounds_IsCompletelyCoveredByCircle_CoversCircleAndRect()
    {
        var circleArena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f);
        Assert.True(circleArena.IsCompletelyCoveredByCircle(new Vector2(100f, 100f), 25f));
        Assert.True(circleArena.IsCompletelyCoveredByCircle(new Vector2(100f, 100f), 40f));
        Assert.False(circleArena.IsCompletelyCoveredByCircle(new Vector2(100f, 100f), 15f));
        Assert.False(circleArena.IsCompletelyCoveredByCircle(new Vector2(110f, 100f), 20f));

        var rectArena = ArenaBounds.CreateRect(Vector2.Zero, halfWidthYalms: 10f, halfLengthYalms: 10f);
        // 内缩后角距约 sqrt(9.5^2 + 9.5^2) = 13.44y
        Assert.True(rectArena.IsCompletelyCoveredByCircle(Vector2.Zero, 14f));
        Assert.False(rectArena.IsCompletelyCoveredByCircle(Vector2.Zero, 12f));

        Assert.False(ArenaBounds.CreateUnbounded().IsCompletelyCoveredByCircle(Vector2.Zero, 100f));
    }

    [Fact]
    public void LegacyGoalSpecMeleeRing_SafePlayerInsideDonut_DoesNotStepIntoDonutAcrossHorizon()
    {
        var arena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 21f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;

        var player = SolverPlayerState.Standing(new Vector2(100f, 100f), 6.0f);
        var donut = HazardPrimitive.CreateDonut(new Vector2(100f, 100f), innerRadiusYalms: 2.0f, outerRadiusYalms: 35.0f, startSec: 3.6f, endSec: 5.0f, id: 9201u);
        ReadOnlySpan<HazardPrimitive> hazards = [donut];
        var meleeRingGoal = GoalSpec.CreateMeleeTargetRing(new Vector2(89f, 111f), minRangeYalms: 1.5f, maxRangeYalms: 6.0f, uptimeWeight: 3.0f);

        var res = solver.Solve(ws, in domain, hazards, in meleeRingGoal, in player, nowSec: 0f, in cfg);
        var checkPt = res.HasSippWait ? res.WaitPoint : res.TargetPoint;
        Assert.True(donut.SignedDistance(checkPt) >= cfg.SafetyMarginYalms - 0.02f,
            $"Legacy reflex path stepped into Donut: tier={res.Tier}, checkPt={checkPt}, sdf={donut.SignedDistance(checkPt):F3}");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void KnockbackArbitrator_CasterAtCloseRangeInCircleArena_ChoosesPlanAOnWeaveAndCastFrames(bool isCasting)
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var kb = KnockbackPreImage.CreateRadial(Vector2.Zero, distanceYalms: 12f, impactSec: 3.0f, canBePreventedByAntiKnockback: true);
        var casterValue = CombatValueField.CreateCaster(
            Vector2.Zero,
            targetHitboxRadiusYalms: 3.0f,
            isCasting: isCasting,
            remainingCastSec: isCasting ? 1.5f : 0f,
            slidecastReachYalms: 2.7f);

        var input = new KnockbackArbitrationInput
        {
            Knockback = kb,
            PlayerPositionXZ = new Vector2(0f, 6.19f),
            PlayerMoveSpeedYps = 6.0f,
            EffectiveGcdSec = 2.5f,
            NowSec = 0f,
            IsAntiKnockbackSkillReady = true,
            IsCasting = isCasting,
            RemainingCastSec = isCasting ? 1.5f : 0f,
            CombatValue = casterValue
        };

        var plan = KnockbackArbitrator.Evaluate(in input, in arena, ReadOnlySpan<HazardPrimitive>.Empty);

        Assert.Equal(KnockbackArbitrationMode.PlanA_UseAntiKnockback, plan.Mode);
        Assert.True(plan.ShouldRequestAntiKnockback);
        Assert.True(plan.SuppressKnockbackPreImage);
        Assert.False(plan.PlanBLandsInTargetOrNextSafeZone);
    }

    [Fact]
    public void KnockbackArbitrator_RangedAtCloseRangeInCircleArena_ChoosesPlanA()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var kb = KnockbackPreImage.CreateRadial(Vector2.Zero, distanceYalms: 12f, impactSec: 3.0f, canBePreventedByAntiKnockback: true);
        var rangedValue = CombatValueField.CreateRanged(Vector2.Zero, targetHitboxRadiusYalms: 3.0f);

        var input = new KnockbackArbitrationInput
        {
            Knockback = kb,
            PlayerPositionXZ = new Vector2(0f, 6.19f),
            PlayerMoveSpeedYps = 6.0f,
            EffectiveGcdSec = 2.5f,
            NowSec = 0f,
            IsAntiKnockbackSkillReady = true,
            CombatValue = rangedValue
        };

        var plan = KnockbackArbitrator.Evaluate(in input, in arena, ReadOnlySpan<HazardPrimitive>.Empty);

        Assert.Equal(KnockbackArbitrationMode.PlanA_UseAntiKnockback, plan.Mode);
        Assert.True(plan.ShouldRequestAntiKnockback);
        Assert.True(plan.SuppressKnockbackPreImage);
        Assert.False(plan.PlanBLandsInTargetOrNextSafeZone);
    }

    [Fact]
    public void KnockbackArbitrator_CasterOutsideNextSafeZone_RidesDirectionalKnockbackIntoNextSafeZone()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 18f, 18f);
        var kb = KnockbackPreImage.CreateDirectional(new Vector2(0f, 1f), distanceYalms: 12f, impactSec: 3.0f, canBePreventedByAntiKnockback: true);
        var casterValue = CombatValueField.CreateCaster(
            new Vector2(0f, 2f),
            targetHitboxRadiusYalms: 2.0f,
            isCasting: false,
            remainingCastSec: 0f,
            slidecastReachYalms: 2.7f);

        var input = new KnockbackArbitrationInput
        {
            Knockback = kb,
            PlayerPositionXZ = new Vector2(0f, -10f),
            PlayerMoveSpeedYps = 6.0f,
            EffectiveGcdSec = 2.5f,
            NowSec = 0f,
            IsAntiKnockbackSkillReady = true,
            CombatValue = casterValue,
            HasNextSafeZoneTarget = true,
            NextSafeZoneCenterXZ = new Vector2(0f, 2f),
            NextSafeZoneRadiusYalms = 3.0f
        };

        var plan = KnockbackArbitrator.Evaluate(in input, in arena, ReadOnlySpan<HazardPrimitive>.Empty);

        Assert.Equal(KnockbackArbitrationMode.PlanB_RideKnockback, plan.Mode);
        Assert.True(plan.PlanBLandsInTargetOrNextSafeZone);
        Assert.False(plan.ShouldRequestAntiKnockback);
        Assert.False(plan.SuppressKnockbackPreImage);
    }
}
