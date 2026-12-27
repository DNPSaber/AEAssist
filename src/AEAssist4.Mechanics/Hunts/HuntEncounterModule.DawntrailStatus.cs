namespace AEAssist4.Mechanics;

public sealed partial class HuntEncounterModule
{
    private sealed class Magnetism(HuntEncounterModule module) : DawntrailSequence(module, 39109, 39110, 39111, 39112, 39113, 39114)
    {
        private uint _charge;
        private float _at;

        public override void Reset()
        {
            base.Reset();
            _charge = 0;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is >= 39109 and <= 39112)
            {
                _charge = cast.ActionId;
                _at = Begin(caster, cast, nowSec, 6);
                if (_charge is 39109 or 39111)
                    Add(39113, HazardShape.Circle, caster.PosXZ, _at + 2.5f, 20);
                else
                    Add(39114, HazardShape.Donut, caster.PosXZ, _at + 2.5f, 60, 8);
            }
            else if (cast.ActionId == 39113)
                Observe(caster, cast, nowSec, 1, HazardShape.Circle, 20);
            else if (cast.ActionId == 39114)
                Observe(caster, cast, nowSec, 1, HazardShape.Donut, 60, 8);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            base.OnEventCast(caster, cast, nowSec);
            if (caster.EntityId == SourceId && cast.ActionId == _charge)
                _charge = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            base.Emit(world, sink);
            if (Count == 0 || _charge == 0 || world.NowSec > _at)
                return;
            var positive = world.HasStatus(world.Player.EntityId, 4071);
            if (!positive && !world.HasStatus(world.Player.EntityId, 4072))
                return;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback, SourceEntityId = SourceId, ActionId = _charge,
                OriginXZ = Wave(0).OriginXZ, IsRadial = true, ImmuneCanNegate = true,
                DistanceYalms = positive == (_charge <= 39110) ? 10 : -10,
                StartSec = world.NowSec, EndSec = _at, TargetPartyMask = PartyBitMask.All8
            });
        }
    }

    private sealed class TemperatureChange(HuntEncounterModule module, uint heat = 0, uint cold = 0) : EncounterComponent(module)
    {
        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var player = world.Player.EntityId;
            if (!world.Player.IsAlive)
                return;
            var hot = world.TryGetStatus(player, 960, out var status)
                || heat != 0 && world.TryGetStatus(player, heat, out status) && status.RemainingSec <= 0.35f;
            if (!hot && (cold == 0 || !(world.TryGetStatus(player, 2540, out status)
                || world.TryGetStatus(player, cold, out status) && status.RemainingSec <= 0.35f)))
                return;
            if (status.RemainingSec <= 0)
                return;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = hot ? KinematicsKind.Pyretic : KinematicsKind.Freezing,
                SourceEntityId = status.SourceEntityId, OriginXZ = world.Player.PosXZ,
                StartSec = world.NowSec, EndSec = world.NowSec + status.RemainingSec,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
            });
        }
    }
}
