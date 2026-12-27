namespace AEAssist4.Mechanics;

public sealed partial class HuntEncounterModule
{
    private abstract class MarchSequence(HuntEncounterModule module, params uint[] actions) : DawntrailSequence(module, actions)
    {
        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            base.Emit(world, sink);
            if (Count == 0 || !world.Player.IsAlive)
                return;
            foreach (ref readonly var status in world.Statuses)
            {
                if (status.TargetEntityId != world.Player.EntityId || status.StatusId is < 2161 or > 2164
                    || status.RemainingSec is <= 0 or > 5)
                    continue;
                var offset = status.StatusId switch
                {
                    2161 => 0f, 2162 => MathF.PI, 2163 => QuarterTurn, _ => -QuarterTurn
                };
                const float distance = 18f;
                var initial = world.Player.FacingRad + offset;
                var direction = initial;
                var best = float.NegativeInfinity;
                var first = Wave(0).ToPrimitive();
                var second = Count > 1 ? Wave(1).ToPrimitive() : default;
                // Prefer a small turn once both snapshots have enough clearance.
                for (var i = 0; i < 32; i++)
                {
                    var angle = initial + (i <= 16 ? i : i - 32) * MathF.Tau / 32;
                    var landing = world.Player.PosXZ + MechanicsMath.DirectionFromFacing(angle) * distance;
                    var clearance = first.SignedDistance(landing);
                    if (Count > 1)
                        clearance = MathF.Min(clearance, second.SignedDistance(landing));
                    var score = MathF.Min(2f, clearance) - MathF.Abs(angle - initial) * 0.05f;
                    if (score > best)
                    {
                        best = score;
                        direction = angle;
                    }
                }
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.ForcedMarch, SourceEntityId = SourceId, ActionId = Wave(0).ActionId,
                    OriginXZ = world.Player.PosXZ, DistanceYalms = distance,
                    DirectionRad = MechanicsMath.NormalizeSignedAngle(direction - offset),
                    StartSec = world.NowSec, EndSec = world.NowSec + status.RemainingSec,
                    TargetPartyMask = PartyBitMask.All8
                });
                return;
            }
        }
    }

    private sealed class SlipperyScatterscourge(HuntEncounterModule module) : MarchSequence(module, 38648, 39559, 38650)
    {
        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 38648)
            {
                var at = Begin(caster, cast, nowSec, 5);
                var destination = caster.PosXZ + MechanicsMath.DirectionFromFacing(cast.RotationRad) * 20;
                Add(39559, HazardShape.Rect, caster.PosXZ, at + 0.2f, 20, 5, cast.RotationRad);
                Add(38650, HazardShape.Donut, destination, at + 2.8f, 40, 10);
            }
            else if (cast.ActionId == 38650)
                Observe(caster, cast, nowSec, 1.5f, HazardShape.Donut, 40, 10);
        }
    }

    private sealed class ResonantBuzz(HuntEncounterModule module) : MarchSequence(module, 39482, 39483)
    {
        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (39482 or 39483))
                return;
            var at = Begin(caster, cast, nowSec, 4) + 0.8f;
            if (cast.ActionId == 39482)
                Add(cast.ActionId, HazardShape.Circle, caster.PosXZ, at, 12);
            else
                Add(cast.ActionId, HazardShape.Donut, caster.PosXZ, at, 40, 10);
        }

        // Damage follows the cast and resolves on status loss.
        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec) { }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.EntityId == SourceId && Count > 0
                && (status.StatusId, Wave(0).ActionId) is (4147, 39482) or (4148, 39483))
                Reset();
        }
    }

    private sealed class AbyssalSmog(HuntEncounterModule module)
        : MarchSequence(module, 39778, 39779, 39773, 39828, 39780, 39781)
    {
        private uint _stored;

        public override void Reset()
        {
            base.Reset();
            _stored = 0;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is 39778 or 39779)
            {
                Begin(caster, cast, nowSec, 4);
                _stored = cast.ActionId == 39778 ? 39780u : 39781u;
            }
            else if (cast.ActionId is 39773 or 39828)
            {
                var at = Begin(caster, cast, nowSec, cast.ActionId == 39773 ? 8 : 10);
                Add(cast.ActionId, HazardShape.Cone, caster.PosXZ, at, 40, QuarterTurn, cast.RotationRad);
                if (_stored == 39780)
                    Add(_stored, HazardShape.Circle, caster.PosXZ, at + 2.2f, 12);
                else if (_stored == 39781)
                    Add(_stored, HazardShape.Donut, caster.PosXZ, at + 2.2f, 40, 8);
                _stored = 0;
            }
        }
    }
}
