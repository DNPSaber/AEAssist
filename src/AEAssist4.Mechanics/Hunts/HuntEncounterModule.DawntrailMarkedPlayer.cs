using System.Numerics;

namespace AEAssist4.Mechanics;

public sealed partial class HuntEncounterModule
{
    private sealed class MarkedPlayer(HuntEncounterModule module, uint icon, uint action, uint alternate = 0)
        : EncounterComponent(module)
    {
        private uint _active;
        private ulong _source;
        private float _end;
        private ulong _target;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(icon);
            sink.RegisterOwnedActionId(action);
            if (alternate != 0)
                sink.RegisterOwnedActionId(alternate);
        }

        public override void Reset()
        {
            _active = 0;
            _source = 0;
            _end = 0;
            _target = 0;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 0 || cast.ActionId != action && cast.ActionId != alternate)
                return;
            _source = caster.EntityId;
            _active = cast.ActionId;
            _end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5;
            _target = cast.TargetEntityId != 0 ? cast.TargetEntityId : caster.CastTargetId;
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == icon && _source != 0 && _target == 0)
                _target = targetEntityId != 0 ? targetEntityId : actor.EntityId;
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            if (_source == actor.EntityId || _target == actor.EntityId)
                Reset();
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => OnActorDeath(actor, nowSec);

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_source == caster.EntityId && _active == cast.ActionId)
                Reset();
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
            OnCastFinished(caster, cast, nowSec);

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
            OnCastFinished(caster, cast, nowSec);

        public override void Update(in EncounterWorldView world)
        {
            if (_source != 0 && world.NowSec > _end)
                Reset();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_target == 0 || _target == world.Player.EntityId || world.NowSec > _end
                || !world.TryFindActor(_target, out var target) || !target.IsAlive)
                return;
            if (_active is 38515 or 39668)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Gaze, OriginXZ = target.PosXZ, SourceEntityId = target.EntityId,
                    ActionId = _active, ExtraParam = _active == 39668 ? 1 : 0, TargetPartyMask = PartyBitMask.All8,
                    StartSec = world.NowSec, EndSec = _end
                });
                return;
            }
            if (!world.TryFindActor(_source, out var source) || !source.IsAlive)
                return;
            var length = Vector2.Distance(source.PosXZ, target.PosXZ);
            if (length <= 0.01f)
                return;
            sink.SubmitHazard(HazardSpec.Rect(source.PosXZ, MechanicsMath.FacingBetween(source.PosXZ, target.PosXZ),
                length, 3, MathF.Max(world.NowSec, _end - 0.35f), _end, certainty: HazardCertainty.AllyOwnedDynamic,
                ownerEntityId: target.EntityId, id: _active, actionId: _active));
        }
    }
}
