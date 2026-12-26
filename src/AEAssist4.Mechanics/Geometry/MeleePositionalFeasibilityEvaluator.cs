using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;

namespace AEAssist4.Mechanics;

/// <summary>
/// 近战身位几何可达性、安全扇区掩码与前瞻锁定窗口评估结果（纯值类型、零堆分配）。
/// </summary>
public readonly record struct MeleePositionalFeasibilityResult
{
    /// <summary>当前时刻各身位扇区安全可达掩码。</summary>
    public PositionalSectorMask SafeSectorsNowMask { get; init; }

    /// <summary>下一身位落点时刻（<c>nowSec + Slot[0].EtaMs / 1000</c>）各身位扇区预测安全可达掩码。</summary>
    public PositionalSectorMask SafeSectorsAtNextPosMask { get; init; }

    /// <summary>按当前移速与路径抵达主身位所需估算毫秒（-1 表示不可达/被封锁，0 表示已在安全目标扇区或无身位要求）。</summary>
    public int TimeToReachRequiredMs { get; init; }

    /// <summary>按当前移速与路径抵达备选身位所需估算毫秒（-1 表示不可达或无备选身位，0 表示已在安全备选扇区）。</summary>
    public int TimeToReachAlternateMs { get; init; }

    /// <summary>前瞻视界（8.5s）内距下一次身位锁定窗口开始的相对毫秒（-1 表示视界内无锁定）。</summary>
    public int NextLockInMs { get; init; }

    /// <summary>下一次身位锁定窗口的预计持续毫秒（0 表示无锁定）。</summary>
    public int NextLockDurationMs { get; init; }

    /// <summary>当前或迫近身位锁定的主要原因分类。</summary>
    public PositionalLockReason LockReason { get; init; }

    /// <summary>机制侧推荐的优先身位分支（0=无建议, 1=背, 2=侧；主身位受限且备选安全更优时推荐备选分支）。</summary>
    public byte RecommendedSide { get; init; }

    /// <summary>目标是否为全向目标或背面近战弧完全落于场地不可行走区外的挂墙 Boss。</summary>
    public bool IsWallOrGeometricallyOmni { get; init; }

    /// <summary>
    /// 推荐的 ±135° 贴缝拐角侧（-1 = 目标左翼 LeftFlank `+127°/+143°` 侧，+1 = 目标右翼 RightFlank `-127°/-143°` 侧，0 = 中性）。
    /// </summary>
    public int BestCornerSign { get; init; }

    /// <summary>不可用/空评估默认值。</summary>
    public static MeleePositionalFeasibilityResult Empty => new()
    {
        TimeToReachRequiredMs = -1,
        TimeToReachAlternateMs = -1,
        NextLockInMs = -1
    };
}

/// <summary>
/// 零堆分配近战身位可行性与前瞻锁定评估器：
/// 基于 <see cref="WalkableDomain"/>、<see cref="HardConstraintBuffer"/>、活跃/未来 <see cref="HazardPrimitive"/> 与 <see cref="MeleePositionalPlan"/>，
/// 在当前时刻与下一身位落点时刻计算安全扇区掩码、到达耗时、左右 ±135° 拐角迟滞选择、挂墙几何判定与 8.5s 前瞻锁窗。
/// </summary>
public static class MeleePositionalFeasibilityEvaluator
{
    private const float LookaheadHorizonSec = 8.5f;
    private const float SampleDwellSec = 0.15f;
    private const float FutureCornerPenaltyYalms = 4.0f;
    private const float RearCornerAngleRad = CombatValueField.PositionalCornerAngleRad + CombatValueField.PositionalAngularInsetRad + 0.015f;
    private const float FlankCornerAngleRad = CombatValueField.PositionalCornerAngleRad - CombatValueField.PositionalAngularInsetRad - 0.015f;

