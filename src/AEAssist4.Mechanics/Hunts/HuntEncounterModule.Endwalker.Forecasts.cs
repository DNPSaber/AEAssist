using System.Numerics;

namespace AEAssist4.Mechanics;

public sealed partial class HuntEncounterModule
{
    private abstract class EndwalkerForecast(HuntEncounterModule module, params uint[] ids) : HuntSequence(module, ids)
    {
        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (caster.EntityId == SourceId && Count > 0 && Wave(0).ActionId == cast.ActionId)
                Advance(nowSec);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
            OnCastFinished(in caster, in cast, nowSec);

        protected void FollowCaster(in EncounterWorldView world, bool face = false)
        {
            if (Count == 0 || !world.TryFindActor(SourceId, out var actor))
                return;
            ref var hit = ref Wave(0);
            hit = hit with { OriginXZ = actor.PosXZ, FacingRad = face ? actor.FacingRad : hit.FacingRad };
        }
    }

    private sealed class Leafstorm(HuntEncounterModule module) : EndwalkerForecast(module, 27708, 27709, 27711)
    {
        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 27708)
            {
                var at = Begin(in caster, in cast, nowSec, 6);
                Add(27708, HazardShape.Circle, caster.PosXZ, at, 10);
                Add(27709, HazardShape.Cone, caster.PosXZ, at + 3.6f, 40, MathF.PI / 2, cast.RotationRad);
            }
            else if (cast.ActionId == 27709)
                Add(27709, HazardShape.Cone, caster.PosXZ, Begin(in caster, in cast, nowSec, 1), 40, MathF.PI / 2, cast.RotationRad);
        }

        public override void Update(in EncounterWorldView world)
        {
            base.Update(in world);
            FollowCaster(in world, face: Count > 0 && !world.PrimaryBoss.IsCasting);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            base.Emit(in world, sink);
            var boss = world.PrimaryBoss;
            if (!world.HasPrimaryBoss || boss.IsDead || boss.IsCasting || boss.TargetId == 0 ||
                boss.TargetId == world.Player.EntityId || Count != 0)
                return;
            var direction = world.TryFindActor(boss.TargetId, out var target)
                ? MechanicsMath.FacingBetween(boss.PosXZ, target.PosXZ) : boss.FacingRad;
            sink.SubmitHazard(HazardSpec.Cone(boss.PosXZ, direction, 12, MathF.PI / 3, world.NowSec, world.NowSec + 1.5f,
                ownerEntityId: boss.EntityId, id: 27711, actionId: 27711));
        }
    }

    private sealed class Divebomb(HuntEncounterModule module) : EndwalkerForecast(module, 27373)
    {
        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 27373)
                Add(27373, HazardShape.Rect, cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    Begin(in caster, in cast, nowSec, 5), 30, 5.5f, cast.RotationRad);
        }

        public override void Update(in EncounterWorldView world)
        {
            base.Update(in world);
            if (Count > 0 && world.TryFindActor(SourceId, out var caster))
                Wave(0) = Wave(0) with { FacingRad = caster.FacingRad };
        }
    }

    private sealed class BallisticMissile(HuntEncounterModule module) : EndwalkerForecast(module, 27517, 27518, 27299, 27300)
    {
        private ulong _target;
        private bool _hasOrigin;

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (27517 or 27518 or 27299 or 27300))
                return;
            var warning = cast.ActionId is 27517 or 27518;
            var donut = cast.ActionId is 27518 or 27300;
            var origin = cast.HasLocation ? cast.LocationXZ : Count > 0 ? Wave(0).OriginXZ : caster.PosXZ;
            _hasOrigin = !warning && (cast.HasLocation || Count > 0 && _hasOrigin);
            _target = warning ? cast.TargetEntityId : 0;
            var end = Begin(in caster, in cast, nowSec, warning ? 6.5f : 3.5f);
            Add(donut ? 27300u : 27299u, donut ? HazardShape.Donut : HazardShape.Circle,
                origin, warning ? end + 3.5f : end, donut ? 20 : 6, donut ? 6 : 0);
        }

        public override void Update(in EncounterWorldView world)
        {
            base.Update(in world);
            if (_target != 0 && Count > 0 && world.TryFindActor(_target, out var player))
            {
                _hasOrigin = true;
                Wave(0) = Wave(0) with { OriginXZ = player.PosXZ };
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is 27517 or 27518)
                _target = 0;
            base.OnCastFinished(in caster, in cast, nowSec);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_hasOrigin)
                base.Emit(in world, sink);
        }
    }

    private sealed class PrincessThrenody(HuntEncounterModule module) : EndwalkerForecast(module, 27318, 27319, 27320, 27634)
    {
        private uint _bearing;
        private float _facing;
        private bool _preview;

        public override void Reset()
        {
            base.Reset();
            _bearing = 0;
            _preview = false;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.DataId == 0x360B && status.StatusId is 2840 or 2841 or 2842 or 2958)
                _bearing = status.StatusId;
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.DataId == 0x360B && _bearing == status.StatusId)
                _bearing = 0;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 27634)
                _bearing = 0;
            base.OnEventCast(in caster, in cast, nowSec);
        }

        private float Bearing() => MechanicsMath.NormalizeSignedAngle(_facing + (_bearing switch
        {
            2840 => -MathF.PI / 2,
            2841 => MathF.PI / 2,
            2842 => MathF.PI,
            _ => 0f
        }));

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (27318 or 27319))
                return;
            _facing = cast.RotationRad;
            _preview = cast.ActionId == 27318;
            var at = Begin(in caster, in cast, nowSec, _preview ? 4 : 1);
            Add(27319, HazardShape.Cone, caster.PosXZ, _preview ? at + 2 : at, 40, MathF.PI / 3, _preview ? Bearing() : _facing);
        }

        public override void Update(in EncounterWorldView world)
        {
            base.Update(in world);
            if (Count == 0 || !_preview)
                return;
            FollowCaster(in world);
            foreach (var status in world.Statuses)
                if (status.TargetEntityId == SourceId && status.StatusId is 2840 or 2841 or 2842 or 2958)
                {
                    _bearing = status.StatusId;
                    Wave(0) = Wave(0) with { FacingRad = Bearing() };
                    break;
                }
        }
    }

    private sealed class ElementalAspect(HuntEncounterModule module) : EndwalkerForecast(module, 27354, 27355, 27356, 27358, 27359, 27360)
    {
        private bool _preview;

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (27354 or 27355 or 27356 or 27358 or 27359 or 27360))
                return;
            _preview = cast.ActionId <= 27356;
            var at = Begin(in caster, in cast, nowSec, _preview ? 3 : 1);
            if (_preview)
                at = nowSec + 10.4f;
            if (cast.ActionId is 27354 or 27360)
                Add(27360, HazardShape.Cone, caster.PosXZ, at, 30, 3 * MathF.PI / 4, cast.RotationRad);
            else if (cast.ActionId is 27355 or 27358)
                Add(27358, HazardShape.Donut, caster.PosXZ, at, 40, 10);
            else
                Add(27359, HazardShape.Circle, caster.PosXZ, at, 22);
        }

        public override void Update(in EncounterWorldView world)
        {
            base.Update(in world);
            if (_preview)
                FollowCaster(in world, !world.PrimaryBoss.IsCasting);
        }
    }

    private sealed class MiniLight(HuntEncounterModule module) : EndwalkerForecast(module, 27230, 27231, 27232)
    {
        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is 27230 or 27231)
            {
                var preview = cast.ActionId == 27230;
                var end = Begin(in caster, in cast, nowSec, preview ? 5 : 6);
                Add(27231, HazardShape.Circle, caster.PosXZ, preview ? end + 12.1f : end, 18);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            base.Update(in world);
            FollowCaster(in world);
        }
    }

    private sealed class LeapingPyric(HuntEncounterModule module) : EndwalkerForecast(module, 27341, 27342, 27346, 27347)
    {
        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (27341 or 27342 or 27346 or 27347))
                return;
            var leap = cast.ActionId is 27341 or 27342;
            var donut = cast.ActionId is 27341 or 27346;
            var end = Begin(in caster, in cast, nowSec, leap ? 6 : 1);
            if (leap && !cast.HasLocation)
                return;
            Add(donut ? 27346u : 27347u, donut ? HazardShape.Donut : HazardShape.Circle,
                cast.HasLocation ? cast.LocationXZ : caster.PosXZ, leap ? end + 5 : end, donut ? 40 : 10, donut ? 5 : 0);
        }
    }

    private sealed class VanishingRay(HuntEncounterModule module) : EndwalkerForecast(module, 27333, 27516, 27519)
    {
        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 27333)
            {
                Start(caster.EntityId);
                Add(27516, HazardShape.Rect, caster.PosXZ, nowSec + 4, 50, 4, caster.FacingRad);
            }
            else if (cast.ActionId is 27516 or 27519)
                Reset();
        }

        public override void Update(in EncounterWorldView world)
        {
            base.Update(in world);
            FollowCaster(in world, true);
        }
    }
}
