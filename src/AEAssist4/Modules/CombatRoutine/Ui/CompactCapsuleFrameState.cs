using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Services;
using AEAssist4.Jobs;

namespace AEAssist4.CombatRoutine;

/// <summary>HUD facts sampled before borrowed combat buffers are returned.</summary>
[Service]
public sealed class CompactCapsuleFrameState(
    Configuration configuration,
    IClock clock,
    CombatTimelineService? timeline = null,
    ICombatFrameTargetSelector? selector = null) : ICombatFrameConsumer
{
    internal readonly record struct GaugeReading(string Field, int Value, int Maximum);
    internal readonly record struct Mechanic(TimelineEncounterEvent Event, long RemainingMs);
    internal readonly record struct TargetHints(int ExcludedSecondaries, ulong ForcedTargetId);

    private long? _sampleMs;

    internal CompactCapsuleSettings Fields => configuration.StatusCapsule?.CompactFields ?? CompactCapsuleSettings.Default;
    internal GaugeReading? Gauge { get; private set; }
    internal Mechanic? Next { get; private set; }
    internal TargetHints Targets { get; private set; }
    internal bool IsFresh => _sampleMs is { } sample && clock.ElapsedMs - sample is >= 0 and <= 1500;

    public void OnFrameUnavailable()
    {
        _sampleMs = null;
        Gauge = null;
        Next = null;
        Targets = default;
    }

    public void OnCombatFrame(in CombatFrame frame, bool isCombatPaused, bool isCombatStopped)
    {
        OnFrameUnavailable();
        if (configuration.StatusCapsule is not { Visible: true, Compact: true }
            || frame.Player.ObjectId == 0 || frame.Encounter.IsPvp == true)
            return;

        var fields = Fields;
        _sampleMs = clock.ElapsedMs;
        if (fields.ShowGauge)
            Gauge = ReadGauge(in frame);
        if (frame.Encounter.InCombat != true || frame.Player.IsDead == true)
            return;
        if (fields.ShowNextMechanic && timeline?.Current is { } schedule)
        {
            var phase = isCombatPaused || isCombatStopped ? default : timeline.ObservedPhase;
            Next = NextMechanic(schedule, phase, frame.Encounter.CombatElapsedMs);
        }
        if (fields.ShowTargetHints)
            Targets = ReadTargetHints(in frame, selector);
    }

    internal static GaugeReading? ReadGauge(in CombatFrame frame)
    {
        if (frame.JobGauge is not { } gauge || !gauge.HasSlotForKind || frame.Player.JobId is not { } job
            || JobCatalog.For(job) is not { } definition || definition.GaugeKind != gauge.Kind)
            return null;

        var bounds = definition.Client.GaugeBounds;
        for (var i = 0; i < bounds.Count; i++)
        {
            var bound = bounds[i];
            if (bound.Max <= 1)
                continue;
            long value;
            if (bound.FieldId != SimulatedGaugeFieldId.None && definition.World.TryReadGaugeField(in gauge, bound.FieldId, out var raw))
                value = raw;
            else if (!definition.Client.TryReadTimelineField(in gauge, bound.Field, out value))
                continue;
            if (value >= 0 && value <= bound.Max)
                return new GaugeReading(bound.Field, (int)value, bound.Max);
        }
        return null;
    }

    internal static Mechanic? NextMechanic(TimelineSchedule schedule, TimelinePhaseState phase, long? elapsed)
    {
        Mechanic? next = null;
        Consider(schedule.Events, false);
        if (!string.IsNullOrEmpty(phase.PhaseId) && schedule.PhaseGraph is { } graph)
        {
            for (var i = 0; i < graph.Phases.Count; i++)
            {
                var current = graph.Phases[i];
                if (!string.Equals(current.Id, phase.PhaseId, StringComparison.Ordinal))
                    continue;
                Consider(current.Events, true);
                break;
            }
        }
        return next;

        void Consider(IReadOnlyList<TimelineEncounterEvent> events, bool inPhase)
        {
            for (var i = 0; i < events.Count; i++)
            {
                var candidate = events[i];
                var bound = !string.IsNullOrEmpty(candidate.PhaseId);
                if (bound && !string.Equals(candidate.PhaseId, phase.PhaseId, StringComparison.Ordinal))
                    continue;
                var now = inPhase || bound ? phase.PhaseElapsedMs : elapsed;
                if (now is not >= 0 || candidate.OffsetMs <= now.Value)
                    continue;
                var remaining = candidate.OffsetMs - now.Value;
                if (!next.HasValue || remaining < next.Value.RemainingMs)
                    next = new Mechanic(candidate, remaining);
            }
        }
    }

    internal static TargetHints ReadTargetHints(in CombatFrame frame, ICombatFrameTargetSelector? selector)
    {
        var current = frame.CurrentTarget.ObjectId.GetValueOrDefault();
        var pending = selector?.PendingForcedTargetId ?? 0;
        var forced = 0UL;
        var excluded = 0;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.IsHostile != true || entity.ObjectId == 0 || entity.ObjectId == current
                || entity.IsDead == true || entity.IsTargetable == false || entity.CurrentHp == 0)
                continue;
            if (entity.IsInvincible || selector?.IsDamageExcluded(in frame, in entity) == true)
                excluded++;
            else if (entity.ObjectId == pending && entity.IsDead == false && entity.IsTargetable == true && entity.CurrentHp != 1)
                forced = pending;
        }
        return new TargetHints(excluded, forced);
    }
}
