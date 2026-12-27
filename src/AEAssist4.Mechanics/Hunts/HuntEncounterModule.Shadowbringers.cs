namespace AEAssist4.Mechanics;

public sealed partial class HuntEncounterModule
{
    private bool RegisterShadowbringers(uint dataId)
    {
        switch (dataId)
        {
            case 0x2854:
                Cone(17956, 12, 90);
                Cone(17957, 12, 90);
                ActivatePersistentComponent(new OppositeCleave(this, 17423, 17424, 17422, 17421, 30, 2.3f));
                break;
            case 0x283A:
                ActivatePersistentComponent(new CombatHintsComponent(this,
                    [new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 17859, ResolveActionId = 17863, Severity = 3, HintCode = "raidwide" }]));
                Circle(17861, 5, ground: true);
                Tankbuster(17860);
                Charge(17862, 3);
                break;
            case 0x28B5:
                Rect(17496, 80, 5);
                Raidwide(17499);
                ActivatePersistentComponent(new Windburst(this));
                break;
            case 0x28B4:
                Spread(17493, 20);
                Interrupt(17493);
                Tankbuster(17488);
                Circle(17492, 8, ground: true);
                ActivatePersistentComponent(new GoblinSlash(this));
                break;
            case 0x2874:
                Circle(18019, 8);
                Rect(18022, 20, 4);
                Rect(18024, 20, 4);
                break;
            case 0x2890:
                Cone(16970, 12, 60);
                ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6, actionId: 16972, iconId: 140));
                ActivatePersistentComponent(new RestrictedStack(this, 16971, 6, 1435, 62));
                break;
            case 0x288F:
                Tankbuster(16964);
                Spread(16965, 5);
                ActivatePersistentComponent(new SimpleAoeComponent(this, 16967, HazardShape.Circle, 8,
                    originSource: AoeOriginSource.CastLocation, clearOnEventCastActionId: 18037));
                break;
            case 0x2820:
                Cone(16830, 12.025f, 60);
                Cone(16831, 34.025f, 60);
                Rect(16832, 49.025f, 3);
                Raidwide(16833);
                break;
            case 0x2853:
                Circle(17363, 8, ground: true);
                Rect(17368, 12, 2);
                Radial(17366, 30, -30, 4);
                ActivatePersistentComponent(new DelayedStrike(this, 17366, 17369, 8, 3.6f, 4));
                break;
            case 0x2875:
                Circle(18018, 11);
                Cone(18015, 13, 60);
                Cone(18016, 18, 60);
                Radial(18100, 30, -25, 5);
                Radial(18101, 30, -25, 5);
                ActivatePersistentComponent(new SugaarSwipes(this));
                break;
            case 0x2839:
                ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 8, actionId: 17858, iconId: 159));
                Look(17856);
                break;
            case 0x281F:
                Donut(16827, 5, 20);
                Cone(16828, 40, 30);
                Circle(16826, 8);
                ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6, actionId: 16829, iconId: 140));
                Interrupt(16829);
                break;
            case 0x281E:
                Interrupt(16825);
                Circle(16824, 16.2f);
                Circle(17074, 6);
                Circle(18040, 6, ground: true);
                Donut(16819, 5, 50);
                Rect(16823, 42.4f, 3);
                Raidwide(18056);
                Radial(18056, 30, 10, 3);
                break;
            case 0x2A03:
                Look(18041);
                Circle(17043, 5, ground: true);
                break;
            case 0x298A:
                ActivatePersistentComponent(new OppositeCleave(this, 17446, 17448, 17447, 17449, 60, 3.1f));
                Look(17955);
                Circle(17443, 18);
                Rect(17441, 40, 4);
                Raidwide(17442);
                ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 15, MathF.PI / 3,
                    actionId: 17440, isTankBuster: true));
                ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 40, 5, actionId: 17444));
                break;
            case 0x28B6:
                Cone(17598, 40, 22.5f);
                Raidwide(17597);
                Circle(17600, 10);
                Donut(17601, 5, 40);
                Cone(17602, 28, 90);
                ActivatePersistentComponent(new MarkMarch(this));
                ActivatePersistentComponent(new BlizzardChain(this));
                ActivatePersistentComponent(new HeavenlyCyclone(this));
                break;
            case 0x2852:
                Tankbuster(17356);
                Rect(17357, 40, 1);
                Raidwide(17358);
                Look(17360);
                Cone(17351, 20, 30);
                ActivatePersistentComponent(new RestrictedStack(this, 17361, 10, 1138, 93));
                break;
            case 0x2838:
                ActivatePersistentComponent(new TartareanDualcast(this));
                Interrupt(18072);
                Cone(17845, 40, 22.5f);
                Circle(17846, 18, ground: true);
                Raidwide(17849);
                ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6, actionId: 17848, isTankBuster: true));
                Stack(17844, 10);
                ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 38.24f, MathF.PI / 3, actionId: 17847));
                ActivatePersistentComponent(new CombatHintsComponent(this,
                    [new CombatHintRule { Kind = CombatHintKind.HealCheck, StatusId = 1769, Severity = 5, HintCode = "heal_check" }]));
                break;
            case 0x2873:
                Cone(18026, 17, 60);
                Cone(18027, 40, 30);
                Circle(18028, 14);
                Circle(18030, 15);
                Radial(18029, 40, -50, 3);
                ActivatePersistentComponent(new MisdirectionComponent(this, 1422));
                ActivatePersistentComponent(new DelayedStrike(this, 18023, 18093, 14, 4, 5, openingDonut: (5, 40)));
                Raidwide(18031);
                break;
            case 0x288E:
                Cone(16957, 30, 60);
                Cone(16958, 30, 60);
                Cone(16959, 30, 60);
                Circle(16960, 9, ground: true);
                Circle(16962, 9);
                Donut(16963, 8, 30);
                Interrupt(16962);
                Interrupt(16963);
                ActivatePersistentComponent(new ScorpionSting(this));
                break;
            default:
                return false;
        }

        return true;
    }

    private sealed class RestrictedStack(EncounterModule module, uint action, float radius, uint forbidden, uint icon)
        : EncounterComponent(module)
    {
        private ulong _target;
        private float _end;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(action);
            sink.RegisterOwnedHeadmarkerId(icon);
        }

        public override void Reset() => _target = 0;

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != action) return;
            var target = cast.TargetEntityId != 0 ? cast.TargetEntityId : caster.CastTargetId;
            if (target != 0 && target != caster.EntityId) _target = target;
            _end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5;
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != icon) return;
            var target = targetEntityId != 0 ? targetEntityId : actor.EntityId;
            if (_target != target || _end <= nowSec) _end = nowSec + 5;
            _target = target;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (world.NowSec > _end) Reset();
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == action) Reset();
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == action) Reset();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_target == 0 || _end < world.NowSec) return;
            var self = _target == world.Player.EntityId;
            var target = world.Player;
            if ((!self && !world.TryFindActor(_target, out target)) || target.IsDead) return;
            if (!self && world.HasStatus(world.Player.EntityId, forbidden))
            {
                sink.SubmitHazard(HazardSpec.Circle(target.PosXZ, radius, MathF.Max(world.NowSec, _end - 0.35f),
                    _end, ownerEntityId: _target, id: action, actionId: action));
                return;
            }

            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.PersonalDamage, TargetEntityId = _target, TargetPartyMask = PartyBitMask.All8,
                ActionOrStatusId = action, TriggerAtSec = _end, Severity = 3, HintCode = "stack_soak"
            });
            if (self) return;
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.StackOnAlly, TargetXZ = target.PosXZ, TargetEntityId = _target,
                TargetPartyMask = PartyBitMask.All8, RadiusYalms = radius * 0.8f, Weight = 5,
                StartSec = world.NowSec, EndSec = _end, IsMandatory = true
            });
        }
    }
}
