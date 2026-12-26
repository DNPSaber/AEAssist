using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// 近战 ±135° 贴缝身位、8° 安全内缩、±10° 左右拐角迟滞、真北层数解耦、Slot[1] 预站位、
/// 零分配身位可行性评估器与 P0 抢占边沿哈希量化回归测试。
/// </summary>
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
            new MeleePositionalStep(3700, JobActionPositional.Flank, 50)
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
            acc += r.TimeToReachRequiredMs + r.BestCornerSign;
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, allocated);
        Assert.True(acc != int.MinValue);
    }
}
