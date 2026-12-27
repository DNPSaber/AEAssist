using System.Numerics;

namespace AEAssist4.Mechanics;

public sealed partial class HuntEncounterModule
{
    private bool RegisterStormblood(uint dataId)
    {
        switch (dataId)
        {
            case 0x1AC0:
                Circle(8190, 9.4f);
                Circle(8193, 6, ground: true);
                ActivatePersistentComponent(new SimpleAoeComponent(this, 8191, HazardShape.Cone, 11.4f, MathF.PI / 3,
                    clearOnEventCastActionId: 8192));
                break;
            case 0x1ABF:
                Cone(8188, 8.23f, 60);
                Circle(8187, 6, ground: true);
                Hint(8189, CombatHintKind.PersonalDamage, "heavy_hit");
                break;
            case 0x1AB5:
                Cone(7924, 14.2f, 45);
                Cone(7920, 11.2f, 45);
                Charge(7921, 4);
                Charge(7922, 6);
                Cone(7918, 18.2f, 45);
                KnockbackCircle(7919, 10, 20, 3);
                break;
            case 0x1AB2:
                Circle(7914, 5, ground: true);
                Raidwide(7913);
                Raidwide(7915);
                ActivatePersistentComponent(new TemperatureChange(this));
                break;
            case 0x1AB1:
                Donut(7996, 8, 60);
                KnockbackCircle(7995, 14, 30, 3);
                Cone(7991, 25, 30);
                Circle(7993, 10, ground: true);
                Radial(7993, 10, 20, 4, ground: true);
                Raidwide(7994);
                break;
            case 0x1AB3:
                Raidwide(8000);
                Raidwide(8002);
                Rect(7997, 55.04f, 4);
                break;
            default:
                return false;
        }

        return true;
    }

    private void KnockbackCircle(uint id, float radius, float distance, float castSeconds)
    {
        ActivatePersistentComponent(new SimpleAoeComponent(this, id, HazardShape.Circle, radius, defaultDurationSec: castSeconds));
        Radial(id, radius, distance, castSeconds);
    }

    private void Radial(uint id, float radius, float distance, float castSeconds, bool ground = false) =>
        ActivatePersistentComponent(new LocalDisplacement(this, id, radius, distance, castSeconds, ground));

    // Only actors inside the impact circle are moved.
    private sealed class LocalDisplacement(EncounterModule module, uint actionId, float radius, float distance,
        float castSeconds, bool ground)
        : EncounterComponent(module)
    {
        private Vector2 _origin;
        private float _end;
        private ulong _source;

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(actionId);
        public override void Reset() => _source = 0;

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != actionId) return;
            _source = caster.EntityId;
            _origin = ground && cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _end = cast.EndSec > nowSec ? cast.EndSec : nowSec + castSeconds;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_source == caster.EntityId && cast.ActionId == actionId)
                Reset();
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
            OnCastFinished(caster, cast, nowSec);

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_source == 0 || _end < world.NowSec || Vector2.DistanceSquared(world.Player.PosXZ, _origin) > radius * radius)
                return;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback, IsRadial = true, ImmuneCanNegate = true,
                ActionId = actionId, SourceEntityId = _source,
                OriginXZ = _origin, DistanceYalms = distance, TargetPartyMask = PartyBitMask.All8,
                StartSec = world.NowSec, EndSec = _end
            });
        }
    }
}
