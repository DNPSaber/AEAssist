using System.Numerics;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Cll1brionac4thlegionhelldiver;

public sealed partial class Cll1brionac4thlegionhelldiverEncounterScript
{
    private sealed class ConflictingWithTheFirstLawModule : EncounterModule
    {
        private static readonly uint[] AddOids =
        [
            0x2E1Du, // FourthLegionRoader
            0x2E19u, // FourthLegionNimrod
            0x2E17u, // FourthLegionSlasher
            0x2E1Cu, // FourthLegionDeathClaw
            0x2E24u, // InkClaw
            0x2E1Bu, // BozjanMatamata
            0x2E32u, // LightningSprite
            0x2F71u, // NimrodEscort
            0x2E27u, // WaterSprite
            0x2E28u, // BozjanGeshunpest
            0x2E29u  // BozjanWraith
        ];

        public ConflictingWithTheFirstLawModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/Skirmish/ConflictingWithTheFirstLaw.cs
            ActivatePersistentComponent(new SkirmishPriorityComponent(this, 0x2EA3u, AddOids));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21243u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21241u, HazardShape.Cone, 8f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21167u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21180u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21166u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21314u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new StackWithCastComponent(this, 21316u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21315u, HazardShape.Cross, 50f, 3.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }
    }

    private sealed class HeavyBootsOfLeadModule : EncounterModule
    {
        private static readonly uint[] AddOids =
        [
            0x2E37u, // BozjanDoblyn
            0x2E38u, // BozjanSabotender
            0x2E36u, // FourthLegionVanguard
            0x2E3Fu, // ForthLegionGunship
            0x2E4Bu  // Viy
        ];

        public HeavyBootsOfLeadModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/Skirmish/HeavyBootsOfLead.cs
            ActivatePersistentComponent(new SkirmishPriorityComponent(this, 0x2EA5u, AddOids));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21478u, HazardShape.Rect, 4f, 1.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21292u, HazardShape.Cone, 13f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21291u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21290u, HazardShape.Rect, 17f, 3.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21289u, HazardShape.Cone, 8f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21288u, HazardShape.Cone, 6f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21287u, HazardShape.Cone, 6f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21246u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21522u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21188u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new StackWithCastComponent(this, 21521u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21520u, HazardShape.Cross, 50f, 3.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21538u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21519u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21523u, HazardShape.Rect, 75f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }
    }

    private sealed class PyromancerSupremeModule : EncounterModule
    {
        private const uint BossOid = 0x2EF7u;
        private static readonly uint[] AddOids =
        [
            0x2E36u, // FourthLegionVanguard
            0x2E3Bu, // ForthLegionAvenger
            0x2E3Fu, // ForthLegionGunship
            0x2E44u, // BozjanBiast
            0x2E4Cu  // Smok
        ];

        private bool _sawBoss;

        public PyromancerSupremeModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        public override void ResetRun()
        {
            _sawBoss = false;
            base.ResetRun();
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < world.Actors.Length; i++)
            {
                if (world.Actors[i].DataId == BossOid)
                {
                    _sawBoss = true;
                    break;
                }
            }
            base.Update(in world);
        }

