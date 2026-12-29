using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Movement;

namespace AEAssist4.Mechanics;

/// <summary>
/// 急停门控系统（纯静态无状态、零堆分配）：
/// 统一裁决静止/热病/冻结/手动覆盖对位移、冲刺与传送推荐的拦截语义，并提供防冻结连续微移选点。
/// </summary>
internal static class StopAndGuardGateSystem
{
    /// <summary>评估单帧急停门控状态。</summary>
    public static GuardGateOutput Evaluate(
        in StillnessWindowSpec effectiveStillness,
        WorldSpecialMode sinkSpecialMode,
        bool sinkSuppressActions,
        RealtimeGuardReason guardReason,
        float nowSec,
        in LatencyBudgetModel latencyBudget,
        MovementArbiter? movementArbiter)
    {
        var stillnessEnforced = effectiveStillness.IsEnforcedAt(nowSec, in latencyBudget)
            || guardReason == RealtimeGuardReason.StillnessEmergencyStop;
        var effectiveSpecialMode = stillnessEnforced && effectiveStillness.Mode != WorldSpecialMode.None
            ? effectiveStillness.Mode
            : sinkSpecialMode;
        var sprintBlocked = stillnessEnforced
            || sinkSuppressActions
            || effectiveSpecialMode is WorldSpecialMode.NoMovement or WorldSpecialMode.Pyretic or WorldSpecialMode.Freezing;
        var movementProhibited = stillnessEnforced
            || effectiveSpecialMode is WorldSpecialMode.NoMovement or WorldSpecialMode.Pyretic;
        var manualOverride = movementArbiter?.Owner == MovementOwner.UserManualOverride
            || movementArbiter?.LastLockReason is MovementLockReason.ManualOverride or MovementLockReason.ManualHysteresis;

        return new GuardGateOutput
        {
            StillnessEnforced = stillnessEnforced,
            EffectiveSpecialMode = effectiveSpecialMode,
            SprintBlockedBySpecialMode = sprintBlocked,
            MovementProhibited = movementProhibited,
            ManualOverrideActive = manualOverride
        };
    }

    private const float StepYalms = 1.5f;
    private const float LookaheadYalms = 2.2f;
    private const float LocalOrbitRadiusYalms = 2.2f;
    private const float LocalOrbitMinRadiusYalms = 1.2f;
    private const float LocalOrbitReanchorDriftYalms = 2.5f;
    private const float LocalOrbitRadialGain = 0.65f;
    private const float LocalOrbitMaxRadialBias = 0.75f;
    private const float MaxTurnPerTickRad = MathF.PI / 4f;

    /// <summary>在冻结（Freezing）且无强制逃生移动时选取一个安全的连续微移点防止被冻（无状态兼容重载）。</summary>
    public static bool TryPickContinuousMoveTarget(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        Vector2 playerXZ,
        float nowSec,
        float safetyMargin,
        out Vector2 targetXZ)
    {
        var orbitState = default(FreezingOrbitState);
        return TryPickContinuousMoveTarget(in domain, activeHazards, playerXZ, nowSec, safetyMargin, ref orbitState, out targetXZ);
    }

    /// <summary>
    /// 在冻结（Freezing）且无强制逃生移动时沿持久化方向 <paramref name="preferredDir"/> 选取连续微移点（兼容重载）：
    /// 转发至局部绕圈实现并写回更新后的移动方向。
    /// </summary>
    public static bool TryPickContinuousMoveTarget(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        Vector2 playerXZ,
        float nowSec,
        float safetyMargin,
        ref Vector2 preferredDir,
        out Vector2 targetXZ,
        bool hasCombatTarget = false,
        Vector2 combatTargetXZ = default,
        float combatMaxRangeYalms = 0f)
    {
        var orbitState = new FreezingOrbitState { PreferredDir = preferredDir };
        var ok = TryPickContinuousMoveTarget(
            in domain,
            activeHazards,
            playerXZ,
            nowSec,
            safetyMargin,
            ref orbitState,
            out targetXZ,
            hasCombatTarget,
            combatTargetXZ,
            combatMaxRangeYalms);
        preferredDir = orbitState.PreferredDir;
        return ok;
    }

