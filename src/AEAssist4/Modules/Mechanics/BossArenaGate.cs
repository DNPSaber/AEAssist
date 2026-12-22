using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>
/// 判断首领场地边界本帧是否生效：本场战斗已与首领交战，且玩家在该场地内。
/// 赶路、清小怪或身处其他房间时，边界若仍生效，避险会把玩家拉向远处的首领房。
/// </summary>
internal sealed class BossArenaGate
{
    // 允许玩家略微越出边界，被击退到边缘外时仍能走回场内。
    private const float OutsideToleranceYalms = 1f;

    private bool _bossEngaged;

    /// <summary>本场战斗是否已与首领交战。</summary>
    public bool IsBossEngaged => _bossEngaged;

    /// <summary>上一帧边界门控判定结果。</summary>
    public bool LastAllows { get; private set; }

    /// <summary>上一帧玩家距场地边界的有符号距离（正值在场内）。</summary>
    public float LastSignedDistanceInside { get; private set; }

    /// <summary>用当前帧更新首领交战状态；首领转阶段暂时消失时，保持到脱战为止。</summary>
    public void Observe(in CombatFrame frame)
    {
        if (frame.Player.InCombat != true)
        {
            _bossEngaged = false;
            return;
        }

        if (_bossEngaged)
            return;

        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            if (entities[i] is { IsBoss: true, IsHostile: true, InCombat: true, IsDead: not true })
            {
                _bossEngaged = true;
                return;
            }
        }
    }

    /// <summary>给定场地对当前玩家位置是否生效。</summary>
    public bool Allows(in ArenaBounds arena, Vector2 playerXZ)
    {
        var signed = arena.SignedDistanceInside(playerXZ, applyPlayerInset: false);
        LastSignedDistanceInside = signed;
        var allowed = _bossEngaged && signed >= -OutsideToleranceYalms;
        LastAllows = allowed;
        return allowed;
    }

    /// <summary>切换区域或停用时清除交战状态。</summary>
    public void Reset()
    {
        _bossEngaged = false;
        LastAllows = false;
        LastSignedDistanceInside = 0f;
    }
}
