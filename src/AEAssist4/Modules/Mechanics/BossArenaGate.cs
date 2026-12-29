using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>
/// 判断首领场地边界本帧是否生效：本场战斗已与首领交战，且玩家在该场地内。
/// 赶路、清小怪或身处其他房间时，边界若仍生效，避险会把玩家拉向远处的首领房。
/// </summary>
internal sealed class BossArenaGate
{
    // 进场容忍 1.0y、同场地出场容忍 20.0y：统一覆盖缩圈/裂谷切开与转场/机制击退至外圈出血区，避免误降级为 Unbounded。
    internal const float EnterOutsideToleranceYalms = 1.0f;
    internal const float ExitOutsideToleranceYalms = 20.0f;
    internal const float SameArenaCenterToleranceYalms = 25.0f;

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
    public bool Allows(in ArenaBounds arena, Vector2 playerXZ, bool allowOverworldUnengaged = false)
    {
        var signed = arena.SignedDistanceInside(playerXZ, applyPlayerInset: false);
        LastSignedDistanceInside = signed;
        if (arena.IsUnbounded)
        {
            _wasAllowedForBoundedArena = false;
            _hasLastAllowedArena = false;
            _lastAllowedArena = default;
            var unboundedAllowed = _bossEngaged || allowOverworldUnengaged;
            LastAllows = unboundedAllowed;
            return unboundedAllowed;
        }

        var isSameArena = _wasAllowedForBoundedArena
            && (!_hasLastAllowedArena || Vector2.Distance(arena.Center, _lastAllowedArena.Center) <= SameArenaCenterToleranceYalms);
        var outsideTolerance = isSameArena
            ? ExitOutsideToleranceYalms
            : EnterOutsideToleranceYalms;
        var allowed = (_bossEngaged || allowOverworldUnengaged) && signed >= -outsideTolerance;
        _wasAllowedForBoundedArena = allowed;
        if (allowed && signed >= -EnterOutsideToleranceYalms)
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
