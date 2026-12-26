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

    /// <summary>在冻结（Freezing）且无强制逃生移动时选取一个安全的连续微移点防止被冻（无状态兼容重载）。</summary>
    public static bool TryPickContinuousMoveTarget(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        Vector2 playerXZ,
        float nowSec,
        float safetyMargin,
        out Vector2 targetXZ)
    {
        var preferredDir = Vector2.Zero;
        return TryPickContinuousMoveTarget(in domain, activeHazards, playerXZ, nowSec, safetyMargin, ref preferredDir, out targetXZ);
    }

    /// <summary>
    /// 在冻结（Freezing）且无强制逃生移动时沿持久化方向 <paramref name="preferredDir"/> 选取连续微移点：
    /// 同时前瞻 1.5y 步进与 2.2y 净空，有战斗目标时优先在攻击射程内绕目标平滑切向移动（回退至场地中心切向与仅步进校验），
    /// 贴墙或遇危险时按相对中心一致的绕圈切向（±30/60/90/120/150/180°）平滑转向，避免 50ms 往复乒乓。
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
        const float StepYalms = 1.5f;
        const float LookaheadYalms = 2.2f;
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

        var hasOrbitCenter = hasValidCombatOrbit || hasArenaCenter;
        var orbitCenter = hasValidCombatOrbit ? combatTargetXZ : domain.Arena.Center;
        var radial = hasOrbitCenter ? playerXZ - orbitCenter : Vector2.Zero;
        var hasRadial = radial.LengthSquared() > 0.25f;

        Vector2 baseDir;
        if (preferredDir.LengthSquared() >= 1e-4f && float.IsFinite(preferredDir.X) && float.IsFinite(preferredDir.Y))
        {
            baseDir = Vector2.Normalize(preferredDir);
        }
        else if (hasRadial)
        {
            // 未初始化方向时默认取相对绕圈中心（优先战斗目标，否则场地中心）的逆时针切向，避免首帧直冲边界。
            baseDir = Vector2.Normalize(new Vector2(-radial.Y, radial.X));
        }
        else
        {
            baseDir = Vector2.UnitX;
        }

        // 利用径向与当前方向的叉积符号锁定绕圈方向，使接近射程外沿或墙体时始终向内侧同方向切向平滑偏转。
        var turnSign = 1f;
        if (hasRadial)
        {
            var cross = (radial.X * baseDir.Y) - (radial.Y * baseDir.X);
            if (cross < 0f)
                turnSign = -1f;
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
                preferredDir = baseDir;
                return true;
            }

            // 优先遍历同一绕圈方向（+30..+150°），全部受阻后再试反方向（-30..-150°），最后兜底 180°。
            for (var s = 0; s < 2; s++)
            {
                var sign = s == 0 ? turnSign : -turnSign;
                for (var i = 0; i < turnMagnitudesDeg.Length; i++)
                {
                    var candDir = RotateUnit(baseDir, sign * turnMagnitudesDeg[i] * DegToRad);
                    if (TryCandidate(in domain, activeHazards, playerXZ, candDir, StepYalms, LookaheadYalms, checkLookahead, enforceCombatRange, combatTargetXZ, meleeRangeCapSq, nowSec, safetyMargin, out targetXZ))
                    {
                        preferredDir = candDir;
                        return true;
                    }
                }
            }

            var reverseDir = -baseDir;
            if (TryCandidate(in domain, activeHazards, playerXZ, reverseDir, StepYalms, LookaheadYalms, checkLookahead, enforceCombatRange, combatTargetXZ, meleeRangeCapSq, nowSec, safetyMargin, out targetXZ))
            {
                preferredDir = reverseDir;
                return true;
            }
        }

        targetXZ = playerXZ;
        return false;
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
