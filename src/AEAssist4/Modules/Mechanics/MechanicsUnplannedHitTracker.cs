using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;

namespace AEAssist4.Mechanics;

/// <summary>
/// Tracks unplanned local player damage events on edge and records structured
/// <c>trust.hit.unplanned</c> entries into <see cref="CombatLog"/> for post-pull review.
/// </summary>
public sealed class MechanicsUnplannedHitTracker
{
    private ulong _lastSeq;

    /// <summary>Resets cursor on zone change or wipe.</summary>
    public void Reset() => _lastSeq = 0;

    /// <summary>Inspects frame events for unexpected player hits when the solver reported safe.</summary>
    public void ObserveFrame(in CombatFrame frame, bool playerThoughtSafe)
    {
        if (!playerThoughtSafe)
            return;

        var playerId = frame.Player.ObjectId;
        var events = frame.Events.Events.Span;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            if (ev.SourceSequence != 0 && ev.SourceSequence <= _lastSeq)
                continue;
            if (ev.SourceSequence > _lastSeq)
                _lastSeq = ev.SourceSequence;

            if (ev.Kind != CombatEventKind.ActionEffect
                || ev.TargetObjectId != playerId
                || ev.AuxiliaryValue <= 0)
            {
                continue;
            }

            var pos = frame.Player.PositionYalms ?? default;
            CombatLog.TrustHitUnplanned(
                ev.ActionId,
                actionName: null,
                ev.ActorObjectId,
                sourceDataId: 0u,
                ev.AuxiliaryValue,
                mechanicHint: "solver_reported_safe",
                pos.X,
                pos.Z,
                src: nameof(MechanicsUnplannedHitTracker));
        }
    }
}