    /// <summary>执行单帧近战身位可行性与 8.5s 前瞻锁窗评估（严格零堆分配）。</summary>
    public static MeleePositionalFeasibilityResult Evaluate(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        in HardConstraintBuffer hardConstraints,
        Vector2 bossPosXZ,
        float bossFacingRad,
        float combinedHitboxYalms,
        float meleeReachYalms,
        Vector2 playerPosXZ,
        float moveSpeedYps,
        float nowSec,
        float safetyMarginYalms,
        float snapshotCushionSec,
        bool bossIsOmnidirectional,
        in MeleePositionalPlan plan,
        int preferredCornerSign = 0,
        in TraversalStateSnapshot traversalState = default)
    {
        var normPreferredSign = preferredCornerSign < 0 ? -1 : (preferredCornerSign > 0 ? 1 : 0);

        if (bossIsOmnidirectional
            || !float.IsFinite(bossFacingRad)
            || !float.IsFinite(bossPosXZ.X)
            || !float.IsFinite(bossPosXZ.Y))
        {
            return new MeleePositionalFeasibilityResult
            {
                SafeSectorsNowMask = PositionalSectorMask.All,
                SafeSectorsAtNextPosMask = PositionalSectorMask.All,
                TimeToReachRequiredMs = 0,
                TimeToReachAlternateMs = -1,
                NextLockInMs = -1,
                NextLockDurationMs = 0,
                LockReason = PositionalLockReason.BossOmnidirectional,
                RecommendedSide = JobActionPositional.None,
                IsWallOrGeometricallyOmni = true,
                BestCornerSign = normPreferredSign
            };
        }

        var speed = moveSpeedYps > 0.1f ? moveSpeedYps : JobActionPositional.DefaultMovementSpeedYalmsPerSecond;
        var margin = MathF.Max(0f, safetyMarginYalms);
        var cushion = MathF.Max(0f, snapshotCushionSec);
        var effMeleeReach = meleeReachYalms > 0.1f ? meleeReachYalms : CombatValueField.DefaultMeleeReachYalms;
        var hitbox = MathF.Max(0f, combinedHitboxYalms);
        var maxAttackR = MathF.Max(0.5f, hitbox + effMeleeReach);
        var maxSampleR = MathF.Max(0.5f, maxAttackR - 0.12f);
        var minSampleR = MathF.Max(0.35f, MathF.Min(maxSampleR - 0.15f, hitbox * 0.45f));

        Span<float> radii = stackalloc float[4];
        var radiusCount = BuildSampleRadii(playerPosXZ, bossPosXZ, hitbox, minSampleR, maxSampleR, radii);
        var radiiSlice = radii[..radiusCount];

        // 1. 挂墙 / 几何全向检测：检查背面近战弧在 WalkableDomain 内是否存在任意可行走点。
        var rearHasAnyWalkable = HasAnyWalkableInSector(in domain, bossPosXZ, bossFacingRad, radiiSlice, PositionalSectorMask.Rear, nowSec);
        var isWallOrOmni = !rearHasAnyWalkable;

        // 2. 当前时刻安全扇区掩码（仅检查当前活跃威胁 + 硬约束 + 地形）。
        var safeNow = EvaluateSectorMaskAtTime(
            in domain, activeHazards, ReadOnlySpan<HazardPrimitive>.Empty, in hardConstraints,
            bossPosXZ, bossFacingRad, radiiSlice, nowSec, margin, cushion, in traversalState,
            out _, out _);

        // 3. 下一身位落点时刻安全扇区掩码（同时纳入未来波次前瞻威胁）。
        var primary = plan.Primary;
        var primaryEtaMs = Math.Max(0, primary.EtaMs);
        var targetSec = nowSec + (primaryEtaMs * 0.001f);
        var safeAtNext = EvaluateSectorMaskAtTime(
            in domain, activeHazards, futureHazards, in hardConstraints,
            bossPosXZ, bossFacingRad, radiiSlice, targetSec, margin, cushion, in traversalState,
            out var rearLockAtNext, out var flankLockAtNext);

        // 4. 评估主身位与备选身位的最短可行到达耗时，并按  walkDist + futureHazard + ±10° 迟滞选出最佳 ±135° 拐角侧。
        var reqSide = primary.HasPositional ? primary.RequiredSide : JobActionPositional.None;
        var altSide = primary.HasAlternate ? primary.AlternateSide : JobActionPositional.None;

        var timeToReqMs = reqSide == JobActionPositional.None
            ? 0
            : ComputeTimeToReachSideMs(
                in domain, activeHazards, futureHazards, in hardConstraints,
                bossPosXZ, bossFacingRad, maxAttackR, radiiSlice,
                playerPosXZ, speed, nowSec, targetSec, margin, cushion, in traversalState, reqSide, out _);

        var timeToAltMs = altSide == JobActionPositional.None
            ? -1
            : ComputeTimeToReachSideMs(
                in domain, activeHazards, futureHazards, in hardConstraints,
                bossPosXZ, bossFacingRad, maxAttackR, radiiSlice,
                playerPosXZ, speed, nowSec, targetSec, margin, cushion, in traversalState, altSide, out _);

        var evalCornerSide = reqSide != JobActionPositional.None
            ? reqSide
            : (plan.TryGetStep(1, out var slot1) && slot1.HasPositional ? slot1.RequiredSide : JobActionPositional.Rear);
        var bestCornerSign = SelectBestCornerSign(
            in domain, activeHazards, futureHazards, in hardConstraints,
            bossPosXZ, bossFacingRad, radiiSlice, playerPosXZ,
            nowSec, targetSec, margin, cushion, in traversalState, evalCornerSide, normPreferredSign);

        // 5. 归因当前锁定原因：优先报告主身位受限原因，其次挂墙判定。
        var lockReason = PositionalLockReason.None;
        if (reqSide == JobActionPositional.Rear && (!safeAtNext.ContainsSide(JobActionPositional.Rear) || timeToReqMs < 0))
            lockReason = rearLockAtNext != PositionalLockReason.None ? rearLockAtNext : (isWallOrOmni ? PositionalLockReason.ArenaWall : PositionalLockReason.ActiveHazard);
        else if (reqSide == JobActionPositional.Flank && (!safeAtNext.ContainsSide(JobActionPositional.Flank) || timeToReqMs < 0))
            lockReason = flankLockAtNext != PositionalLockReason.None ? flankLockAtNext : PositionalLockReason.ActiveHazard;
        else if (isWallOrOmni && reqSide == JobActionPositional.None)
            lockReason = PositionalLockReason.ArenaWall;

        // 6. 推荐身位分支（主身位被封锁/来不及且备选身位安全且代价更低，或零代价备选明显更近时推荐备选）。
        var recommendedSide = SelectRecommendedSide(in primary, safeAtNext, timeToReqMs, timeToAltMs);

        // 7. 8.5s 前瞻硬锁窗口扫描（供全局真北规划器做 2-charge EDF 预留）。
        ScanUpcomingLockWindow(
            in domain, activeHazards, futureHazards, in hardConstraints,
            bossPosXZ, bossFacingRad, radiiSlice, nowSec, margin, cushion, in traversalState,
            reqSide, out var nextLockInMs, out var nextLockDurationMs, out var upcomingLockReason);
        if (lockReason == PositionalLockReason.None && nextLockInMs == 0 && upcomingLockReason != PositionalLockReason.None)
            lockReason = upcomingLockReason;

        return new MeleePositionalFeasibilityResult
        {
            SafeSectorsNowMask = safeNow,
            SafeSectorsAtNextPosMask = safeAtNext,
            TimeToReachRequiredMs = timeToReqMs,
            TimeToReachAlternateMs = timeToAltMs,
            NextLockInMs = nextLockInMs,
            NextLockDurationMs = nextLockDurationMs,
            LockReason = lockReason,
            RecommendedSide = recommendedSide,
            IsWallOrGeometricallyOmni = isWallOrOmni,
            BestCornerSign = bestCornerSign
        };
    }