    /// <summary>
    /// 在冻结（Freezing）且无强制逃生移动时基于局部绕圈锚点 <paramref name="orbitState"/> 选取连续微移点：
    /// 进入冻结或因规避危险大幅偏移时在当前站位内侧锚定紧凑局部圆心（半径约 2.2y），
    /// 每帧沿切向叠加柔和径向回拉保持原地小范围平滑画圆，避免在墙体首领或开阔场地中沿直线长驱直入撞墙；
    /// 遇墙体、危险区或射程边界时仍按 3 级前瞻校验与同向 ±30/60/90/120/150/180° 平滑偏转，确保零折返且不断步。
    /// </summary>
    public static bool TryPickContinuousMoveTarget(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        Vector2 playerXZ,
        float nowSec,
        float safetyMargin,
        ref FreezingOrbitState orbitState,
        out Vector2 targetXZ,
        bool hasCombatTarget = false,
        Vector2 combatTargetXZ = default,
        float combatMaxRangeYalms = 0f)
    {
        const float DegToRad = MathF.PI / 180f;
        ReadOnlySpan<float> turnMagnitudesDeg = [30f, 60f, 90f, 120f, 150f];

        var hasArenaCenter = !domain.Arena.IsUnbounded;
        var hasValidCombatOrbit = hasCombatTarget
            && combatMaxRangeYalms > 0.5f
            && float.IsFinite(combatTargetXZ.X)
            && float.IsFinite(combatTargetXZ.Y)
            && Vector2.DistanceSquared(playerXZ, combatTargetXZ) <= (combatMaxRangeYalms + 1.5f) * (combatMaxRangeYalms + 1.5f);
        var meleeRangeCap = hasValidCombatOrbit ? MathF.Max(0.5f, combatMaxRangeYalms - 0.1f) : 0f;
        var meleeRangeCapSq = meleeRangeCap * meleeRangeCap;

        var orbitRadius = hasValidCombatOrbit
            ? MathF.Min(LocalOrbitRadiusYalms, MathF.Max(LocalOrbitMinRadiusYalms, meleeRangeCap * 0.45f))
            : LocalOrbitRadiusYalms;

        var hasPrevDir = orbitState.PreferredDir.LengthSquared() >= 1e-4f
            && float.IsFinite(orbitState.PreferredDir.X)
            && float.IsFinite(orbitState.PreferredDir.Y);
        var prevDir = hasPrevDir ? Vector2.Normalize(orbitState.PreferredDir) : Vector2.Zero;

        var maxDrift = orbitRadius + LocalOrbitReanchorDriftYalms;
        var needsAnchor = !orbitState.HasOrbitAnchor
            || !float.IsFinite(orbitState.OrbitCenterXZ.X)
            || !float.IsFinite(orbitState.OrbitCenterXZ.Y)
            || Vector2.DistanceSquared(playerXZ, orbitState.OrbitCenterXZ) > maxDrift * maxDrift
            || (hasValidCombatOrbit && Vector2.DistanceSquared(orbitState.OrbitCenterXZ, combatTargetXZ) > meleeRangeCapSq)
            || (hasArenaCenter && !domain.Arena.ContainsPlayer(orbitState.OrbitCenterXZ));

        if (needsAnchor)
        {
            AnchorLocalOrbit(
                in domain,
                playerXZ,
                nowSec,
                hasArenaCenter,
                hasValidCombatOrbit,
                combatTargetXZ,
                meleeRangeCap,
                orbitRadius,
                hasPrevDir,
                prevDir,
                ref orbitState);
        }

        var turnSign = orbitState.OrbitTurnSign < 0f ? -1f : 1f;
        Vector2 baseDir;
        var radial = playerXZ - orbitState.OrbitCenterXZ;
        var dist = radial.Length();
        if (dist >= 0.15f)
        {
            var radialUnit = radial / dist;
            var ccwTangent = new Vector2(-radialUnit.Y, radialUnit.X);
            var tangent = turnSign >= 0f ? ccwTangent : -ccwTangent;

            // 若因规避危险已被迫反向绕行，则同步翻转绕圈方向，避免强行掉头造成 180° 折返。
            if (hasPrevDir && Vector2.Dot(tangent, prevDir) < -0.15f)
            {
                turnSign = -turnSign;
                orbitState.OrbitTurnSign = turnSign;
                tangent = -tangent;
            }

            var radialError = dist - orbitRadius;
            var radialBias = Math.Clamp(-radialError * LocalOrbitRadialGain, -LocalOrbitMaxRadialBias, LocalOrbitMaxRadialBias);
            var desiredVec = tangent + (radialUnit * radialBias);
            var desiredDir = desiredVec.LengthSquared() >= 1e-4f ? Vector2.Normalize(desiredVec) : tangent;
            baseDir = hasPrevDir ? ClampTurn(prevDir, desiredDir, MaxTurnPerTickRad) : desiredDir;
        }
        else
        {
            baseDir = hasPrevDir ? prevDir : Vector2.UnitX;
        }

        // Pass 0（有近距战斗目标时）：步进在攻击射程内 + 步进与 2.2y 前瞻均可行走且无危险；
        // Pass 1：放宽射程限制，保留 1.5y 步进与 2.2y 前瞻校验；
        // Pass 2：极窄角落兜底，仅校验 1.5y 步进可行走且无危险，避免站死被冻。
        var startPass = hasValidCombatOrbit ? 0 : 1;
        for (var pass = startPass; pass < 3; pass++)
        {
            var enforceCombatRange = pass == 0;
            var checkLookahead = pass <= 1;
            if (TryCandidate(in domain, activeHazards, playerXZ, baseDir, StepYalms, LookaheadYalms, checkLookahead, enforceCombatRange, combatTargetXZ, meleeRangeCapSq, nowSec, safetyMargin, out targetXZ))
            {
                orbitState.PreferredDir = baseDir;
                return true;
            }

            // 优先遍历内侧绕圈方向（+30..+150°），全部受阻后再试反方向（-30..-150°），最后兜底 180°。
            for (var s = 0; s < 2; s++)
            {
                var sign = s == 0 ? turnSign : -turnSign;
                for (var i = 0; i < turnMagnitudesDeg.Length; i++)
                {
                    var candDir = RotateUnit(baseDir, sign * turnMagnitudesDeg[i] * DegToRad);
                    if (TryCandidate(in domain, activeHazards, playerXZ, candDir, StepYalms, LookaheadYalms, checkLookahead, enforceCombatRange, combatTargetXZ, meleeRangeCapSq, nowSec, safetyMargin, out targetXZ))
                    {
                        orbitState.PreferredDir = candDir;
                        return true;
                    }
                }
            }

            var reverseDir = -baseDir;
            if (TryCandidate(in domain, activeHazards, playerXZ, reverseDir, StepYalms, LookaheadYalms, checkLookahead, enforceCombatRange, combatTargetXZ, meleeRangeCapSq, nowSec, safetyMargin, out targetXZ))
            {
                orbitState.PreferredDir = reverseDir;
                return true;
            }
        }

        targetXZ = playerXZ;
        return false;
    }

