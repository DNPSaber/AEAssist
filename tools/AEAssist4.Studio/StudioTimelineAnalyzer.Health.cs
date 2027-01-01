using AEAssist4.CombatReplay;

namespace AEAssist4.Studio;

/// <summary>Only attribute HP changes across continuous live observations of the same phase.</summary>
internal static partial class StudioTimelineAnalyzer
{
    private const long SnapshotToleranceMs = 1500;
    private readonly record struct HealthSample(long AtMs, long Hp, long SinceMs);
    private readonly record struct HealthDrop(long Actor, long Amount, long SinceMs);

    private static Hit DirectHit(ReplayTimelineEvent e, ReplayActorTrack player, Dictionary<long, long>? peaks)
    {
        if (e.TargetMaxHp is > 0 and var targetMax)
            return new(e, player.ActorId, e.Amount, targetMax, "damage");
        if (peaks != null)
        {
            if (player.RecordedMaxHp is > 0 and var recorded)
                return new(e, player.ActorId, e.Amount, recorded, "damage");
            if (peaks[player.ActorId] is > 0 and var peak)
                return new(e, player.ActorId, e.Amount, peak, "damage-peak");
        }
        return new(e, player.ActorId, e.Amount, player.MaxHp, "damage");
    }

    private static void AddHealthDeltas(
        ReplayTimelineEvent[] actions, Dictionary<long, ReplayActorTrack> players, StudioDraftPhase[] phases,
        Dictionary<(long Source, uint Action), List<ReplayTimelineEvent>> casts, List<Hit> hits,
        Dictionary<long, long> peaks)
    {
        var effects = actions.Where(e => e.Kind is ReplayTimelineEventKind.ActionEffect or ReplayTimelineEventKind.Damage)
            .ToArray();
        if (effects.Length == 0 || phases.Length == 0)
            return;

        var snapshots = players.Values.SelectMany(actor => actor.Waypoints.Where(w => w.CurrentHp.HasValue)
                .Select(w => (Actor: actor, w.AtMs, Hp: w.CurrentHp!.Value)))
            .OrderBy(s => s.AtMs).GroupBy(s => s.AtMs);
        var samples = new Dictionary<long, HealthSample>();
        var used = new HashSet<int>();
        var quorum = Math.Max(2, (players.Count + 1) / 2);
        var phase = 0;
        var cursor = 0;
        var end = 0;
        var lastSnapshot = -1L;
        foreach (var snapshot in snapshots)
        {
            var at = snapshot.Key;
            while (phase + 1 < phases.Length && phases[phase + 1].AtMs <= at)
                phase++;
            var phaseStart = phases[phase].AtMs;
            var drops = new List<HealthDrop>();
            foreach (var (actor, _, hp) in snapshot.DistinctBy(s => s.Actor.ActorId))
            {
                var id = actor.ActorId;
                if (hp <= 0 || !actor.IsPresentAt(at))
                {
                    samples.Remove(id);
                    continue;
                }

                var since = at;
                if (samples.TryGetValue(id, out var prior) && prior.AtMs == lastSnapshot
                    && prior.AtMs >= phaseStart && at - prior.AtMs <= SnapshotToleranceMs
                    && !(actor.DeathAtMs > prior.AtMs && actor.DeathAtMs <= at))
                {
                    since = prior.SinceMs;
                    if (prior.Hp > hp)
                        drops.Add(new HealthDrop(id, prior.Hp - hp, since));
                }
                samples[id] = new HealthSample(at, hp, since);
            }

            var before = lastSnapshot;
            lastSnapshot = at;
            if (drops.Count == 0)
                continue;

            while (cursor < effects.Length && effects[cursor].AtMs < Math.Max(phaseStart, at - SnapshotToleranceMs))
                cursor++;
            end = Math.Max(end, cursor);
            while (end < effects.Length && effects[end].AtMs <= at)
                end++;
            var recent = effects[cursor..end];
            if (drops.Count >= quorum)
            {
                // Some logs only expose one target and deliver party HP changes after the effect.
                var candidates = recent.Where(e => (e.TargetActorId.HasValue && players.ContainsKey(e.TargetActorId.Value))
                    || HasCast(e, phaseStart)).ToArray();
                if (candidates.Length == 0 || candidates.Any(e => e.Amount > 0 || used.Contains(e.Sequence))
                    || candidates.DistinctBy(e => (e.SourceActorId, e.ActionId, e.AtMs)).Count() != 1)
                    continue;

                var effect = candidates[0];
                if (!HasCast(effect, phaseStart) || drops.Any(d => d.SinceMs > effect.AtMs))
                    continue;
                foreach (var drop in drops)
                    Estimate(effect, drop, true);
            }
            else
            {
                foreach (var drop in drops)
                {
                    var targeted = recent.Where(e => e.TargetActorId == drop.Actor && e.AtMs > before).ToArray();
                    if (targeted.Length == 1 && targeted[0].Amount <= 0 && !used.Contains(targeted[0].Sequence))
                        Estimate(targeted[0], drop, false);
                }
            }
        }

        bool HasCast(ReplayTimelineEvent e, long start) =>
            casts.TryGetValue((e.SourceActorId, e.ActionId), out var observed)
            && observed.Any(c => c.AtMs >= start && c.AtMs <= e.AtMs
                && e.AtMs - c.AtMs <= Math.Clamp(c.CastDurationMs ?? 0, 0, 180_000) + 2500);

        void Estimate(ReplayTimelineEvent e, HealthDrop drop, bool party)
        {
            var explicitMax = e.TargetActorId == drop.Actor && e.TargetMaxHp is > 0
                ? e.TargetMaxHp : players[drop.Actor].RecordedMaxHp;
            var evidence = (party ? "party-hp-" : "hp-") + (explicitMax.HasValue ? "delta" : "peak");
            hits.Add(new Hit(e, drop.Actor, drop.Amount, explicitMax ?? peaks[drop.Actor], evidence));
            used.Add(e.Sequence);
        }
    }
}
