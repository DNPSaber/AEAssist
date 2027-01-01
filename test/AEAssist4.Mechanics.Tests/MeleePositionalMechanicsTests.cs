using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// 近战 ±135° 贴缝身位、8° 安全内缩、±10° 左右拐角迟滞、真北层数解耦、Slot[1] 预站位、
/// 零分配身位可行性评估器与 P0 抢占边沿哈希量化回归测试。
/// </summary>
[Collection(AllocationMeasurementCollection.Name)]
public sealed class MeleePositionalMechanicsTests
{
    [Fact]
    public void CornerHuggingMicroStepTargets143RearAnd127FlankInsteadOf180And90()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;

        // Boss 在原点面向 +Z (facing=0)，目标圈 4.0y，玩家站在左翼侧身位拐角 (+125.5°, r=5.0y)。
        var startFlank = MechanicsMath.DirectionFromFacing(125.5f * (MathF.PI / 180f)) * 5.0f;
        var player = SolverPlayerState.Standing(startFlank, 6.0f);
        var wantRear = CombatValueField.CreateMelee(
            Vector2.Zero, targetHitboxRadiusYalms: 4.0f, targetFacingRad: 0f,
            desiredPositional: PositionalSide.Rear, preferredCornerSign: -1);

        var rearRes = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, HardConstraintBuffer.Empty, in wantRear, in player, nowSec: 0f, in cfg);

        Assert.True(rearRes.NeedsMove);
        Assert.True(wantRear.IsWithinAttackRange(rearRes.TargetPoint));
        Assert.True(wantRear.IsWithinPositionalSector(rearRes.TargetPoint));
        var rearRelDeg = MathF.Abs(MechanicsMath.AngleDelta(0f, MechanicsMath.FacingFromDirection(rearRes.TargetPoint))) * (180f / MathF.PI);
        Assert.True(rearRelDeg is >= 143f and <= 152f, $"Rear corner should hug ~143°..152° instead of 180°, got {rearRelDeg:F1}°.");
        Assert.True(Vector2.Distance(startFlank, rearRes.TargetPoint) < 2.2f,
            $"Cross-seam micro-step from Flank corner to Rear corner should be <2.2y, got {Vector2.Distance(startFlank, rearRes.TargetPoint):F2}y.");

        // 下一手从背面拐角 (+144.7°) 切回侧面：应就近微步落至左翼 ~125°..127° 而非绕到 90°。
        solver.ResetHysteresis();
        var rearPlayer = SolverPlayerState.Standing(rearRes.TargetPoint, 6.0f);
        var wantFlank = CombatValueField.CreateMelee(
            Vector2.Zero, targetHitboxRadiusYalms: 4.0f, targetFacingRad: 0f,
            desiredPositional: PositionalSide.Flank, preferredCornerSign: -1);

        var flankRes = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, HardConstraintBuffer.Empty, in wantFlank, in rearPlayer, nowSec: 2.5f, in cfg);

        Assert.True(flankRes.NeedsMove);
        Assert.True(wantFlank.IsWithinPositionalSector(flankRes.TargetPoint));
        var flankRelDeg = MathF.Abs(MechanicsMath.AngleDelta(0f, MechanicsMath.FacingFromDirection(flankRes.TargetPoint))) * (180f / MathF.PI);
        Assert.True(flankRelDeg is >= 118f and <= 127.5f, $"Flank corner should hug ~118°..127° instead of 90°, got {flankRelDeg:F1}°.");
        Assert.True(Vector2.Distance(rearRes.TargetPoint, flankRes.TargetPoint) < 2.2f,
            $"Cross-seam micro-step from Rear corner back to Flank corner should be <2.2y, got {Vector2.Distance(rearRes.TargetPoint, flankRes.TargetPoint):F2}y.");
    }

    [Fact]
    public void AngularSafetyInsetPreventsParkingOnSeam()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;

        // 玩家停在 +135.6°（仅越过 135° 理论线 0.6°，处于 8° 安全内缩带外）。
        var onSeam = MechanicsMath.DirectionFromFacing(135.6f * (MathF.PI / 180f)) * 3.5f;
        var wantRear = CombatValueField.CreateMelee(
            Vector2.Zero, targetHitboxRadiusYalms: 2.0f, targetFacingRad: 0f,
            desiredPositional: PositionalSide.Rear);

        Assert.True(wantRear.ComputePositionalAngleError(onSeam) > 0.10f);
        Assert.False(wantRear.IsWithinPositionalSector(onSeam));

        var player = SolverPlayerState.Standing(onSeam, 6.0f);
        var res = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, HardConstraintBuffer.Empty, in wantRear, in player, nowSec: 0f, in cfg);

        Assert.True(res.NeedsMove, "Solver must step deeper into Rear when parked 0.6° from the 135° seam.");
        Assert.True(wantRear.IsWithinPositionalSector(res.TargetPoint));
        var targetDeg = MathF.Abs(MechanicsMath.AngleDelta(0f, MechanicsMath.FacingFromDirection(res.TargetPoint))) * (180f / MathF.PI);
        Assert.True(targetDeg >= 142.8f, $"Target must clear the 8° inset (>=143°), got {targetDeg:F1}°.");
    }

    [Fact]
    public void LeftRightCornerSwitchHysteresisPreventsOscillationAcross180Axis()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;

        // 偏好左翼（preferredCornerSign=-1 -> +delta 侧）：
        // 1. 玩家在 -175°（仅越过 180° 中轴 5°，在 ±10° 迟滞带内），应继续走左翼侧面（rel > 0）防横跳。
        var nearAxisRight = MechanicsMath.DirectionFromFacing(-175f * (MathF.PI / 180f)) * 4.0f;
        var wantFlankPreferLeft = CombatValueField.CreateMelee(
            Vector2.Zero, targetHitboxRadiusYalms: 2.0f, targetFacingRad: 0f,
            desiredPositional: PositionalSide.Flank, preferredCornerSign: -1);

        var resStick = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, HardConstraintBuffer.Empty, in wantFlankPreferLeft, SolverPlayerState.Standing(nearAxisRight, 6.0f), nowSec: 0f, in cfg);
        var stickRel = MechanicsMath.AngleDelta(0f, MechanicsMath.FacingFromDirection(resStick.TargetPoint));
        Assert.True(stickRel > 0f, $"Within ±10° of 180° with preferredCornerSign=-1 (Left), expected +delta LeftFlank, got {stickRel * (180f / MathF.PI):F1}°.");

        // 2. 玩家已被推至 -155°（偏离 180° 达 25°，超出 ±10° 迟滞带），应果断切换至更近的右翼侧面（rel < 0）。
        solver.ResetHysteresis();
        var farRight = MechanicsMath.DirectionFromFacing(-155f * (MathF.PI / 180f)) * 4.0f;
        var resSwitch = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, HardConstraintBuffer.Empty, in wantFlankPreferLeft, SolverPlayerState.Standing(farRight, 6.0f), nowSec: 0f, in cfg);
        var switchRel = MechanicsMath.AngleDelta(0f, MechanicsMath.FacingFromDirection(resSwitch.TargetPoint));
        Assert.True(switchRel < 0f, $"25° past 180° (outside ±10° hysteresis), expected switch to -delta RightFlank, got {switchRel * (180f / MathF.PI):F1}°.");
    }

    [Fact]
    public void TrueNorthChargesDoNotSuppressWalkingOnHugeBossWhileTrueNorthSuppressedStaysPut()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 25f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;

        // 超大目标圈 Boss（10.05y hitbox + 3.0y melee = 13.05y），玩家站在左翼侧拐角 (+125°, r=10.5y)。
        var startFlank = MechanicsMath.DirectionFromFacing(125f * (MathF.PI / 180f)) * 10.5f;
        var player = SolverPlayerState.Standing(startFlank, 6.0f);

        // 1. 持有 2 层真北充能（旧权重 0.80）但 trueNorthSuppressed=false：仍须果断跨缝走入背面。
        var withTwoCharges = CombatValueField.CreateMelee(
            Vector2.Zero, targetHitboxRadiusYalms: 10.05f, targetFacingRad: 0f,
            desiredPositional: PositionalSide.Rear, trueNorthAvailableWeight: 0.80f, trueNorthSuppressed: false);
        Assert.True(withTwoCharges.ComputeEffectivePositionalWeight() > 4.0f);

        var resWalk = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, HardConstraintBuffer.Empty, in withTwoCharges, in player, nowSec: 0f, in cfg);
        Assert.True(resWalk.NeedsMove, "Holding True North charges without active/committed True North must still walk across the seam.");
        Assert.True(withTwoCharges.IsWithinAttackRange(resWalk.TargetPoint));
        Assert.True(withTwoCharges.IsWithinPositionalSector(resWalk.TargetPoint),
            $"Expected Rear sector on 10.05y hitbox boss, got {resWalk.TargetPoint}.");

        // 2. trueNorthSuppressed=true（真北增益激活或规划器已承诺交真北）：原地不动。
        solver.ResetHysteresis();
        var suppressed = CombatValueField.CreateMelee(
            Vector2.Zero, targetHitboxRadiusYalms: 10.05f, targetFacingRad: 0f,
            desiredPositional: PositionalSide.Rear, trueNorthSuppressed: true);
        Assert.Equal(0f, suppressed.ComputeEffectivePositionalWeight());

        var resStay = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, HardConstraintBuffer.Empty, in suppressed, in player, nowSec: 0f, in cfg);
        Assert.False(resStay.PlanNeedsMove, "When TrueNorthSuppressed is true, melee should stay put.");
    }

    [Fact]
    public void Slot1SecondaryPositionalPrePositionsOnCalmFramesAndYieldsToCasting()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;

        // Slot[0] 为无身位填充 GCD（DesiredPositional=Any），Slot[1] 要求背面（SecondaryPositional=Rear）。
        var startFlank = MechanicsMath.DirectionFromFacing(125f * (MathF.PI / 180f)) * 4.5f;
        var player = SolverPlayerState.Standing(startFlank, 6.0f);
        var prePosField = CombatValueField.CreateMelee(
            Vector2.Zero, targetHitboxRadiusYalms: 2.0f, targetFacingRad: 0f,
            desiredPositional: PositionalSide.Any,
            secondaryPositional: PositionalSide.Rear,
            secondaryPositionalWeight: 2.0f,
            preferredCornerSign: -1);

        var resPrePos = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, HardConstraintBuffer.Empty, in prePosField, in player, nowSec: 0f, in cfg);
        Assert.True(resPrePos.NeedsMove, "Calm frame with Slot[1] Rear should softly pre-position across the ±135° seam.");
        Assert.True(prePosField.IsWithinSecondaryPositionalSector(resPrePos.TargetPoint));
        Assert.True(prePosField.IsWithinAttackRange(resPrePos.TargetPoint));

        // 读条中（如武士居合术）必须自动让位于读条，不触发 Slot[1] 预站位断条。
        solver.ResetHysteresis();
        var castingField = prePosField with { IsCasting = true, RemainingCastSec = 1.2f, SlidecastReachYalms = 0f };
        Assert.Equal(0f, castingField.ComputeEffectiveSecondaryPositionalWeight());
        var resCast = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, HardConstraintBuffer.Empty, in castingField, in player, nowSec: 0f, in cfg);
        Assert.False(resCast.PlanNeedsMove);
    }

    [Fact]
    public void FeasibilityEvaluatorDetectsWallBossArenaWallGeometry()
    {
        // 矩形场地 [-10, 10] x [-10, 10]；挂墙 Boss 站在北墙外 (0, -10.5) 面向南 (+Z, facing=0)，
        // 背面 (-Z, Z < -10.5) 完全位于场地边界外，正面 (+Z) 处于场地内可达。
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 10f, 10f);
        var domain = WalkableDomain.FromArena(arena);
        var plan = MeleePositionalPlan.FromSingleSide(targetObjectId: 1UL, requiredSide: JobActionPositional.Rear, etaMs: 1200, missedPotency: 50);

        var res = MeleePositionalFeasibilityEvaluator.Evaluate(
            in domain,
            ReadOnlySpan<HazardPrimitive>.Empty,
            ReadOnlySpan<HazardPrimitive>.Empty,
            HardConstraintBuffer.Empty,
            bossPosXZ: new Vector2(0f, -10.5f),
            bossFacingRad: 0f,
            combinedHitboxYalms: 4.0f,
            meleeReachYalms: 3.0f,
            playerPosXZ: new Vector2(0f, -6.0f),
            moveSpeedYps: 6.0f,
            nowSec: 10.0f,
            safetyMarginYalms: 0.25f,
            snapshotCushionSec: 0.45f,
            bossIsOmnidirectional: false,
            in plan);

        Assert.True(res.IsWallOrGeometricallyOmni);
        Assert.False(res.SafeSectorsNowMask.ContainsSide(JobActionPositional.Rear));
        Assert.True((res.SafeSectorsNowMask & PositionalSectorMask.Front) != 0);
        Assert.Equal(PositionalLockReason.ArenaWall, res.LockReason);
        Assert.Equal(-1, res.TimeToReachRequiredMs);
    }

    [Fact]
    public void FeasibilityEvaluatorHardConstraintFrontStackLocksOutRearAndFlank()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);

        // 强制正面分摊圆盘在 (0, +4.0) r=1.5y，将玩家锁死在 Boss 正面（无法走到背面或侧面）。
        var hard = HardConstraintBuffer.Empty;
        hard.TryAddGoal(GoalSpec.CreateSoakDisk(new Vector2(0f, 4.0f), 1.5f), HardConstraintPriority.High, id: 10u);

        var plan = MeleePositionalPlan.FromSingleSide(targetObjectId: 1UL, requiredSide: JobActionPositional.Rear, etaMs: 1000, missedPotency: 50);

        var res = MeleePositionalFeasibilityEvaluator.Evaluate(
            in domain,
            ReadOnlySpan<HazardPrimitive>.Empty,
            ReadOnlySpan<HazardPrimitive>.Empty,
            in hard,
            bossPosXZ: Vector2.Zero,
            bossFacingRad: 0f,
            combinedHitboxYalms: 2.0f,
            meleeReachYalms: 3.0f,
            playerPosXZ: new Vector2(0f, 4.0f),
            moveSpeedYps: 6.0f,
            nowSec: 5.0f,
            safetyMarginYalms: 0.25f,
            snapshotCushionSec: 0.45f,
            bossIsOmnidirectional: false,
            in plan);

        Assert.False(res.IsWallOrGeometricallyOmni);
        Assert.False(res.SafeSectorsAtNextPosMask.ContainsSide(JobActionPositional.Rear));
        Assert.False(res.SafeSectorsAtNextPosMask.ContainsSide(JobActionPositional.Flank));
        Assert.True((res.SafeSectorsAtNextPosMask & PositionalSectorMask.Front) != 0);
        Assert.Equal(PositionalLockReason.HardConstraintSlot, res.LockReason);
        Assert.Equal(-1, res.TimeToReachRequiredMs);
        Assert.Equal(0, res.NextLockInMs);
    }

    [Fact]
    public void FeasibilityEvaluatorFutureHalfRoomCleaveRecommendsAlternateSideAndReportsLock()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 15f, 15f);
        var domain = WalkableDomain.FromArena(arena);

        // Boss 在原点面向 +Z (facing=0)，背面在 -Z；未来半场刀在 T+1.9s..2.6s 覆盖整个南/背面 Z <= +0.5，侧面 (+60° Front-Flank) 安全。
        ReadOnlySpan<HazardPrimitive> future =
        [
            HazardPrimitive.CreateRect(new Vector2(0f, -7.25f), 0f, 7.75f, 15f, 7.75f, startSec: 11.9f, endSec: 12.6f, id: 301u)
        ];

        // Slot[0] 预计 1.8s 后打背面（50p），可零损重排至侧面（AlternateSide=Flank, penalty=0）。
        Span<MeleePositionalStep> steps =
        [
            new MeleePositionalStep(etaMs: 1800, requiredSide: JobActionPositional.Rear, missedPotency: 50, alternateSide: JobActionPositional.Flank, alternatePenaltyPotency: 0)
        ];
        var plan = MeleePositionalPlan.Create(targetObjectId: 1UL, publishedAtMs: 10_000, MeleePositionalPlanFlags.HasReorderableCombo, steps);

        var res = MeleePositionalFeasibilityEvaluator.Evaluate(
            in domain,
            ReadOnlySpan<HazardPrimitive>.Empty,
            future,
            HardConstraintBuffer.Empty,
            bossPosXZ: Vector2.Zero,
            bossFacingRad: 0f,
            combinedHitboxYalms: 2.0f,
            meleeReachYalms: 3.0f,
            playerPosXZ: new Vector2(3.0f, 1.5f),
            moveSpeedYps: 6.0f,
            nowSec: 10.0f,
            safetyMarginYalms: 0.25f,
            snapshotCushionSec: 0.45f,
            bossIsOmnidirectional: false,
            in plan);

        Assert.True(res.SafeSectorsNowMask.ContainsSide(JobActionPositional.Rear));
        Assert.False(res.SafeSectorsAtNextPosMask.ContainsSide(JobActionPositional.Rear));
        Assert.True(res.SafeSectorsAtNextPosMask.ContainsSide(JobActionPositional.Flank));
        Assert.Equal(PositionalLockReason.FutureHazard, res.LockReason);
        Assert.Equal(JobActionPositional.Flank, res.RecommendedSide);
        Assert.Equal(-1, res.TimeToReachRequiredMs);
        Assert.True(res.TimeToReachAlternateMs >= 0);
        Assert.True(res.NextLockInMs is >= 1400 and <= 2000, $"Expected NextLockInMs near 1900ms, got {res.NextLockInMs}.");
        Assert.True(res.NextLockDurationMs >= 500, $"Expected NextLockDurationMs >= 500ms, got {res.NextLockDurationMs}.");
    }

    [Fact]
    public void FacingForecastCoversImmediateImpactWithoutActivatingAnEmptyForecast()
    {
        var forecast = new MeleeFacingForecast(MathF.PI, 2_000);
        Assert.Equal(MathF.PI, forecast.At(0, 0f));
        Assert.Equal(MathF.PI, forecast.At(2_000, 0f));
        Assert.Equal(0f, forecast.At(2_001, 0f));
        Assert.Equal(0f, forecast.At(-1, 0f));
        Assert.Equal(1f, default(MeleeFacingForecast).At(0, 1f));
    }

    [Fact]
    public void CastFacingAppliesToEachImpactOnlyWhileTheCastIsLocked()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateRect(Vector2.Zero, 15f, 15f));
        ReadOnlySpan<HazardPrimitive> future =
        [
            HazardPrimitive.CreateRect(new Vector2(0f, -7.25f), 0f, 7.75f, 15f, 7.75f, startSec: 11.5f, endSec: 15f, id: 301u)
        ];
        ReadOnlySpan<MeleePositionalStep> steps =
        [
            new(1_800, JobActionPositional.Rear, 50),
            new(4_000, JobActionPositional.Rear, 50)
        ];
        var plan = MeleePositionalPlan.Create(1UL, 10_000, MeleePositionalPlanFlags.None, steps);
        var result = MeleePositionalFeasibilityEvaluator.Evaluate(in domain, [], future, HardConstraintBuffer.Empty,
            Vector2.Zero, 0f, 2f, 3f, new Vector2(0f, 3f), 6f, 10f, 0.25f, 0.45f, false, in plan,
            facingForecast: new MeleeFacingForecast(MathF.PI, 2_000));

        Assert.Equal(0b01, result.StepSafeMask);
        Assert.True(result.SafeSectorsAtNextPosMask.ContainsSide(JobActionPositional.Rear));
        Assert.Equal(0, result.TimeToReachRequiredMs);
    }

    [Fact]
    public void PreemptionEdgeHashIncludesPositionalSecondaryAndQuantizedBossFacing()
    {
        var slot = new TacticalInputSlot();
        slot.ArenaSummary = new TacticalArenaSummary { Arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f) };
        slot.CombatValue = CombatValueField.CreateMelee(
            Vector2.Zero, targetHitboxRadiusYalms: 2.0f, targetFacingRad: 5f * (MathF.PI / 180f),
            desiredPositional: PositionalSide.Rear);

        var hashBase = slot.ComputePreemptionEdgeHash();

        // < 15° 同桶微抖（5° -> 10°）：不得刷新哈希。
        slot.CombatValue = slot.CombatValue with { TargetFacingRad = 10f * (MathF.PI / 180f) };
        Assert.Equal(hashBase, slot.ComputePreemptionEdgeHash());

        // >= 15° 跨桶转向（5° -> 22°）：必须刷新哈希触发异步重排。
        slot.CombatValue = slot.CombatValue with { TargetFacingRad = 22f * (MathF.PI / 180f) };
        var hashTurned = slot.ComputePreemptionEdgeHash();
        Assert.NotEqual(hashBase, hashTurned);

        // 主身位切换（Rear -> Flank）：必须刷新哈希。
        slot.CombatValue = slot.CombatValue with { DesiredPositional = PositionalSide.Flank };
        var hashFlank = slot.ComputePreemptionEdgeHash();
        Assert.NotEqual(hashTurned, hashFlank);

        // Slot[1] 预站位切换（Any -> Rear）：必须刷新哈希。
        slot.CombatValue = slot.CombatValue with { DesiredPositional = PositionalSide.Any, SecondaryPositional = PositionalSide.Rear, SecondaryPositionalWeight = 1.5f };
        var hashSecRear = slot.ComputePreemptionEdgeHash();
        slot.CombatValue = slot.CombatValue with { SecondaryPositional = PositionalSide.Flank };
        Assert.NotEqual(hashSecRear, slot.ComputePreemptionEdgeHash());

        // TrueNorthSuppressed 翻转：必须刷新哈希。
        var hashBeforeTn = slot.ComputePreemptionEdgeHash();
        slot.CombatValue = slot.CombatValue with { TrueNorthSuppressed = true };
        Assert.NotEqual(hashBeforeTn, slot.ComputePreemptionEdgeHash());
    }

    [Fact]
    public void CombatValueFieldCanonicalCornerRadiusPreventsChordShrinkageDriftAndProvidesStayHysteresis()
    {
        var field = CombatValueField.CreateMelee(
            targetPosXZ: Vector2.Zero,
            targetHitboxRadiusYalms: 2.0f,
            targetFacingRad: 0f,
            desiredPositional: PositionalSide.Rear,
            meleeReachYalms: 3.0f,
            preferredCornerSign: -1);

        Span<Vector2> candA = stackalloc Vector2[24];
        Span<Vector2> candB = stackalloc Vector2[24];
        // 沿弦行进时的两个不同半径采样点：候选主身位角点必须保持固定 Boss 相对半径，绝不随当前站位向内收缩漂移。
        var posA = new Vector2(4.5f, -1.6f); // r ≈ 4.78
        var posB = new Vector2(3.3f, -2.3f); // r ≈ 4.02
        var countA = field.EmitValueCandidates(posA, candA);
        var countB = field.EmitValueCandidates(posB, candB);
        Assert.True(countA >= 2 && countB >= 2);
        // cand[0] 为玩家当前方向投影点，cand[1] 为主身位固定规范半径角点。
        Assert.True(Vector2.Distance(candA[1], candB[1]) < 1e-4f,
            $"Expected canonical Rear corner to stay fixed across chord positions, got A={candA[1]} vs B={candB[1]}.");
        Assert.True(field.IsWithinPositionalSector(candA[1]));
        Assert.True(field.IsWithinAttackRange(candA[1]));

        // 140°（位于背面 135° 交界线内侧 5°）：处于 3° 合法保持带内，但未达到 7.5° 目标内缩线，验证双滞回带防边界抖动。
        var angle140 = 140f * (MathF.PI / 180f);
        var pt140 = new Vector2(MathF.Sin(angle140) * 3.5f, MathF.Cos(angle140) * 3.5f);
        Assert.True(field.IsWithinLegalPositionalSector(pt140));
        Assert.False(field.IsWithinPositionalSector(pt140));
    }

    [Fact]
    public void FeasibilityEvaluatorSeamPairedCornerPrefersWingWithSafeNextStepFlank()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);

        // Step[0]=背面 @1.2s，Step[1]=侧面 @3.4s；未来危险在 T+3.1s..3.8s 封锁右翼侧面 (-X)，左翼 (+X) 对背+侧全程安全。
        ReadOnlySpan<HazardPrimitive> future =
        [
            HazardPrimitive.CreateCircle(new Vector2(-4.5f, -1.0f), radiusYalms: 3.2f, startSec: 13.1f, endSec: 13.8f, id: 401u)
        ];
        Span<MeleePositionalStep> steps =
        [
            new MeleePositionalStep(1200, JobActionPositional.Rear, 50),
            new MeleePositionalStep(3400, JobActionPositional.Flank, 50)
        ];
        var plan = MeleePositionalPlan.Create(1UL, 10_000, MeleePositionalPlanFlags.None, steps);

        var res = MeleePositionalFeasibilityEvaluator.Evaluate(
            in domain,
            ReadOnlySpan<HazardPrimitive>.Empty,
            future,
            HardConstraintBuffer.Empty,
            bossPosXZ: Vector2.Zero,
            bossFacingRad: 0f,
            combinedHitboxYalms: 2.0f,
            meleeReachYalms: 3.0f,
            playerPosXZ: new Vector2(-2.2f, -3.2f), // 距右翼更近，但右翼 Step[1] 侧面会被封锁
            moveSpeedYps: 6.0f,
            nowSec: 10.0f,
            safetyMarginYalms: 0.25f,
            snapshotCushionSec: 0.45f,
            bossIsOmnidirectional: false,
            in plan,
            preferredCornerSign: 0);

        Assert.Equal(-1, res.BestCornerSign);
    }

    [Fact]
    public void FeasibilityEvaluatorMultiStepHorizonDetectsPostLandingDwellHazardAndRecommendsAlternate()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 15f, 15f);
        var domain = WalkableDomain.FromArena(arena);

        // Step[0]=刃风(无), Step[1]=阵风(无), Step[2]=月光(背@4.4s，可无损重排侧), Step[3..7]=后续连段。
        // 背面半场刀在 T+4.75s..5.50s 落点（仅晚于月光 0.35s < PostLandingDwellSec 0.65s），必须判定月光背面不安全并推荐侧面。
        ReadOnlySpan<HazardPrimitive> future =
        [
            HazardPrimitive.CreateRect(new Vector2(0f, -7.25f), 0f, 7.75f, 15f, 7.75f, startSec: 14.75f, endSec: 15.50f, id: 402u)
        ];
        Span<MeleePositionalStep> steps =
        [
            new MeleePositionalStep(200, JobActionPositional.None, 0),
            new MeleePositionalStep(2300, JobActionPositional.None, 0),
            new MeleePositionalStep(4400, JobActionPositional.Rear, 50, JobActionPositional.Flank, 0),
            new MeleePositionalStep(6500, JobActionPositional.None, 0),
            new MeleePositionalStep(8600, JobActionPositional.Flank, 50),
            new MeleePositionalStep(10700, JobActionPositional.Rear, 50),
            new MeleePositionalStep(12800, JobActionPositional.None, 0),
            new MeleePositionalStep(14900, JobActionPositional.Flank, 50)
        ];
        var plan = MeleePositionalPlan.Create(1UL, 10_000, MeleePositionalPlanFlags.HasReorderableCombo, steps);

        var res = MeleePositionalFeasibilityEvaluator.Evaluate(
            in domain,
            ReadOnlySpan<HazardPrimitive>.Empty,
            future,
            HardConstraintBuffer.Empty,
            bossPosXZ: Vector2.Zero,
            bossFacingRad: 0f,
            combinedHitboxYalms: 2.0f,
            meleeReachYalms: 3.0f,
            playerPosXZ: new Vector2(3.5f, 1.5f),
            moveSpeedYps: 6.0f,
            nowSec: 10.0f,
            safetyMarginYalms: 0.25f,
            snapshotCushionSec: 0.45f,
            bossIsOmnidirectional: false,
            in plan);

        Assert.Equal(2, res.HorizonNextPosStepIndex);
        Assert.Equal((ushort)4400, res.HorizonPositionalEtaMs);
        Assert.False(res.SafeSectorsAtHorizonMask.ContainsSide(JobActionPositional.Rear));
        Assert.True(res.SafeSectorsAtHorizonMask.ContainsSide(JobActionPositional.Flank));
        Assert.Equal(JobActionPositional.Flank, res.HorizonRecommendedSide);
        Assert.True((res.StepSafeMask & (1 << 0)) != 0);
        Assert.True((res.StepSafeMask & (1 << 2)) == 0);
    }

    [Fact]
    public void FeasibilityEvaluatorDoesNotFabricateAlternateForCommittedHorizonStepWhenLaterStepIsReorderable()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 15f, 15f);
        var domain = WalkableDomain.FromArena(arena);

        // 计划级标记 HasReorderableCombo（来自远期 Step[5]），但最早的身位步 Step[1] 是不可重排的纯背面步骤（HasAlternate=false）。
        // 当 Step[1] 落点时刻背面被封锁、侧面安全时，绝不可为 Step[1] 伪造 0 惩罚侧面备选并误导预站位！
        ReadOnlySpan<HazardPrimitive> future =
        [
            HazardPrimitive.CreateRect(new Vector2(0f, -7.25f), 0f, 7.75f, 15f, 7.75f, startSec: 12.1f, endSec: 13.0f, id: 403u)
        ];
        Span<MeleePositionalStep> steps =
        [
            new MeleePositionalStep(300, JobActionPositional.None, 0),
            new MeleePositionalStep(
                2300,
                JobActionPositional.Rear,
                50,
                alternateSide: JobActionPositional.None,
                alternatePenaltyPotency: 0,
                flags: MeleePositionalStepFlags.Committed | MeleePositionalStepFlags.AllowsTrueNorth),
            new MeleePositionalStep(4400, JobActionPositional.None, 0),
            new MeleePositionalStep(6500, JobActionPositional.None, 0),
            new MeleePositionalStep(8600, JobActionPositional.None, 0),
            new MeleePositionalStep(10700, JobActionPositional.Rear, 50, JobActionPositional.Flank, 0)
        ];
        var plan = MeleePositionalPlan.Create(1UL, 10_000, MeleePositionalPlanFlags.HasReorderableCombo, steps);

        var res = MeleePositionalFeasibilityEvaluator.Evaluate(
            in domain,
            ReadOnlySpan<HazardPrimitive>.Empty,
            future,
            HardConstraintBuffer.Empty,
            bossPosXZ: Vector2.Zero,
            bossFacingRad: 0f,
            combinedHitboxYalms: 2.0f,
            meleeReachYalms: 3.0f,
            playerPosXZ: new Vector2(3.5f, 1.5f),
            moveSpeedYps: 6.0f,
            nowSec: 10.0f,
            safetyMarginYalms: 0.25f,
            snapshotCushionSec: 0.45f,
            bossIsOmnidirectional: false,
            in plan);

        Assert.Equal(1, res.HorizonNextPosStepIndex);
        Assert.Equal(-1, res.TimeToReachHorizonRequiredMs);
        Assert.Equal(-1, res.TimeToReachHorizonAlternateMs);
        Assert.Equal(JobActionPositional.None, res.HorizonRecommendedSide);
    }

    [Fact]
    public void FeasibilityEvaluatorZeroHeapAllocation()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var hard = HardConstraintBuffer.Empty;
        ReadOnlySpan<HazardPrimitive> active =
        [
            HazardPrimitive.CreateCircle(new Vector2(-8f, 0f), radiusYalms: 3.0f, startSec: 10.5f, endSec: 12.0f, id: 1u)
        ];
        ReadOnlySpan<HazardPrimitive> future =
        [
            HazardPrimitive.CreateRect(new Vector2(0f, -8f), 0f, 8f, 15f, 8f, startSec: 13.0f, endSec: 14.0f, id: 2u)
        ];
        Span<MeleePositionalStep> steps =
        [
            new MeleePositionalStep(1200, JobActionPositional.Rear, 50, JobActionPositional.Flank, 0),
            new MeleePositionalStep(3350, JobActionPositional.None, 0),
            new MeleePositionalStep(5500, JobActionPositional.Flank, 50),
            new MeleePositionalStep(7650, JobActionPositional.None, 0),
            new MeleePositionalStep(9800, JobActionPositional.Rear, 50),
            new MeleePositionalStep(11950, JobActionPositional.None, 0),
            new MeleePositionalStep(14100, JobActionPositional.Flank, 50),
            new MeleePositionalStep(16250, JobActionPositional.Rear, 50)
        ];
        var plan = MeleePositionalPlan.Create(1UL, 10_000, MeleePositionalPlanFlags.HasReorderableCombo, steps);

        for (var i = 0; i < 64; i++)
        {
            _ = MeleePositionalFeasibilityEvaluator.Evaluate(
                in domain, active, future, in hard,
                Vector2.Zero, 0f, 3.0f, 3.0f, new Vector2(3.5f, -1.0f), 6.0f,
                10.0f, 0.25f, 0.45f, false, in plan, preferredCornerSign: -1);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        var acc = 0;
        for (var i = 0; i < 200; i++)
        {
            var r = MeleePositionalFeasibilityEvaluator.Evaluate(
                in domain, active, future, in hard,
                Vector2.Zero, 0f, 3.0f, 3.0f, new Vector2(3.5f, -1.0f), 6.0f,
                10.0f, 0.25f, 0.45f, false, in plan, preferredCornerSign: -1);
            acc += r.TimeToReachRequiredMs + r.BestCornerSign + r.StepSafeMask;
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, allocated);
        Assert.True(acc != int.MinValue);
    }

    [Fact]
    public void CrossMeleeCadence_Monk1940MsDoubleCoeurlAndDragoonRearRearPair_EvaluateStepSafeMaskAccurately()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);

        // 未来背面半场刀在 T+4.8s..7.0s 封锁背面：
        // 1. 武僧 1.94s GCD（Step[0] 侧面 400ms 安全，Step[3] 背面 6220ms 落入封锁窗 -> StepSafeMask 位 0=1、位 3=0）。
        ReadOnlySpan<HazardPrimitive> rearWave =
        [
            HazardPrimitive.CreateRect(new Vector2(0f, -8f), 0f, 8f, 15f, 8f, startSec: 14.8f, endSec: 17.0f, id: 801u)
        ];
        ReadOnlySpan<MeleePositionalStep> mnkSteps =
        [
            new MeleePositionalStep(400, JobActionPositional.Flank, 60),
            new MeleePositionalStep(2_340, JobActionPositional.None, 0),
            new MeleePositionalStep(4_280, JobActionPositional.None, 0),
            new MeleePositionalStep(6_220, JobActionPositional.Rear, 60)
        ];
        var mnkPlan = MeleePositionalPlan.Create(1UL, 10_000, MeleePositionalPlanFlags.None, mnkSteps);
        var mnkRes = MeleePositionalFeasibilityEvaluator.Evaluate(
            in domain,
            ReadOnlySpan<HazardPrimitive>.Empty,
            rearWave,
            HardConstraintBuffer.Empty,
            bossPosXZ: Vector2.Zero,
            bossFacingRad: 0f,
            combinedHitboxYalms: 3.0f,
            meleeReachYalms: 3.0f,
            playerPosXZ: new Vector2(4.0f, -1.0f),
            moveSpeedYps: 6.0f,
            nowSec: 10.0f,
            safetyMarginYalms: 0.25f,
            snapshotCushionSec: 0.45f,
            bossIsOmnidirectional: false,
            in mnkPlan);

        Assert.True((mnkRes.StepSafeMask & (1 << 0)) != 0, "Monk Step[0] Flank at T+0.4s should be safe.");
        Assert.True((mnkRes.StepSafeMask & (1 << 3)) == 0, "Monk Step[3] Rear at T+6.22s should be blocked by rear wave.");

        // 2. 龙骑 5 段循环双背（Step[0] 樱花 2.5s 安全，Step[1] 山境酷刑 5.0s 落入背面封锁窗 -> StepSafeMask 位 0=1、位 1=0）。
        ReadOnlySpan<MeleePositionalStep> drgSteps =
        [
            new MeleePositionalStep(2_500, JobActionPositional.Rear, 40, flags: MeleePositionalStepFlags.Committed | MeleePositionalStepFlags.AllowsTrueNorth),
            new MeleePositionalStep(5_000, JobActionPositional.Rear, 40, flags: MeleePositionalStepFlags.Committed | MeleePositionalStepFlags.AllowsTrueNorth),
            new MeleePositionalStep(7_500, JobActionPositional.None, 0)
        ];
        var drgPlan = MeleePositionalPlan.Create(1UL, 10_000, MeleePositionalPlanFlags.None, drgSteps);
        var drgRes = MeleePositionalFeasibilityEvaluator.Evaluate(
            in domain,
            ReadOnlySpan<HazardPrimitive>.Empty,
            rearWave,
            HardConstraintBuffer.Empty,
            bossPosXZ: Vector2.Zero,
            bossFacingRad: 0f,
            combinedHitboxYalms: 3.0f,
            meleeReachYalms: 3.0f,
            playerPosXZ: new Vector2(3.5f, -3.5f),
            moveSpeedYps: 6.0f,
            nowSec: 10.0f,
            safetyMarginYalms: 0.25f,
            snapshotCushionSec: 0.45f,
            bossIsOmnidirectional: false,
            in drgPlan);

        Assert.True((drgRes.StepSafeMask & (1 << 0)) != 0, "Dragoon Step[0] Rear at T+2.5s should be safe.");
        Assert.True((drgRes.StepSafeMask & (1 << 1)) == 0, "Dragoon Step[1] Rear at T+5.0s should be blocked by rear wave.");
    }

    [Fact]
    public void NonTurretSolver_SlackNegativeDeadlineBreached_UpgradesToEmergencyBreak()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;

        // 非站桩模式下（如近战未读条/引导态/排队硬读条首帧），面对可直达但宽裕时间 slackSec < 0 的紧迫硬目标（如 8.5y 远、1.4s 后判定的踩塔）：
        // 求解路径可达（Tier != Unavoidable），但 slackSec < 0 必须升级 EmergencyBreak，绝不因 PlannedInstant 被仲裁器误锁死。
        var player = SolverPlayerState.Standing(new Vector2(0f, 3f), 6.0f);
        var tightTower = new HardConstraintBuffer();
        var tightGoal = GoalSpec.CreateSoakDisk(new Vector2(0f, 12.5f), effectiveRadiusYalms: 1.0f, soakWeight: 12f) with { DeadlineSec = 11.4f };
        tightTower.TryAddGoal(in tightGoal, HardConstraintPriority.Critical, id: 1u);
        var urgentRes = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, in tightTower, CombatValueField.None, in player, nowSec: 10.0f, in cfg);
        Assert.True(urgentRes.NeedsMove);
        Assert.NotEqual(SolveTier.Unavoidable, urgentRes.Tier);
        Assert.True(urgentRes.SlackToDeadlineSec < 0f, $"Expected negative slack for tight 1.4s tower soak, got {urgentRes.SlackToDeadlineSec:F2}s.");
        Assert.Equal(CasterMovementRegime.EmergencyBreak, urgentRes.Regime);

        // 对比宽裕危险区（slackSec > 0）：仍保持 PlannedInstant，不误触发紧急打断。
        solver.ResetHysteresis();
        ReadOnlySpan<HazardPrimitive> ampleHazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(0f, 3f), 4.0f, startSec: 13.0f, endSec: 13.5f, id: 902u)
        ];
        var ampleRes = solver.Solve(ws, in domain, ampleHazards, HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec: 10.0f, in cfg);
        Assert.True(ampleRes.NeedsMove);
        Assert.True(ampleRes.SlackToDeadlineSec > 0f);
        Assert.Equal(CasterMovementRegime.PlannedInstant, ampleRes.Regime);
    }

    [Fact]
    public void FeasibilityEvaluatorCornerHysteresisHoldsPreferredCornerAndReportsFeasibility()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var plan = MeleePositionalPlan.FromSingleSide(
            targetObjectId: 1UL,
            requiredSide: JobActionPositional.Rear,
            etaMs: 1200,
            missedPotency: 50);

        // 玩家略偏右翼（-X 方向 0.30y），距右翼背面角点仅略近于左翼；双方均可安全站位时应受加强后的拐角迟滞保护维持左翼（-1）。
        var bothFeasible = MeleePositionalFeasibilityEvaluator.Evaluate(
            in domain,
            ReadOnlySpan<HazardPrimitive>.Empty,
            ReadOnlySpan<HazardPrimitive>.Empty,
            HardConstraintBuffer.Empty,
            bossPosXZ: Vector2.Zero,
            bossFacingRad: 0f,
            combinedHitboxYalms: 2.0f,
            meleeReachYalms: 3.0f,
            playerPosXZ: new Vector2(-0.30f, -3.5f),
            moveSpeedYps: 6.0f,
            nowSec: 10.0f,
            safetyMarginYalms: 0.25f,
            snapshotCushionSec: 0.45f,
            bossIsOmnidirectional: false,
            in plan,
            preferredCornerSign: -1);

        Assert.True(bothFeasible.LeftCornerFeasible);
        Assert.True(bothFeasible.RightCornerFeasible);
        Assert.Equal(-1, bothFeasible.BestCornerSign);

        // 左翼背面角点 (+X, -Z) 被危险圆完全封锁时，即使偏好左翼也必须立即切向右翼（+1）。
        ReadOnlySpan<HazardPrimitive> blockLeft =
        [
            HazardPrimitive.CreateCircle(new Vector2(2.2f, -3.0f), radiusYalms: 3.2f, startSec: 10.0f, endSec: 13.0f, id: 910u)
        ];
        var leftBlocked = MeleePositionalFeasibilityEvaluator.Evaluate(
            in domain,
            blockLeft,
            ReadOnlySpan<HazardPrimitive>.Empty,
            HardConstraintBuffer.Empty,
            bossPosXZ: Vector2.Zero,
            bossFacingRad: 0f,
            combinedHitboxYalms: 2.0f,
            meleeReachYalms: 3.0f,
            playerPosXZ: new Vector2(-0.30f, -3.5f),
            moveSpeedYps: 6.0f,
            nowSec: 10.0f,
            safetyMarginYalms: 0.25f,
            snapshotCushionSec: 0.45f,
            bossIsOmnidirectional: false,
            in plan,
            preferredCornerSign: -1);

        Assert.False(leftBlocked.LeftCornerFeasible);
        Assert.True(leftBlocked.RightCornerFeasible);
        Assert.Equal(1, leftBlocked.BestCornerSign);
    }

    [Fact]
    public void HybridAvoidanceSolver_ReversalHysteresisHoldsChosenSideUnderBossHeadingJitter()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;

        // 首帧站在 Boss 背面正中 180° (0, -3.5)，偏好左翼 (-1) 要求侧面，求解器选择向 +X 左翼移动。
        var self = SolverPlayerState.Standing(new Vector2(0f, -3.5f), 6.0f);
        var fieldLeft = CombatValueField.CreateMelee(
            Vector2.Zero, targetHitboxRadiusYalms: 2.0f, targetFacingRad: 0f,
            desiredPositional: PositionalSide.Flank, preferredCornerSign: -1);
        var first = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, HardConstraintBuffer.Empty, in fieldLeft, in self, nowSec: 0f, in cfg);
        Assert.True(first.NeedsMove);
        Assert.True(first.TargetPoint.X > 0f);

        // 次帧 Boss 朝向轻微右抖 (-6°)，且偏好仍未翻转（由宿主 700ms 驻留锁保持）时，求解器必须继续留在 +X 左翼而不反向折返。
        var jittered = CombatValueField.CreateMelee(
            Vector2.Zero, targetHitboxRadiusYalms: 2.0f, targetFacingRad: -0.105f,
            desiredPositional: PositionalSide.Flank, preferredCornerSign: -1);
        var second = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, HardConstraintBuffer.Empty, in jittered, in self, nowSec: 0.1f, in cfg);
        Assert.True(second.TargetPoint.X > 0f,
            $"Expected reversal hysteresis to keep target on +X left flank under -6 deg facing jitter, got {second.TargetPoint}.");
    }

    [Fact]
    public void HybridAvoidanceSolver_CalmLegalStayBandSuppressesSubDeadbandMicroChasing()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;

        // 站在 140° 背面（合法 3° 保持带内，距 144.7° 目标角点约 0.28y <= ArrivalDeadbandYalms 0.35y）不应收紧到 0.08y 反复微追。
        var angle140 = 140f * (MathF.PI / 180f);
        var pt140 = new Vector2(MathF.Sin(angle140) * 3.0f, MathF.Cos(angle140) * 3.0f);
        var field = CombatValueField.CreateMelee(
            Vector2.Zero, targetHitboxRadiusYalms: 2.0f, targetFacingRad: 0f,
            desiredPositional: PositionalSide.Rear, preferredCornerSign: -1);
        Assert.True(field.IsWithinLegalPositionalSector(pt140));
        Assert.False(field.IsWithinPositionalSector(pt140));

        var cfgWithDeadband = cfg with { ArrivalDeadbandYalms = 0.35f };
        var res140 = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, HardConstraintBuffer.Empty, in field, SolverPlayerState.Standing(pt140, 6.0f), nowSec: 0f, in cfgWithDeadband);
        Assert.False(res140.PlanNeedsMove,
            $"Expected calm stay inside 3-deg legal band within arrival deadband, got move to {res140.TargetPoint}.");
    }
}
