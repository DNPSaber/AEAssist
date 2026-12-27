using System.Numerics;

namespace AEAssist4.Mechanics;

public sealed partial class HuntEncounterModule
{
    private bool RegisterEndwalker(uint dataId)
    {
        switch (dataId)
        {
            case 0x3671: // Aegeiros
                Circle(27710, 8, ground: true);
                Cone(27712, 12, 60);
                ActivatePersistentComponent(new Leafstorm(this));
                break;
            case 0x35C0: // Arch-Eta
                Rect(27269, 40, 7);
                Cone(27270, 25, 45);
                Circle(27271, 17);
                Raidwide(27272);
                Tankbuster(27273);
                break;
            case 0x35C1: // Fan Ail
                ActivatePersistentComponent(new Divebomb(this));
                Circle(27376, 6, ground: true);
                Cone(27378, 8, 45);
                Tankbuster(27379);
                Raidwide(27380);
                break;
            case 0x361B: // Gurangatch
                ActivatePersistentComponent(new Slammer(this));
                Raidwide(27512);
                break;
            case 0x35DD: // Hulder
                Cone(27073, 30, 60);
                Charge(27075, 4);
                Donut(27076, 5, 50);
                Raidwide(27077);
                Tankbuster(27078);
                break;
            case 0x35DF: // Lunatender Queen
                Look(27363);
                Donut(27364, 6, 40);
                Circle(27365, 15);
                Circle(27366, 6);
                Look(27369, invert: true);
                Circle(27370, 15);
                Donut(27371, 6, 40);
                break;
            case 0x3609: // Minerva
                ActivatePersistentComponent(new BallisticMissile(this));
                Cone(27301, 60, 30);
                Raidwide(27302);
                Tankbuster(27304);
                break;
            case 0x360B: // Mousse Princess
                ActivatePersistentComponent(new PrincessThrenody(this));
                Circle(27321, 9);
                Circle(27322, 12, ground: true);
                Tankbuster(27323);
                break;
            case 0x35FB: // Petalodus
                Interrupt(27063);
                Raidwide(27063);
                Spread(27067, 6);
                Circle(27068, 13);
                Cone(27069, 40, 22.5f);
                break;
            case 0x35DE: // Storsie
                ActivatePersistentComponent(new ElementalAspect(this));
                Tankbuster(27361);
                break;
            case 0x35FC: // Sugriva
                Stack(27219, 8);
                ActivatePersistentComponent(new TwisterAndPrey(this));
                Donut(27221, 14, 30);
                Circle(27222, 17);
                ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 8f, MathF.PI / 3, actionId: 27223, isTankBuster: true));
                Cone(27224, 8, 60);
                Circle(27225, 6, ground: true);
                Circle(27226, 6, ground: true);
                Raidwide(27227);
                break;
            case 0x35BF: // Yilan
                ActivatePersistentComponent(new MarkMarch(this));
                ActivatePersistentComponent(new MiniLight(this));
                Circle(27233, 6, ground: true);
                Cone(27234, 10, 45);
                break;
            case 0x35BE: // Armstrong
                ActivatePersistentComponent(new MagitekCompressor(this));
                Circle(27475, 6, ground: true);
                Raidwide(27476);
                Tankbuster(27477);
                Circle(27478, 12);
                break;
            case 0x360A: // Burfurlur
                ActivatePersistentComponent(new QuintupleSneeze(this));
                Cone(27314, 15, 60);
                Circle(27313, 6, ground: true);
                break;
            case 0x35CF: // Ker
                Circle(27636, 12);
                foreach (var id in new uint[] { 27637, 27652, 27659 })
                    Donut(id, 8, 40);
                foreach (var id in new uint[] { 27647, 27640, 27654 })
                    Look(id);
                foreach (var id in new uint[] { 27646, 27639, 27653 })
                    Circle(id, 20);
                foreach (var id in new uint[] { 27641, 27642, 27643, 27644, 27661, 27662, 27663, 27664 })
                    Cone(id, 40, 90);
                foreach (var id in new uint[] { 1422, 2936, 3694, 3909 })
                    ActivatePersistentComponent(new MisdirectionComponent(this, id));
                ActivatePersistentComponent(new AncientFlare(this));
                break;
            case 0x3672: // Ker Shroud
                Circle(27725, 8, ground: true);
                Rect(27724, 60, 4);
                break;
            case 0x35DB: // Narrow-rift
                Circle(27487, 10);
                Donut(27488, 6, 40);
                ActivatePersistentComponent(new EmptyRefrain(this));
                ActivatePersistentComponent(new VanishingRay(this));
                ActivatePersistentComponent(new MarkMarch(this));
                break;
            case 0x35DC: // Ophioneus
                Cone(27350, 30, 90);
                Cone(27351, 30, 90);
                Donut(27352, 5, 40);
                Circle(27353, 10);
                ActivatePersistentComponent(new LeapingPyric(this));
                Tankbuster(27348);
                break;
            case 0x35BD: // Ruminator
                ActivatePersistentComponent(new ChitinousTrace(this));
                Raidwide(26882);
                break;
            case 0x3670: // Sphatika
                Tankbuster(27617);
                Raidwide(27619);
                ActivatePersistentComponent(new SphatikaStance(this));
                break;
            default:
                return false;
        }
        return true;
    }

    private sealed class MarkMarch(HuntEncounterModule module) : EncounterComponent(module)
    {
        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!world.HasPrimaryBoss || world.PrimaryBoss.IsDead)
                return;
            var earliest = float.PositiveInfinity;
            uint march = 0;
            foreach (ref readonly var status in world.Statuses)
            {
                if (status.TargetEntityId != world.Player.EntityId || status.StatusId is < 1958 or > 1961 ||
                    status.RemainingSec <= 0f || status.RemainingSec >= earliest)
                    continue;
                earliest = status.RemainingSec;
                march = status.StatusId;
            }
            if (march == 0)
                return;

            // The host locks player facing, so undo the forced movement offset.
            var offset = march switch { 1959 => MathF.PI, 1960 => MathF.PI / 2, 1961 => -MathF.PI / 2, _ => 0f };
            var away = MechanicsMath.FacingBetween(world.PrimaryBoss.PosXZ, world.Player.PosXZ);
            var donut = world.PrimaryBoss.CastActionId is 17601 or 27488 or 27332 or 27337;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.ForcedMarch,
                OriginXZ = world.Player.PosXZ,
                DirectionRad = MechanicsMath.NormalizeSignedAngle(away + (donut ? MathF.PI : 0) - offset),
                DistanceYalms = 12,
                StartSec = world.NowSec,
                EndSec = world.NowSec + earliest,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
            });
        }
    }

    private sealed class AncientFlare(HuntEncounterModule module) : EncounterComponent(module)
    {
        private float _at;

        public override void Reset() => _at = 0;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(27635);
            sink.RegisterOwnedActionId(27704);
            sink.RegisterOwnedActionId(27638);
            sink.RegisterOwnedActionId(27706);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is 27704 or 27638 or 27706)
                _at = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is 27704 or 27638 or 27706)
                Reset();
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
            OnCastCancelled(in caster, in cast, nowSec);

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var applied = world.TryGetStatus(world.Player.EntityId, 960, out var status);
            if (applied || _at > world.NowSec && _at - world.NowSec <= 0.35f)
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Pyretic,
                    StartSec = applied ? world.NowSec : _at,
                    EndSec = applied ? world.NowSec + status.RemainingSec : _at + 2.5f,
                    OriginXZ = world.Player.PosXZ,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                });
        }
    }

    private sealed class TwisterAndPrey(HuntEncounterModule module) : EncounterComponent(module)
    {
        private ulong _target;
        private float _at;
        private bool _twister;
        private int _throws;

        public override void Reset() => _target = 0;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(27219);
            sink.RegisterOwnedActionId(27229);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is 27219 or 27229)
            {
                _target = cast.TargetEntityId;
                _twister = cast.ActionId == 27219;
                _throws = 0;
                _at = cast.EndSec > nowSec ? cast.EndSec : nowSec + (_twister ? 5f : 0.5f);
                if (!_twister)
                    _at += 1.1f;
            }
            else if (!_twister && cast.ActionId is 27225 or 27226)
            {
                if (cast.ActionId == 27226 && ++_throws == 2)
                    Reset();
                _at = cast.EndSec;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 27219)
                Reset();
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is 27219 or 27229)
                Reset();
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.EntityId == _target && status.StatusId == 2939)
                Reset();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_target == 0 || world.NowSec > _at + 0.3f || _target == world.Player.EntityId ||
                !world.TryFindActor(_target, out var target) || target.IsDead)
                return;
            if (!_twister)
            {
                if (target.IsPlayer || target.PartySlot >= 0)
                    sink.SubmitHazard(HazardSpec.Circle(target.PosXZ, 6, world.NowSec, MathF.Max(world.NowSec, _at),
                        HazardCertainty.AllyOwnedDynamic, _target, id: 27229, actionId: 27225));
            }
            else if (Vector2.DistanceSquared(target.PosXZ, world.Player.PosXZ) <= 64f)
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = target.PosXZ,
                    DistanceYalms = 20,
                    StartSec = world.NowSec,
                    EndSec = MathF.Max(world.NowSec, _at),
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });
        }
    }
}
