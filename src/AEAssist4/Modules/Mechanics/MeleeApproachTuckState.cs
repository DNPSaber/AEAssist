using System.Numerics;
using AEAssist4.Movement;

namespace AEAssist4.Mechanics;

/// <summary>
/// 近战回归攻击环的内收迟滞状态机（纯值类型、零堆分配）：
/// 统一维护目标切换、玩家手动覆写、进入内收深度环以及活跃危险/不可走地面阻挡时的解除锁存不变量。
/// </summary>
internal struct MeleeApproachTuckState
{
    private bool _latched;
    private ulong _targetId;

    /// <summary>当前是否处于近战回归内收迟滞锁存态。</summary>
    public readonly bool IsLatched => _latched;

    /// <summary>当前锁存绑定的目标对象 ID（0 表示未绑定）。</summary>
    public readonly ulong TargetId => _targetId;

    /// <summary>清空内收迟滞状态与绑定目标。</summary>
    public void Reset()
    {
        _latched = false;
        _targetId = 0UL;
    }

    /// <summary>
    /// 评估并更新近战回归内收迟滞锁存态，返回本帧是否应继续使用内收攻击环。
    /// </summary>
    public bool Evaluate(
        bool meleeTargetValid,
        bool isUserManualOverride,
        ulong currentCombatTargetId,
        in CombatValueField effectiveCombatValue,
        in CombatValueField tuckedMeleeCombatValue,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        Vector2 playerXZ,
        float nowSec,
        float safetyMarginYalms)
    {
        if (!meleeTargetValid || currentCombatTargetId != _targetId)
        {
            _latched = false;
            _targetId = meleeTargetValid ? currentCombatTargetId : 0UL;
            if (!meleeTargetValid)
                return false;
        }

        if (isUserManualOverride)
        {
            _latched = false;
            return false;
        }

        if (!effectiveCombatValue.IsWithinAttackRange(playerXZ))
        {
            _latched = true;
            _targetId = currentCombatTargetId;
            return true;
        }

        if (!_latched)
            return false;

        if (tuckedMeleeCombatValue.IsWithinAttackRange(playerXZ))
        {
            _latched = false;
            return false;
        }

        var fromTarget = playerXZ - effectiveCombatValue.TargetPositionXZ;
        var distFromTarget = fromTarget.Length();
        if (distFromTarget > 1e-4f)
        {
            var inwardR = MathF.Min(distFromTarget, tuckedMeleeCombatValue.EffectiveMaxAttackRangeYalms);
            var inwardPt = effectiveCombatValue.TargetPositionXZ + ((fromTarget / distFromTarget) * inwardR);
            if (!domain.ContainsWalkable(inwardPt, nowSec))
            {
                _latched = false;
                return false;
            }

            for (var hi = 0; hi < activeHazards.Length; hi++)
            {
                ref readonly var h = ref activeHazards[hi];
                if (h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f || h.EndSec <= nowSec)
                    continue;
                var evalSec = MathF.Max(nowSec, h.StartSec);
                if (h.SignedDistanceAt(inwardPt, evalSec) < safetyMarginYalms)
                {
                    _latched = false;
                    return false;
                }
            }
        }

        return _latched;
    }
}
