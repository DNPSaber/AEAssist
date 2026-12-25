using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;

namespace AEAssist4.CombatRoutine;

// 范围圈与判定点不依赖下一招是否有身位需求。与扇形共享当帧相机，不持有游戏对象。
internal readonly record struct MeleePositionalGuides(
    WorldProjection Projection, Vector3? Player, Vector3? Target, float AttackRadius)
{
    /// <summary>采集当帧范围圈与判定点所需的快照；无可用对象或投影时返回 null。</summary>
    /// <param name="frame">当帧战斗快照。</param>
    /// <param name="style">身位提示与辅助范围外观设置。</param>
    /// <param name="camera">相机投影来源，可为空。</param>
    /// <param name="hint">当帧身位提示，可复用其目标位置与投影。</param>
    internal static MeleePositionalGuides? Capture(in CombatFrame frame, MeleePositionalStyle style,
        IMemApiWorldProjection? camera, MeleePositionalHint? hint)
    {
        if (frame.Encounter.IsPvp == true || frame.Player.IsDead == true)
            return null;

        Vector3? player = null;
        if (style.PlayerPoint.Enabled && (!style.PlayerPointCombatOnly || frame.Encounter.InCombat == true)
            && frame.Player.PositionYalms is { } position && Geometry.IsFinite(position))
            player = position;

        Vector3? target = null;
        var attackRadius = 0f;
        var role = frame.Player.Role ?? JobRole.None;
        var attackRange = JobRangeFacts.AttackRange(role);
        // 未知或非战斗职业没有参考射程，或远程职业已勾选隐藏时，不绘制范围圈。
        if (style.HasRangeRing && attackRange > 0f && !(style.HideRangeRingsForRanged && JobRangeFacts.IsRanged(role)))
        {
            var targetRadius = 0f;
            if (hint is { } current)
                (target, targetRadius) = (current.Center, current.Radius);
            else if (MeleePositionalHint.TryTarget(in frame, out var enemy))
                (target, targetRadius) = (enemy.PositionYalms, enemy.HitboxRadiusYalms.GetValueOrDefault());

            if (target is { } center)
            {
                if (style.RangeRingAtPlayerHeight
                    && frame.Player.PositionYalms is { } playerPosition && Geometry.IsFinite(playerPosition))
                    center = new Vector3(center.X, playerPosition.Y, center.Z);
                target = center;

                // 目标判定半径 + 玩家判定半径 + 职能距离；异常的玩家判定半径按 0 处理。
                var playerRadius = frame.Player.HitboxRadiusYalms is { } hitbox
                    && float.IsFinite(hitbox) && hitbox >= 0f ? hitbox : 0f;
                attackRadius = targetRadius + playerRadius + attackRange;
            }
        }

        if (target is null && player is null)
            return null;

        if (hint is { } shared)
            return new MeleePositionalGuides(shared.Projection, player, target, attackRadius);
        if (camera is null || !camera.TryGetProjection(out var projection))
            return null;

        return new MeleePositionalGuides(projection, player, target, attackRadius);
    }
}
