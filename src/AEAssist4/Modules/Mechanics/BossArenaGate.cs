using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>
/// 判断首领场地边界本帧是否生效：本场战斗已与首领交战，且玩家在该场地内。
/// 赶路、清小怪或身处其他房间时，边界若仍生效，避险会把玩家拉向远处的首领房。
/// </summary>
internal sealed class BossArenaGate
{
    // 进场容忍 1.0y、出场滞回容忍 2.5y：避免在门口或被击退至边界外缘附近反复翻转触发场地切换与 P0 抢占。
    internal const float EnterOutsideToleranceYalms = 1.0f;
    internal const float ExitOutsideToleranceYalms = 2.5f;
    // 同场地缩圈/裂谷连续性：场地中心位移 <= 25y 且玩家仍处于原场地可容忍范围内（>= -20y）时，
    // 不把已生效的有界场地静默降级为 Unbounded，避免大十字缩圆或裂谷切开瞬间把玩家带出场外。
    internal const float SameArenaCenterToleranceYalms = 25.0f;
    internal const float SameArenaShrinkOutsideToleranceYalms = 20.0f;

    private bool _bossEngaged;
    private bool _wasAllowedForBoundedArena;
    private bool _hasLastAllowedArena;
    private ArenaBounds _lastAllowedArena;

    /// <summary>本场战斗是否已与首领交战。</summary>
    public bool IsBossEngaged => _bossEngaged;

    /// <summary>上一帧边界门控判定结果。</summary>
    public bool LastAllows { get; private set; }

    /// <summary>上一帧玩家距场地边界的有符号距离（正值在场内）。</summary>
    public float LastSignedDistanceInside { get; private set; }

    /// <summary>用当前帧更新首领交战状态；首领转阶段或暂不可选时保持到脱战为止。</summary>
    public void Observe(in CombatFrame frame)
    {
        if (frame.Player.InCombat != true)
        {
            _bossEngaged = false;
            _wasAllowedForBoundedArena = false;
            _hasLastAllowedArena = false;
            _lastAllowedArena = default;
            LastAllows = false;
            return;
        }

        if (_bossEngaged)
            return;

        if (frame.Encounter.InBossBattle == true)
        {
            _bossEngaged = true;
            return;
        }

        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity is { IsBoss: true, InCombat: true, IsDead: not true }
                && (entity.IsHostile == true
                    || entity.Category == CombatEntityCategory.Hostile
                    || (entity.IsTargetable == false && entity.Category != CombatEntityCategory.PartyMember)))
            {
                _bossEngaged = true;
                return;
            }
        }
    }

    /// <summary>给定场地对当前玩家位置是否生效（带进/出滞回）。</summary>
    public bool Allows(in ArenaBounds arena, Vector2 playerXZ)
    {
        var signed = arena.SignedDistanceInside(playerXZ, applyPlayerInset: false);
        LastSignedDistanceInside = signed;
        if (arena.IsUnbounded)
        {
            _wasAllowedForBoundedArena = false;
            _hasLastAllowedArena = false;
            _lastAllowedArena = default;
            LastAllows = _bossEngaged;
            return _bossEngaged;
        }

        var outsideTolerance = _wasAllowedForBoundedArena
            ? ExitOutsideToleranceYalms
            : EnterOutsideToleranceYalms;
        var withinNormalTolerance = _bossEngaged && signed >= -outsideTolerance;
        var allowed = withinNormalTolerance;
        if (!allowed
            && _bossEngaged
            && _wasAllowedForBoundedArena
            && _hasLastAllowedArena
            && signed >= -SameArenaShrinkOutsideToleranceYalms
            && Vector2.Distance(arena.Center, _lastAllowedArena.Center) <= SameArenaCenterToleranceYalms
            && _lastAllowedArena.SignedDistanceInside(playerXZ, applyPlayerInset: false) >= -ExitOutsideToleranceYalms)
        {
            allowed = true;
        }
        _wasAllowedForBoundedArena = allowed;
        if (withinNormalTolerance)
        {
            _lastAllowedArena = arena;
            _hasLastAllowedArena = true;
        }
        else if (!allowed)
        {
            _hasLastAllowedArena = false;
            _lastAllowedArena = default;
        }
        LastAllows = allowed;
        return allowed;
    }

    /// <summary>切换区域或停用时清除交战与滞回状态。</summary>
    public void Reset()
    {
        _bossEngaged = false;
        _wasAllowedForBoundedArena = false;
        _hasLastAllowedArena = false;
        _lastAllowedArena = default;
        LastAllows = false;
        LastSignedDistanceInside = 0f;
    }
}
