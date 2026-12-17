using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.CombatRoutine;

// 范围圈与判定点不依赖下一招是否有身位需求。与扇形共享当帧相机，不持有游戏对象。
internal readonly record struct MeleePositionalGuides(
    WorldProjection Projection, Vector3? Player, Vector3? Target, float Radius)
{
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
        var radius = 0f;
        if (style.HasRangeRing)
        {
            if (hint is { } current)
                (target, radius) = (current.Center, current.Radius);
            else if (MeleePositionalHint.TryTarget(in frame, out var enemy))
                (target, radius) = (enemy.PositionYalms, enemy.HitboxRadiusYalms.GetValueOrDefault());
        }

        if (target is null && player is null)
            return null;

        WorldProjection projection;
        if (hint is { } shared)
            projection = shared.Projection;
        else if (camera is null || !camera.TryGetProjection(out projection))
            return null;

        return new MeleePositionalGuides(projection, player, target, radius);
    }
}