    private static int BuildSampleRadii(Vector2 playerPosXZ, Vector2 bossPosXZ, float hitbox, float minR, float maxR, Span<float> dest)
    {
        var count = 0;
        var playerR = Math.Clamp(Vector2.Distance(playerPosXZ, bossPosXZ), minR, maxR);
        AddUniqueRadius(dest, ref count, playerR);
        AddUniqueRadius(dest, ref count, maxR);
        AddUniqueRadius(dest, ref count, Math.Clamp(MathF.Max(hitbox, maxR - 1.5f), minR, maxR));
        AddUniqueRadius(dest, ref count, Math.Clamp(maxR - 2.6f, minR, maxR));
        return count;
    }

    private static void AddUniqueRadius(Span<float> dest, ref int count, float r)
    {
        if (count >= dest.Length || !float.IsFinite(r) || r <= 0.1f)
            return;
        for (var i = 0; i < count; i++)
        {
            if (MathF.Abs(dest[i] - r) <= 0.25f)
                return;
        }
        dest[count++] = r;
    }

    private static bool HasAnyWalkableInSector(
        in WalkableDomain domain,
        Vector2 bossPosXZ,
        float bossFacingRad,
        ReadOnlySpan<float> radii,
        PositionalSectorMask sector,
        float evalSec)
    {
        Span<float> relAngles = stackalloc float[5];
        var angleCount = FillSectorRelativeAngles(sector, relAngles);
        var fg = domain.FloorGrid is { HasData: true } activeFg ? activeFg : null;

        for (var ri = 0; ri < radii.Length; ri++)
        {
            var r = radii[ri];
            for (var ai = 0; ai < angleCount; ai++)
            {
                var pt = bossPosXZ + (MechanicsMath.DirectionFromFacing(bossFacingRad + relAngles[ai]) * r);
                if (domain.ContainsWalkable(pt, evalSec)
                    && (fg is null || fg.GetCellState(pt) != DynamicFloorCellState.Blocked))
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static int FillSectorRelativeAngles(PositionalSectorMask sector, Span<float> dest)
    {
        switch (sector)
        {
            case PositionalSectorMask.Rear:
                dest[0] = RearCornerAngleRad;
                dest[1] = -RearCornerAngleRad;
                dest[2] = MathF.PI * 0.90f;
                dest[3] = -MathF.PI * 0.90f;
                dest[4] = MathF.PI;
                return 5;
            case PositionalSectorMask.LeftFlank:
                dest[0] = FlankCornerAngleRad;
                dest[1] = MathF.PI * 0.50f;
                dest[2] = MathF.PI / 3.0f;
                return 3;
            case PositionalSectorMask.RightFlank:
                dest[0] = -FlankCornerAngleRad;
                dest[1] = -MathF.PI * 0.50f;
                dest[2] = -MathF.PI / 3.0f;
                return 3;
            case PositionalSectorMask.Front:
                dest[0] = 0f;
                dest[1] = 0.48f;
                dest[2] = -0.48f;
                return 3;
            default:
                return 0;
        }
    }

    private static PositionalSectorMask EvaluateSectorMaskAtTime(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        in HardConstraintBuffer hardConstraints,
        Vector2 bossPosXZ,
        float bossFacingRad,
        ReadOnlySpan<float> radii,
        float evalSec,
        float safetyMargin,
        float snapshotCushionSec,
        in TraversalStateSnapshot traversalState,
        out PositionalLockReason rearReason,
        out PositionalLockReason flankReason)
    {
        var mask = PositionalSectorMask.None;
        if (IsSectorFeasibleAt(in domain, activeHazards, futureHazards, in hardConstraints, bossPosXZ, bossFacingRad, radii, PositionalSectorMask.Rear, evalSec, safetyMargin, snapshotCushionSec, in traversalState, out rearReason))
            mask |= PositionalSectorMask.Rear;

        var leftOk = IsSectorFeasibleAt(in domain, activeHazards, futureHazards, in hardConstraints, bossPosXZ, bossFacingRad, radii, PositionalSectorMask.LeftFlank, evalSec, safetyMargin, snapshotCushionSec, in traversalState, out var leftReason);
        if (leftOk)
            mask |= PositionalSectorMask.LeftFlank;

        var rightOk = IsSectorFeasibleAt(in domain, activeHazards, futureHazards, in hardConstraints, bossPosXZ, bossFacingRad, radii, PositionalSectorMask.RightFlank, evalSec, safetyMargin, snapshotCushionSec, in traversalState, out var rightReason);
        if (rightOk)
            mask |= PositionalSectorMask.RightFlank;

        flankReason = (leftOk || rightOk)
            ? PositionalLockReason.None
            : PickHigherPriorityLockReason(leftReason, rightReason);

        if (IsSectorFeasibleAt(in domain, activeHazards, futureHazards, in hardConstraints, bossPosXZ, bossFacingRad, radii, PositionalSectorMask.Front, evalSec, safetyMargin, snapshotCushionSec, in traversalState, out _))
            mask |= PositionalSectorMask.Front;

        return mask;
    }

    private static bool IsSectorFeasibleAt(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        in HardConstraintBuffer hardConstraints,
        Vector2 bossPosXZ,
        float bossFacingRad,
        ReadOnlySpan<float> radii,
        PositionalSectorMask sector,
        float evalSec,
        float safetyMargin,
        float snapshotCushionSec,
        in TraversalStateSnapshot traversalState,
        out PositionalLockReason dominantReason)
    {
        Span<float> relAngles = stackalloc float[5];
        var angleCount = FillSectorRelativeAngles(sector, relAngles);
        dominantReason = PositionalLockReason.None;
        var anyWalkable = false;
        var bestBlocker = PositionalLockReason.None;

        for (var ri = 0; ri < radii.Length; ri++)
        {
            var r = radii[ri];
            for (var ai = 0; ai < angleCount; ai++)
            {
                var pt = bossPosXZ + (MechanicsMath.DirectionFromFacing(bossFacingRad + relAngles[ai]) * r);
                var blockReason = EvaluatePointBlockReason(
                    in domain, activeHazards, futureHazards, in hardConstraints,
                    pt, evalSec, safetyMargin, snapshotCushionSec, in traversalState);
                if (blockReason == PositionalLockReason.None)
                {
                    dominantReason = PositionalLockReason.None;
                    return true;
                }

                if (blockReason != PositionalLockReason.ArenaWall)
                {
                    anyWalkable = true;
                    bestBlocker = PickHigherPriorityLockReason(bestBlocker, blockReason);
                }
            }
        }

        dominantReason = anyWalkable ? bestBlocker : PositionalLockReason.ArenaWall;
        return false;
    }

    private static PositionalLockReason EvaluatePointBlockReason(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        in HardConstraintBuffer hardConstraints,
        Vector2 pt,
        float evalSec,
        float safetyMargin,
        float snapshotCushionSec,
        in TraversalStateSnapshot traversalState)
    {
        if (!domain.ContainsWalkable(pt, evalSec))
            return PositionalLockReason.ArenaWall;
        if (domain.FloorGrid is { HasData: true } fg && fg.GetCellState(pt) == DynamicFloorCellState.Blocked)
            return PositionalLockReason.ArenaWall;

        if (!hardConstraints.IsEmpty && !hardConstraints.IsAllSatisfiedAt(pt, inActiveStationAnchor: false, evalSec))
            return ClassifyHardConstraintBlockReason(in hardConstraints, pt, evalSec);

        var dwellEnd = evalSec + SampleDwellSec;
        if (TryHitHazardSpan(activeHazards, pt, evalSec, dwellEnd, safetyMargin, snapshotCushionSec, in traversalState, isFutureSpan: false, out var activeReason))
            return activeReason;

        if (!futureHazards.IsEmpty
            && TryHitHazardSpan(futureHazards, pt, evalSec, dwellEnd, safetyMargin, snapshotCushionSec, in traversalState, isFutureSpan: true, out var futureReason))
        {
            return futureReason;
        }

        return PositionalLockReason.None;
    }

    private static bool TryHitHazardSpan(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 pt,
        float evalSec,
        float dwellEndSec,
        float safetyMargin,
        float snapshotCushionSec,
        in TraversalStateSnapshot traversalState,
        bool isFutureSpan,
        out PositionalLockReason reason)
    {
        for (var i = 0; i < hazards.Length; i++)
        {
            if (!HybridAvoidanceSolver.TryFilterHazardForState(in hazards[i], evalSec, in traversalState, out var h))
                continue;
            if (h.DangerWeight <= 0f || h.EndSec <= evalSec || h.StartSec - snapshotCushionSec > dwellEndSec)
                continue;

            var winStart = MathF.Max(evalSec, h.StartSec);
            var winEnd = MathF.Min(dwellEndSec + snapshotCushionSec, h.EndSec);
            if (winEnd < winStart)
                winEnd = winStart;
            if (!HazardSweep.IsPointSafeAcross(in h, pt, winStart, winEnd, safetyMargin, safetyMargin))
            {
                reason = h.Kind == HazardKind.KnockbackPreImage
                    ? PositionalLockReason.Knockback
                    : (isFutureSpan ? PositionalLockReason.FutureHazard : PositionalLockReason.ActiveHazard);
                return true;
            }
        }

        reason = PositionalLockReason.None;
        return false;
    }

    private static PositionalLockReason ClassifyHardConstraintBlockReason(in HardConstraintBuffer hardConstraints, Vector2 pt, float evalSec)
    {
        for (var i = 0; i < hardConstraints.Count; i++)
        {
            var e = hardConstraints[i];
            if (e.Goal.Kind != GoalKind.None && !e.Goal.IsSatisfiedAt(pt, inActiveStationAnchor: false))
                return PositionalLockReason.HardConstraintSlot;

            if (e.HasForbiddenFacingArc && e.EnforcePositionOutsideFacingArc)
            {
                var arc = e.ForbiddenFacingArc;
                var active = arc.HalfAngleRad > 1e-4f
                    && (float.IsNaN(evalSec) || arc.ExpireAtSec <= 0f || (evalSec >= arc.ActivateAtSec && evalSec <= arc.ExpireAtSec));
                if (active)
                {
                    var delta = pt - e.FacingSourcePosition;
                    if (delta.LengthSquared() <= 1e-6f
                        || MathF.Abs(MechanicsMath.AngleDelta(arc.CenterAngleRad, MechanicsMath.FacingFromDirection(delta))) < arc.HalfAngleRad)
                    {
                        return PositionalLockReason.DirectionalParry;
                    }
                }
            }
        }

        return PositionalLockReason.HardConstraintSlot;
    }

    private static PositionalLockReason PickHigherPriorityLockReason(PositionalLockReason a, PositionalLockReason b)
    {
        static int Rank(PositionalLockReason r) => r switch
        {
            PositionalLockReason.HardConstraintSlot => 6,
            PositionalLockReason.DirectionalParry => 5,
            PositionalLockReason.Knockback => 4,
            PositionalLockReason.ActiveHazard => 3,
            PositionalLockReason.FutureHazard => 2,
            PositionalLockReason.ArenaWall => 1,
            _ => 0
        };
        return Rank(b) > Rank(a) ? b : a;
    }

    private static int ComputeTimeToReachSideMs(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        in HardConstraintBuffer hardConstraints,
        Vector2 bossPosXZ,
        float bossFacingRad,
        float maxAttackR,
        ReadOnlySpan<float> radii,
        Vector2 playerPosXZ,
        float speed,
        float nowSec,
        float targetSec,
        float safetyMargin,
        float snapshotCushionSec,
        in TraversalStateSnapshot traversalState,
        byte requiredSide,
        out Vector2 bestPoint)
    {
        bestPoint = playerPosXZ;
        var sideEnum = CombatValueField.PositionalSideFromByte(requiredSide);
        if (sideEnum == PositionalSide.Any)
            return 0;

        // 若玩家当前站位已在安全攻击环与 8° 安全内缩扇区内，且持续安全至落点，直接返回 0ms。
        var selfDistToBoss = Vector2.Distance(playerPosXZ, bossPosXZ);
        if (selfDistToBoss <= maxAttackR + 0.02f
            && CombatValueField.ComputeAngleErrorForSide(playerPosXZ, bossPosXZ, bossFacingRad, sideEnum, CombatValueField.PositionalAngularInsetRad) <= 0.01f
            && EvaluatePointBlockReason(in domain, activeHazards, futureHazards, in hardConstraints, playerPosXZ, targetSec, safetyMargin, snapshotCushionSec, in traversalState) == PositionalLockReason.None
            && (targetSec <= nowSec + 1e-4f
                || EvaluatePointBlockReason(in domain, activeHazards, ReadOnlySpan<HazardPrimitive>.Empty, in hardConstraints, playerPosXZ, nowSec, safetyMargin, snapshotCushionSec, in traversalState) == PositionalLockReason.None))
        {
            return 0;
        }

        Span<float> relAngles = stackalloc float[6];
        int angleCount;
        if (requiredSide == JobActionPositional.Rear)
        {
            relAngles[0] = RearCornerAngleRad;
            relAngles[1] = -RearCornerAngleRad;
            relAngles[2] = MathF.PI * 0.90f;
            relAngles[3] = -MathF.PI * 0.90f;
            relAngles[4] = MathF.PI;
            angleCount = 5;
        }
        else
        {
            relAngles[0] = FlankCornerAngleRad;
            relAngles[1] = -FlankCornerAngleRad;
            relAngles[2] = MathF.PI * 0.50f;
            relAngles[3] = -MathF.PI * 0.50f;
            relAngles[4] = MathF.PI / 3.0f;
            relAngles[5] = -MathF.PI / 3.0f;
            angleCount = 6;
        }

        var bestDist = float.PositiveInfinity;
        var found = false;
        for (var ri = 0; ri < radii.Length; ri++)
        {
            var r = radii[ri];
            for (var ai = 0; ai < angleCount; ai++)
            {
                var pt = bossPosXZ + (MechanicsMath.DirectionFromFacing(bossFacingRad + relAngles[ai]) * r);
                if (EvaluatePointBlockReason(in domain, activeHazards, futureHazards, in hardConstraints, pt, targetSec, safetyMargin, snapshotCushionSec, in traversalState) != PositionalLockReason.None)
                    continue;

                var estDist = EstimateTravelDistanceYalms(in domain, activeHazards, bossPosXZ, playerPosXZ, pt, speed, nowSec, safetyMargin, snapshotCushionSec, in traversalState);
                if (estDist < bestDist)
                {
                    bestDist = estDist;
                    bestPoint = pt;
                    found = true;
                }
            }
        }

        if (!found || !float.IsFinite(bestDist))
            return -1;

        return Math.Max(0, (int)MathF.Ceiling((bestDist / speed) * 1000f));
    }

    private static float EstimateTravelDistanceYalms(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        Vector2 bossPosXZ,
        Vector2 startXZ,
        Vector2 endXZ,
        float speed,
        float nowSec,
        float safetyMargin,
        float snapshotCushionSec,
        in TraversalStateSnapshot traversalState)
    {
        var chord = Vector2.Distance(startXZ, endXZ);
        if (chord <= 0.25f)
            return chord;

        var travelSec = chord / speed;
        var blockedMid = false;
        var fg = domain.FloorGrid is { HasData: true } activeFg ? activeFg : null;
        if (fg is not null && !fg.IsSegmentClearOfWalls(startXZ, endXZ))
            blockedMid = true;

        if (!blockedMid)
        {
            for (var s = 1; s <= 3; s++)
            {
                var t = s * 0.25f;
                var p = Vector2.Lerp(startXZ, endXZ, t);
                var evalSec = nowSec + (travelSec * t);
                if (!domain.ContainsWalkable(p, evalSec)
                    || TryHitHazardSpan(activeHazards, p, evalSec, evalSec + 0.05f, safetyMargin, snapshotCushionSec, in traversalState, isFutureSpan: false, out _))
                {
                    blockedMid = true;
                    break;
                }
            }
        }

        if (!blockedMid)
            return chord;

        // 直线中段被障碍或活跃危险遮挡时，按圆弧绕行下界叠加绕障余量估算。
        var d0 = startXZ - bossPosXZ;
        var d1 = endXZ - bossPosXZ;
        if (d0.LengthSquared() > 0.25f && d1.LengthSquared() > 0.25f)
        {
            var rAvg = 0.5f * (d0.Length() + d1.Length());
            var angDiff = MathF.Abs(MechanicsMath.AngleDelta(MechanicsMath.FacingFromDirection(d0), MechanicsMath.FacingFromDirection(d1)));
            var arcLen = rAvg * angDiff;
            return MathF.Max(chord + 0.75f, arcLen + 0.50f);
        }
        return chord + 1.25f;
    }

    private static int SelectBestCornerSign(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        in HardConstraintBuffer hardConstraints,
        Vector2 bossPosXZ,
        float bossFacingRad,
        ReadOnlySpan<float> radii,
        Vector2 playerPosXZ,
        float nowSec,
        float targetSec,
        float safetyMargin,
        float snapshotCushionSec,
        in TraversalStateSnapshot traversalState,
        byte side,
        int preferredCornerSign)
    {
        var absAngle = side == JobActionPositional.Flank ? FlankCornerAngleRad : RearCornerAngleRad;
        var leftScore = EvaluateCornerSideScore(
            in domain, activeHazards, futureHazards, in hardConstraints,
            bossPosXZ, bossFacingRad, radii, playerPosXZ, nowSec, targetSec, safetyMargin, snapshotCushionSec, in traversalState,
            relAngle: +absAngle, out var leftFeasible);
        var rightScore = EvaluateCornerSideScore(
            in domain, activeHazards, futureHazards, in hardConstraints,
            bossPosXZ, bossFacingRad, radii, playerPosXZ, nowSec, targetSec, safetyMargin, snapshotCushionSec, in traversalState,
            relAngle: -absAngle, out var rightFeasible);

        if (leftFeasible && !rightFeasible)
            return -1;
        if (rightFeasible && !leftFeasible)
            return 1;
        if (!leftFeasible && !rightFeasible)
        {
            if (preferredCornerSign != 0)
                return preferredCornerSign;
            var toSelf = playerPosXZ - bossPosXZ;
            if (toSelf.LengthSquared() > 0.04f)
                return MechanicsMath.AngleDelta(bossFacingRad, MechanicsMath.FacingFromDirection(toSelf)) >= 0f ? -1 : 1;
            return -1;
        }

        var refR = radii.Length > 0 ? radii[0] : 3.5f;
        var hystMargin = Math.Clamp(refR * CombatValueField.PositionalCornerHysteresisRad, 0.45f, 1.40f);
        if (preferredCornerSign < 0)
            return rightScore + hystMargin < leftScore ? 1 : -1;
        if (preferredCornerSign > 0)
            return leftScore + hystMargin < rightScore ? -1 : 1;

        return leftScore <= rightScore ? -1 : 1;
    }

    private static float EvaluateCornerSideScore(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        in HardConstraintBuffer hardConstraints,
        Vector2 bossPosXZ,
        float bossFacingRad,
        ReadOnlySpan<float> radii,
        Vector2 playerPosXZ,
        float nowSec,
        float targetSec,
        float safetyMargin,
        float snapshotCushionSec,
        in TraversalStateSnapshot traversalState,
        float relAngle,
        out bool feasible)
    {
        feasible = false;
        var bestScore = float.PositiveInfinity;
        var futureHorizonEnd = nowSec + LookaheadHorizonSec;

        for (var ri = 0; ri < radii.Length; ri++)
        {
            var pt = bossPosXZ + (MechanicsMath.DirectionFromFacing(bossFacingRad + relAngle) * radii[ri]);
            if (EvaluatePointBlockReason(in domain, activeHazards, futureHazards, in hardConstraints, pt, targetSec, safetyMargin, snapshotCushionSec, in traversalState) != PositionalLockReason.None)
                continue;

            var score = Vector2.Distance(playerPosXZ, pt);
            // 叠加未来 8.5s 内 Stage +1/+2 预警威胁命中的惩罚，优先落位在下一波也安全的 ±135° 拐角侧。
            for (var fi = 0; fi < futureHazards.Length; fi++)
            {
                if (!HybridAvoidanceSolver.TryFilterHazardForState(in futureHazards[fi], nowSec, in traversalState, out var fh))
                    continue;
                if (fh.DangerWeight <= 0f || fh.EndSec <= targetSec || fh.StartSec > futureHorizonEnd)
                    continue;
                var evalT = MathF.Max(targetSec, fh.StartSec);
                var evalEnd = MathF.Min(futureHorizonEnd, fh.EndSec);
                if (!HazardSweep.IsPointSafeAcross(in fh, pt, evalT, MathF.Max(evalT, evalEnd), safetyMargin, safetyMargin))
                {
                    score += FutureCornerPenaltyYalms;
                    break;
                }
            }

            if (score < bestScore)
            {
                bestScore = score;
                feasible = true;
            }
        }

        return bestScore;
    }

    private static byte SelectRecommendedSide(
        in MeleePositionalStep primary,
        PositionalSectorMask safeAtNext,
        int timeToReqMs,
        int timeToAltMs)
    {
        if (!primary.HasPositional)
            return JobActionPositional.None;

        var req = primary.RequiredSide;
        var alt = primary.HasAlternate ? primary.AlternateSide : JobActionPositional.None;
        var reqSafe = safeAtNext.ContainsSide(req) && timeToReqMs >= 0;
        var altSafe = alt != JobActionPositional.None && safeAtNext.ContainsSide(alt) && timeToAltMs >= 0;
        var reqInTime = reqSafe && (primary.EtaMs <= 0 || timeToReqMs + 200 <= primary.EtaMs);
        var altWorthSwitching = altSafe && primary.AlternatePenaltyPotency < primary.MissedPotency;

        if ((!reqSafe || !reqInTime) && altWorthSwitching)
            return alt;

        if (reqSafe && altSafe && primary.AlternatePenaltyPotency == 0 && timeToAltMs + 250 < timeToReqMs)
            return alt;

        if (reqSafe)
            return req;

        if (altWorthSwitching)
            return alt;

        return JobActionPositional.None;
    }

    private static void ScanUpcomingLockWindow(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        in HardConstraintBuffer hardConstraints,
        Vector2 bossPosXZ,
        float bossFacingRad,
        ReadOnlySpan<float> radii,
        float nowSec,
        float safetyMargin,
        float snapshotCushionSec,
        in TraversalStateSnapshot traversalState,
        byte requiredSide,
        out int nextLockInMs,
        out int nextLockDurationMs,
        out PositionalLockReason lockReason)
    {
        nextLockInMs = -1;
        nextLockDurationMs = 0;
        lockReason = PositionalLockReason.None;

        var horizonEnd = nowSec + LookaheadHorizonSec;
        Span<float> sampleTimes = stackalloc float[20];
        var timeCount = 0;
        AddSortedUniqueTime(sampleTimes, ref timeCount, nowSec);

        CollectHazardTimes(activeHazards, nowSec, horizonEnd, in traversalState, sampleTimes, ref timeCount);
        CollectHazardTimes(futureHazards, nowSec, horizonEnd, in traversalState, sampleTimes, ref timeCount);

        for (var i = 0; i < timeCount; i++)
        {
            var t = sampleTimes[i];
            var maskAtT = EvaluateSectorMaskAtTime(
                in domain, activeHazards, futureHazards, in hardConstraints,
                bossPosXZ, bossFacingRad, radii, t, safetyMargin, snapshotCushionSec, in traversalState,
                out var rearReason, out var flankReason);

            var locked = requiredSide switch
            {
                JobActionPositional.Rear => !maskAtT.ContainsSide(JobActionPositional.Rear),
                JobActionPositional.Flank => !maskAtT.ContainsSide(JobActionPositional.Flank),
                _ => !maskAtT.ContainsSide(JobActionPositional.Rear) || !maskAtT.ContainsSide(JobActionPositional.Flank)
            };
            if (!locked)
                continue;

            nextLockInMs = Math.Max(0, (int)MathF.Round((t - nowSec) * 1000f));
            lockReason = requiredSide switch
            {
                JobActionPositional.Rear => rearReason,
                JobActionPositional.Flank => flankReason,
                _ => PickHigherPriorityLockReason(rearReason, flankReason)
            };

            var lockEndSec = t + 0.50f;
            ExtendLockEndFromHazards(activeHazards, t, horizonEnd, in traversalState, ref lockEndSec);
            ExtendLockEndFromHazards(futureHazards, t, horizonEnd, in traversalState, ref lockEndSec);
            if (!hardConstraints.IsEmpty && float.IsFinite(hardConstraints.EarliestDeadlineSec) && hardConstraints.EarliestDeadlineSec > t)
                lockEndSec = MathF.Max(lockEndSec, MathF.Min(horizonEnd, hardConstraints.EarliestDeadlineSec));

            nextLockDurationMs = Math.Max(250, (int)MathF.Round((lockEndSec - t) * 1000f));
            return;
        }
    }

    private static void CollectHazardTimes(
        ReadOnlySpan<HazardPrimitive> hazards,
        float nowSec,
        float horizonEnd,
        in TraversalStateSnapshot traversalState,
        Span<float> dest,
        ref int count)
    {
        for (var i = 0; i < hazards.Length && count < dest.Length; i++)
        {
            if (!HybridAvoidanceSolver.TryFilterHazardForState(in hazards[i], nowSec, in traversalState, out var h))
                continue;
            if (h.DangerWeight <= 0f || h.EndSec <= nowSec || h.StartSec > horizonEnd)
                continue;
            AddSortedUniqueTime(dest, ref count, MathF.Max(nowSec, h.StartSec));
        }
    }

    private static void ExtendLockEndFromHazards(
        ReadOnlySpan<HazardPrimitive> hazards,
        float lockStartSec,
        float horizonEnd,
        in TraversalStateSnapshot traversalState,
        ref float lockEndSec)
    {
        for (var i = 0; i < hazards.Length; i++)
        {
            if (!HybridAvoidanceSolver.TryFilterHazardForState(in hazards[i], lockStartSec, in traversalState, out var h))
                continue;
            if (h.DangerWeight <= 0f || h.EndSec <= lockStartSec || h.StartSec > lockStartSec + 0.25f)
                continue;
            var clampedEnd = MathF.Min(horizonEnd + 1.0f, h.EndSec);
            if (clampedEnd > lockEndSec)
                lockEndSec = clampedEnd;
        }
    }

    private static void AddSortedUniqueTime(Span<float> dest, ref int count, float t)
    {
        if (count >= dest.Length || !float.IsFinite(t))
            return;
        for (var i = 0; i < count; i++)
        {
            if (MathF.Abs(dest[i] - t) <= 0.08f)
                return;
        }

        var pos = count++;
        while (pos > 0 && dest[pos - 1] > t)
        {
            dest[pos] = dest[pos - 1];
            pos--;
        }
        dest[pos] = t;
    }
}