        public override bool IsEncounterComplete(in EncounterWorldView world)
        {
            if (!_sawBoss)
                return false;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId == BossOid)
                    return a.IsDead || !a.IsTargetable;
            }
            return true;
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/Skirmish/PyromancerSupreme.cs
            ActivatePersistentComponent(new SkirmishPriorityComponent(this, BossOid, AddOids));
            // ThermalShock stays active even outside the trivial phase.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21022u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21246u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21274u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20926u, HazardShape.Donut, 40f, 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20928u, HazardShape.Cross, 40f, 9f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20931u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20927u, HazardShape.Rect, 60f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20929u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20930u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }
    }

    private sealed class MyFamilyAndOtherAnimalsModule : EncounterModule
    {
        private static readonly uint[] PriorityOids =
        [
            0x2FCFu, // Daguza
            0x2F5Au, // Henchman1
            0x2F5Bu, // Henchman2
            0x2F5Cu, // Henchman3
            0x2F5Du, // Henchman4
            0x2F5Eu, // TamedPeiste
            0x2F5Fu, // TamedMada
            0x2F60u, // TamedLion
            0x2F61u, // TamedCyclops
            0x2F99u  // WarPrimelephas
        ];

        public MyFamilyAndOtherAnimalsModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/Skirmish/MyFamilyAndOtherAnimals.cs
            ActivatePersistentComponent(new SkirmishPriorityComponent(this, 0u, PriorityOids, focusAllListed: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21439u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21438u, HazardShape.Cone, 6f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21291u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21290u, HazardShape.Rect, 17f, 3.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21289u, HazardShape.Cone, 8f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21288u, HazardShape.Cone, 6f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21287u, HazardShape.Cone, 6f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21478u, HazardShape.Rect, 4f, 1.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }
    }

    private sealed class CacusModule : EncounterModule
    {
        private const uint BossOid = 0x2FAEu;
        private const uint SartauvoirOid = 0x2FADu;
        private bool _sawBoss;

        public CacusModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-234.1f, 260.1f), 50f))
        {
            RegisterComponents();
        }

        public override void ResetRun()
        {
            _sawBoss = false;
            base.ResetRun();
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < world.Actors.Length; i++)
            {
                if (world.Actors[i].DataId == BossOid)
                {
                    _sawBoss = true;
                    break;
                }
            }
            base.Update(in world);
        }

        public override bool IsEncounterComplete(in EncounterWorldView world)
        {
            if (!_sawBoss)
                return false;

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId == BossOid && !a.IsDead)
                    return false;
                if (a.DataId == SartauvoirOid && !(a.CurrentHp < a.MaxHp && !a.IsTargetable))
                    return false;
            }
            return true;
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/Skirmish/OfSteelAndFlame.cs
            ActivatePersistentComponent(new CacusGrandSwordComponent(this));
            ActivatePersistentComponent(new CacusThermalShockComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20928u, HazardShape.Cross, 40f, 9f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20931u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20930u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20929u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20927u, HazardShape.Rect, 60f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21558u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21556u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 21559u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class SkirmishPriorityComponent : EncounterComponent
    {
        private readonly uint _bossOid;
        private readonly uint[] _listedOids;
        private readonly bool _focusAllListed;

        public SkirmishPriorityComponent(EncounterModule module, uint bossOid, uint[] listedOids, bool focusAllListed = false)
            : base(module)
        {
            _bossOid = bossOid;
            _listedOids = listedOids;
            _focusAllListed = focusAllListed;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (!a.IsAlive || !a.IsTargetable || !a.IsHostile)
                    continue;

                if (_bossOid != 0u && a.DataId == _bossOid)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = a.EntityId,
                        DataId = a.DataId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = 10,
                        ReasonCode = "skirmish_boss"
                    });
                    continue;
                }

                if (ContainsOid(a.DataId))
                {
                    if (_focusAllListed)
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = a.EntityId,
                            DataId = a.DataId,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = 10,
                            ReasonCode = "skirmish_target"
                        });
                    }
                    else if (a.InCombat)
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = a.EntityId,
                            DataId = a.DataId,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = 5,
                            ReasonCode = "skirmish_add"
                        });
                    }
                    else
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = a.EntityId,
                            DataId = a.DataId,
                            Kind = PriorityTargetKind.Forbidden,
                            Priority = 10,
                            ReasonCode = "skirmish_idle_add"
                        });
                    }
                }
            }
        }

        private bool ContainsOid(uint oid)
        {
            for (var i = 0; i < _listedOids.Length; i++)
            {
                if (_listedOids[i] == oid)
                    return true;
            }
            return false;
        }
    }

    private sealed class CacusGrandSwordComponent : EncounterComponent
    {
        private const uint CastActionId = 21553u;
        private const uint InstantActionId = 21555u;
        private const float Radius = 27f;
        private const float HalfAngleRad = 1.04719755f; // 60 deg
        private const float StepRad = -2.0943951f; // -120 deg
        private const float IntervalSec = 2.8f;

        private bool _active;
        private Vector2 _originXZ;
        private float _rotationRad;
        private float _nextActivationSec;
        private int _remaining;
        private int _numCasts;

        public CacusGrandSwordComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _remaining = 0;
            _numCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(CastActionId);
            sink.RegisterOwnedActionId(InstantActionId);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != CastActionId)
                return;

            _active = true;
            _originXZ = caster.PosXZ;
            _rotationRad = cast.RotationRad;
            _nextActivationSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 9f;
            _remaining = _numCasts > 0 ? 6 : 3;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!_active || (cast.ActionId != CastActionId && cast.ActionId != InstantActionId))
                return;

            _numCasts++;
            _remaining--;
            if (_remaining <= 0)
            {
                _active = false;
                return;
            }

            _originXZ = caster.PosXZ;
            _rotationRad = MechanicsMath.NormalizeSignedAngle(cast.RotationRad + StepRad);
            _nextActivationSec = nowSec + IntervalSec;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var spec = HazardSpec.Cone(
                _originXZ,
                _rotationRad,
                Radius,
                HalfAngleRad,
                world.NowSec,
                _nextActivationSec,
                id: CastActionId, actionId: CastActionId,
                isRotating: true,
                angularVelocityRadPerSec: StepRad / IntervalSec,
                motionRefSec: world.NowSec);
            sink.SubmitHazard(in spec);
        }
    }

    private sealed class CacusThermalShockComponent : EncounterComponent
    {
        private const uint ActionId = 21022u;
        private bool _active;
        private Vector2 _originXZ;
        private float _activationSec;

        public CacusThermalShockComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(ActionId);

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != ActionId)
                return;
            _active = true;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _activationSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == ActionId)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var hazard = HazardSpec.Circle(_originXZ, 10f, world.NowSec, _activationSec, id: ActionId, actionId: ActionId, dangerWeight: 2f);
            sink.SubmitHazard(in hazard);

            // Damage extends out to 30y even outside the 10y lethal core.
            if (Vector2.DistanceSquared(world.Player.PosXZ, _originXZ) <= 900f)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = ActionId,
                    TriggerAtSec = _activationSec,
                    Severity = 3,
                    HintCode = "thermal_shock_30y"
                });
            }
        }
    }
}
