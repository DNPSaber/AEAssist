using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;

namespace AEAssist4.Mechanics;

/// <summary>Compact diagnostic record for an unplanned local player hit.</summary>
public readonly record struct UnplannedHitRecord(
    long SampledAtMs,
    uint ActionId,
    ulong SourceEntityId,
    long Damage,
    float PlayerX,
    float PlayerZ,
    string Hint);

/// <summary>
/// Tracks unplanned local player damage events on edge, retains a fixed-size ring buffer
/// for the debug UI / RPC endpoint, and records structured <c>trust.hit.unplanned</c> entries
/// into <see cref="CombatLog"/> for post-pull review.
/// </summary>
public sealed class MechanicsUnplannedHitTracker
{
    /// <summary>Maximum recent records stored in memory.</summary>
    public const int RingCapacity = 16;

    private readonly UnplannedHitRecord[] _recent = new UnplannedHitRecord[RingCapacity];
    private int _writeIndex;
    private int _count;
    private int _totalCount;
    private ulong _lastSeq;

    /// <summary>Total unplanned hits observed since startup or last history clear.</summary>
    public int TotalHitCount => _totalCount;

    /// <summary>Number of entries currently held in the ring buffer.</summary>
    public int RecentCount => _count;

    /// <summary>Resets event sequence cursor on zone change or wipe (keeps recent ring history for post-pull review).</summary>
    public void Reset() => _lastSeq = 0;

    /// <summary>Clears the in-memory ring buffer and total counter (e.g. from the debug UI button).</summary>
    public void ClearHistory()
    {
        Array.Clear(_recent);
        _writeIndex = 0;
        _count = 0;
        _totalCount = 0;
    }

    /// <summary>Copies recent unplanned hits newest-first into <paramref name="destination"/> (zero allocation).</summary>
    public int CopyRecent(Span<UnplannedHitRecord> destination)
    {
        var n = Math.Min(_count, destination.Length);
        for (var i = 0; i < n; i++)
        {
            var idx = (_writeIndex - 1 - i + RingCapacity) % RingCapacity;
            destination[i] = _recent[idx];
        }

        return n;
    }

    /// <summary>Inspects frame events for unexpected player hits when the solver reported safe.</summary>
    public void ObserveFrame(in CombatFrame frame, bool playerThoughtSafe, string? mechanicHint = null)
    {
        if (!playerThoughtSafe)
            return;

        var playerId = frame.Player.ObjectId;
        var hint = string.IsNullOrEmpty(mechanicHint) ? "solver_reported_safe" : mechanicHint;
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
            _recent[_writeIndex] = new UnplannedHitRecord(
                frame.Header.SampledAtMs,
                ev.ActionId,
                ev.ActorObjectId,
                ev.AuxiliaryValue,
                pos.X,
                pos.Z,
                hint);
            _writeIndex = (_writeIndex + 1) % RingCapacity;
            if (_count < RingCapacity)
                _count++;
            _totalCount++;

            CombatLog.TrustHitUnplanned(
                ev.ActionId,
                actionName: null,
                ev.ActorObjectId,
                sourceDataId: 0u,
                ev.AuxiliaryValue,
                mechanicHint: hint,
                pos.X,
                pos.Z,
                src: nameof(MechanicsUnplannedHitTracker));
        }
    }
}
