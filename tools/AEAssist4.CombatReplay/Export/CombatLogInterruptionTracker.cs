namespace AEAssist4.CombatReplay;

/// <summary>Merge local cast cancellation reports from the scheduler and encounter log.</summary>
public sealed class CombatLogInterruptionTracker
{
    private readonly Dictionary<long, long> _lastByAction = [];

    public bool TryRecord(string name, long time, long actionId, string? kind, long actorId, long? selfActorId)
    {
        if (name == "enc.event")
        {
            if (kind != "CastCancelled" || actorId == 0 || actorId != selfActorId)
                return false;
        }
        else if (name is not ("sched.cast.cancel" or "cast_interrupted"))
            return false;

        if (_lastByAction.TryGetValue(actionId, out var previous) && time - previous is >= 0 and <= 500)
            return false;
        _lastByAction[actionId] = time;
        return true;
    }
}