    private static void AnchorLocalOrbit(
        in WalkableDomain domain,
        Vector2 playerXZ,
        float nowSec,
        bool hasArenaCenter,
        bool hasValidCombatOrbit,
        Vector2 combatTargetXZ,
        float meleeRangeCap,
        float orbitRadius,
        bool hasPrevDir,
        Vector2 prevDir,
        ref FreezingOrbitState orbitState)
    {
        // 优先向战斗目标内侧锚定，其次向有界场地中心内侧锚定，保证绕圈圆心远离场边且不脱出近战射程。
        var inwardDir = Vector2.Zero;
        if (hasValidCombatOrbit)
        {
            var toBoss = combatTargetXZ - playerXZ;
            if (toBoss.LengthSquared() > 0.04f)
                inwardDir = Vector2.Normalize(toBoss);
        }
        if (inwardDir.LengthSquared() < 1e-4f && hasArenaCenter)
        {
            var toCenter = domain.Arena.Center - playerXZ;
            if (toCenter.LengthSquared() > 0.04f)
                inwardDir = Vector2.Normalize(toCenter);
        }

        Vector2 centerOffsetDir;
        float turnSign;
        if (hasPrevDir)
        {
            var left = new Vector2(-prevDir.Y, prevDir.X);
            var right = new Vector2(prevDir.Y, -prevDir.X);
            if (inwardDir.LengthSquared() >= 1e-4f && Vector2.Dot(right, inwardDir) > Vector2.Dot(left, inwardDir))
            {
                centerOffsetDir = right;
                turnSign = -1f;
            }
            else
            {
                centerOffsetDir = left;
                turnSign = 1f;
            }
        }
        else
        {
            centerOffsetDir = inwardDir.LengthSquared() >= 1e-4f ? inwardDir : Vector2.UnitX;
            turnSign = 1f;
        }

        var center = playerXZ + (centerOffsetDir * orbitRadius);

        // 1. 有界场地优先预留绕圈半径 + 前瞻净空，窄场地逐级降级，绝不将圆心落入不可行走区。
        if (hasArenaCenter)
        {
            var clamped = domain.Arena.ClampInside(center, applyPlayerInset: true, extraMargin: orbitRadius + 1.0f);
            if (domain.ContainsWalkable(clamped, nowSec))
            {
                center = clamped;
            }
            else
            {
                clamped = domain.Arena.ClampInside(center, applyPlayerInset: true, extraMargin: orbitRadius);
                center = domain.ContainsWalkable(clamped, nowSec)
                    ? clamped
                    : domain.Arena.ClampInside(center, applyPlayerInset: true, extraMargin: 0f);
            }
        }

        if (!domain.LearnedDeathwall.IsUnbounded)
        {
            var clampedDw = domain.LearnedDeathwall.ClampInside(center, applyPlayerInset: true, extraMargin: orbitRadius);
            if (domain.ContainsWalkable(clampedDw, nowSec))
                center = clampedDw;
        }

        // 2. 近距/有效攻击射程内约束圆心，使整圈及 1.5y 步进点均落在射程内（且不因墙体首领被拉出场外）。
        if (hasValidCombatOrbit)
        {
            var chordRadius = MathF.Sqrt((orbitRadius * orbitRadius) + (StepYalms * StepYalms));
            var maxCenterDist = MathF.Max(0f, meleeRangeCap - chordRadius - 0.10f);
            var fromBoss = center - combatTargetXZ;
            var distFromBoss = fromBoss.Length();
            if (distFromBoss > maxCenterDist && distFromBoss > 1e-4f)
            {
                var pulled = combatTargetXZ + (fromBoss * (maxCenterDist / distFromBoss));
                if (!hasArenaCenter || domain.ContainsWalkable(pulled, nowSec))
                    center = pulled;
                else
                    center = domain.Arena.ClampInside(pulled, applyPlayerInset: true, extraMargin: 0f);
            }
        }

        if (hasPrevDir)
        {
            var radial = playerXZ - center;
            if (radial.LengthSquared() > 0.04f)
            {
                var cross = (radial.X * prevDir.Y) - (radial.Y * prevDir.X);
                if (MathF.Abs(cross) > 0.05f)
                    turnSign = cross >= 0f ? 1f : -1f;
            }
        }

        orbitState.OrbitCenterXZ = center;
        orbitState.OrbitTurnSign = turnSign;
        orbitState.HasOrbitAnchor = true;
    }

