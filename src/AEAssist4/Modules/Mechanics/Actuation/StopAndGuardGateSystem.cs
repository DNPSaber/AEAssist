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

    /// <summary>在冻结（Freezing）且无强制逃生移动时选取一个安全的连续微移点防止被冻。</summary>
    public static bool TryPickContinuousMoveTarget(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        Vector2 playerXZ,
        float nowSec,
        float safetyMargin,
        out Vector2 targetXZ)
    {
        const float StepYalms = 1.5f;
        for (var i = 0; i < 4; i++)
        {
            var offset = i switch
            {
                0 => new Vector2(StepYalms, 0f),
                1 => new Vector2(0f, StepYalms),
                2 => new Vector2(-StepYalms, 0f),
                _ => new Vector2(0f, -StepYalms)
            };
            var cand = playerXZ + offset;
            if (domain.ContainsWalkable(cand, nowSec)
                && !CombatObjectiveBuilder.IsPointInsideAnyHazard(activeHazards, cand, nowSec, safetyMargin))
            {
                targetXZ = cand;
                return true;
            }
        }

        targetXZ = playerXZ;
        return false;
    }
}
