using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;

namespace AEAssist4.Simulation;

/// <summary>范围伤害和范围状态共用的命中判定。</summary>
public sealed partial class SimulatedCombatWorld
{
    private bool IsAoeSplashTarget(in SimulatedActionSpec spec, ulong mainTarget, in EntitySnapshot entity,
        bool excludeMainTarget = true)
    {
        if (spec.AoeRadiusYalms <= 0 || (excludeMainTarget && entity.ObjectId == mainTarget)
            || entity is not { Category: CombatEntityCategory.Hostile, IsHostile: true, IsTargetable: true, IsDead: false })
            return false;

        var origin = _player.PositionYalms;
        if (!spec.AoeFromSelf)
        {
            if (!TryGetEntity(mainTarget, out var main) || main.Snapshot.PositionYalms is not { } position)
                return false;
            origin = position;
        }

        if (spec.AoeConeHalfAngleRadians <= 0 && spec.AoeLineHalfWidthYalms <= 0)
            return new AoeCircle(origin, spec.AoeRadiusYalms).Contains(entity);

        var direction = origin - _player.PositionYalms;
        var facing = direction.X != 0 || direction.Z != 0
            ? MathF.Atan2(direction.X, direction.Z) : _player.FacingRadians;
        if (spec.AoeLineHalfWidthYalms > 0)
            return new AoeRect(_player.PositionYalms, facing, spec.AoeRadiusYalms, spec.AoeLineHalfWidthYalms).Contains(entity);
        return new AoeCone(_player.PositionYalms, facing, spec.AoeRadiusYalms, spec.AoeConeHalfAngleRadians).Contains(entity);
    }

    private int CopyActionStatusHosts(in SimulatedActionSpec spec, in SimulatedAppliedStatus status,
        ulong mainTarget, Span<ulong> hosts)
    {
        hosts[0] = status.Side == SimulatedStatusSide.Self ? _player.ObjectId : mainTarget;
        if (status.Side == SimulatedStatusSide.Self || !spec.AoeAppliesTargetStatuses)
            return 1;

        var count = spec.AoeFromSelf ? 0 : 1;
        for (var index = 0; index < _entityCount; index++)
        {
            var entity = _entities[index].Snapshot;
            if (IsAoeSplashTarget(spec, mainTarget, entity, excludeMainTarget: !spec.AoeFromSelf)
                && (status.Potency <= 0 || !IsDotBlacklisted(entity.ObjectId)))
                hosts[count++] = entity.ObjectId;
        }
        return count;
    }
}