    private static Vector2 ClampTurn(Vector2 prevDir, Vector2 desiredDir, float maxTurnRad)
    {
        var dot = Math.Clamp(Vector2.Dot(prevDir, desiredDir), -1f, 1f);
        var angle = MathF.Acos(dot);
        if (angle <= maxTurnRad)
            return desiredDir;

        var cross = (prevDir.X * desiredDir.Y) - (prevDir.Y * desiredDir.X);
        var sign = cross >= 0f ? 1f : -1f;
        return RotateUnit(prevDir, sign * maxTurnRad);
    }

    private static bool TryCandidate(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        Vector2 playerXZ,
        Vector2 dir,
        float stepYalms,
        float lookaheadYalms,
        bool checkLookahead,
        bool enforceCombatRange,
        Vector2 combatTargetXZ,
        float meleeRangeCapSq,
        float nowSec,
        float safetyMargin,
        out Vector2 targetXZ)
    {
        var cand = playerXZ + (dir * stepYalms);
        if (enforceCombatRange && Vector2.DistanceSquared(cand, combatTargetXZ) > meleeRangeCapSq)
        {
            targetXZ = playerXZ;
            return false;
        }

        if (!domain.ContainsWalkable(cand, nowSec)
            || CombatObjectiveBuilder.IsPointInsideAnyHazard(activeHazards, cand, nowSec, safetyMargin))
        {
            targetXZ = playerXZ;
            return false;
        }

        if (checkLookahead)
        {
            var ahead = playerXZ + (dir * lookaheadYalms);
            if (!domain.ContainsWalkable(ahead, nowSec)
                || CombatObjectiveBuilder.IsPointInsideAnyHazard(activeHazards, ahead, nowSec, safetyMargin))
            {
                targetXZ = playerXZ;
                return false;
            }
        }

        targetXZ = cand;
        return true;
    }

    private static Vector2 RotateUnit(Vector2 unit, float angleRad)
    {
        var (sin, cos) = MathF.SinCos(angleRad);
        return new Vector2((unit.X * cos) - (unit.Y * sin), (unit.X * sin) + (unit.Y * cos));
    }
}
