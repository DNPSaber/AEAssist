using AEAssist4.CombatReplay;
using AEAssist4.CombatReplay.Data;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Studio;

/// <summary>Samples recorded positions without requiring a matching strategy, ACR or encounter module.</summary>
internal static class StudioReplayTape
{
    public sealed record Frame(long AtMs, float ClientX, float ClientZ, float ClientFacingRad,
        IReadOnlyList<ReplayActorFramePose> Actors);

    public sealed record Bar(long StartMs, long EndMs);
    public sealed record Trace(long DurationMs, string? PartyPosition, List<Frame> Frames,
        List<Bar> PhaseTrack, List<Bar> CastTrack, List<Bar> DamageTrack);

    public static Trace Build(ReplayFightTimeline tape, string? requestedPosition)
    {
        if (tape.DurationMs is <= 0 or > 7_200_000)
            throw new InvalidDataException("Preview needs a recording between 1 ms and two hours.");
        var actors = tape.Actors.Where(a => a.Waypoints.Count > 0).OrderBy(a => a.Kind).ToArray();
        var players = actors.Where(a => a.Kind == ReplayEntityKind.Player).ToArray();
        var position = ReplayInputLoader.ParsePartyPosition(requestedPosition);
        var player = players.FirstOrDefault(a => a.PartyPosition == position) ?? players.FirstOrDefault();

        var phaseTrack = new List<Bar>();
        var phases = EncounterTapeBuilder.ResolvePhaseMarkers(tape);
        for (var i = 0; i < phases.Count; i++)
            phaseTrack.Add(new Bar(phases[i].AtMs, i + 1 < phases.Count ? phases[i + 1].AtMs : tape.DurationMs));

        var castTrack = tape.BuildHostileCastTrack().Where(c => c.Event.AtMs >= 0 && c.EndMs > c.Event.AtMs)
            .Select(c => new Bar(c.Event.AtMs, c.EndMs)).ToList();
        var damageTrack = new List<Bar>();
        var playerIds = tape.Actors.Where(a => a.Kind == ReplayEntityKind.Player).Select(a => a.ActorId).ToHashSet();
        foreach (var e in tape.HostileEvents())
        {
            if (e.AtMs < 0)
                continue;
            if (e.Kind == ReplayTimelineEventKind.Damage && e.Amount > 0 && e.TargetActorId is { } id && playerIds.Contains(id))
                damageTrack.Add(new Bar(e.AtMs, e.AtMs + 100L));
        }

        var frames = new List<Frame>();
        var trace = new Trace(tape.DurationMs, player?.PartyPosition.ToString(), frames, phaseTrack, castTrack, damageTrack);
        if (player == null)
            return trace;
        var step = Math.Max(250L, (tape.DurationMs + 3599L) / 3600L);
        for (var time = 0L; ; time = Math.Min(tape.DurationMs, time + step))
        {
            player.SamplePoseAt(time, out var point, out var facing, out _, out _);
            var poses = new List<ReplayActorFramePose>(Math.Min(actors.Length, 32));
            foreach (var actor in actors)
            {
                if (actor == player || !actor.IsPresentAt(time))
                    continue;
                actor.SamplePoseAt(time, out var actorPoint, out var rotation, out _, out _);
                var party = actor.PartyPosition == PartyPosition.None ? null : actor.PartyPosition.ToString();
                poses.Add(new ReplayActorFramePose(actor.ActorId, actor.Kind.ToString(), party, actorPoint.X,
                    actorPoint.Y, rotation, actor.DeathAtMs == null || actor.DeathAtMs > time));
                if (poses.Count == 32)
                    break;
            }
            frames.Add(new Frame(time, point.X, point.Y, facing, poses));
            if (time == tape.DurationMs)
                return trace;
        }
    }
}
