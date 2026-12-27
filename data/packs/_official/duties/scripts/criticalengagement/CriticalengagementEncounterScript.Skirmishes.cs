using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Criticalengagement;

public sealed partial class CriticalengagementEncounterScript
{
    private sealed class SkirmishPriorityComponent : EncounterComponent
    {
        private readonly uint[] _highPriorityOids;
        private readonly uint[] _normalPriorityOids;
        private readonly string _reasonCode;

        public SkirmishPriorityComponent(
            EncounterModule module,
            uint[] highPriorityOids,
            uint[] normalPriorityOids,
            string reasonCode)
            : base(module)
        {
            _highPriorityOids = highPriorityOids;
            _normalPriorityOids = normalPriorityOids;
            _reasonCode = reasonCode;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (!actor.IsAlive || !actor.IsTargetable || !actor.IsHostile)
                    continue;

                var priority = 0;
                if (ContainsOid(_highPriorityOids, actor.DataId))
                    priority = 20;
                else if (ContainsOid(_normalPriorityOids, actor.DataId))
                    priority = 10;

                if (priority == 0)
                    continue;

                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    EntityId = actor.EntityId,
                    DataId = actor.DataId,
                    Kind = PriorityTargetKind.FocusAdd,
                    Priority = priority,
                    ReasonCode = _reasonCode
                });
            }
        }

        private static bool ContainsOid(uint[] oids, uint dataId)
        {
            for (var i = 0; i < oids.Length; i++)
            {
                if (oids[i] == dataId)
                    return true;
            }
            return false;
        }
    }

    private sealed class OfBeastsAndBraggadocioModule : EncounterModule
    {
        private static readonly uint[] HighOids = [0x3396u, 0x33B1u, 0x33B2u];
        private static readonly uint[] NormalOids = [];

        public OfBeastsAndBraggadocioModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/Skirmish/OfBeastsAndBraggadocio.cs
            ActivatePersistentComponent(new SkirmishPriorityComponent(this, HighOids, NormalOids, "of_beasts_focus"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24933u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24932u, HazardShape.Cone, 12f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24931u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24930u, HazardShape.Cone, 9f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24928u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }
    }

    private sealed class DeadlyDivinationModule : EncounterModule
    {
        private static readonly uint[] HighOids = [0x33A8u, 0x33A9u];
        private static readonly uint[] NormalOids = [0x3397u];

        public DeadlyDivinationModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/Skirmish/DeadlyDivination.cs
            ActivatePersistentComponent(new SkirmishPriorityComponent(this, HighOids, NormalOids, "deadly_divination_adds"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24950u, HazardShape.Cross, 15f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }
    }

    private sealed class BreakingTheIceModule : EncounterModule
    {
        private static readonly uint[] HighOids = [0x3335u, 0x33F5u];
        private static readonly uint[] NormalOids = [0x3332u];

        public BreakingTheIceModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/Skirmish/BreakingTheIce.cs
            ActivatePersistentComponent(new SkirmishPriorityComponent(this, HighOids, NormalOids, "breaking_the_ice_adds"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25320u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24762u, HazardShape.Cone, 10f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24761u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25318u, HazardShape.Cone, 40f, 0.393f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 40f, 0.393f, actionId: 25317u, iconId: 0u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 25319u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
            ]));
        }
    }

    private sealed class ChallengeAcceptedModule : EncounterModule
    {
        private static readonly uint[] HighOids = [0x334Cu, 0x334Du, 0x334Eu];
        private static readonly uint[] NormalOids = [];

        public ChallengeAcceptedModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/Skirmish/ChallengeAccepted.cs
            ActivatePersistentComponent(new SkirmishPriorityComponent(this, HighOids, NormalOids, "challenge_accepted_focus"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24807u, HazardShape.Cone, 8f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24806u, HazardShape.Rect, 45f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24805u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24801u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }
    }

    private sealed class ThubanTheTerribleModule : EncounterModule
    {
        public ThubanTheTerribleModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/Skirmish/ThubanTheTerrible.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24727u, HazardShape.Rect, 45f, 8f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24726u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24724u, HazardShape.Cone, 29f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 24725u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class AJustPursuitModule : EncounterModule
    {
        private static readonly uint[] HighOids = [0x3362u, 0x3399u];
        private static readonly uint[] NormalOids = [];

        public AJustPursuitModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/Skirmish/AJustPursuit.cs
            ActivatePersistentComponent(new SkirmishPriorityComponent(this, HighOids, NormalOids, "a_just_pursuit_focus"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25026u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25024u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25025u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 25023u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    private sealed class DementedMentorModule : EncounterModule
    {
        private static readonly uint[] HighOids = [0x33A0u];
        private static readonly uint[] NormalOids = [];

        public DementedMentorModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/Skirmish/DementedMentor.cs
            ActivatePersistentComponent(new SkirmishPriorityComponent(this, HighOids, NormalOids, "demented_mentor_focus"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24941u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24943u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }
    }

    private sealed class SeverTheStringsModule : EncounterModule
    {
        private static readonly uint[] HighOids = [0x3375u];
        private static readonly uint[] NormalOids = [0x3374u];

        public SeverTheStringsModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/Skirmish/SeverTheStrings.cs
            ActivatePersistentComponent(new SkirmishPriorityComponent(this, HighOids, NormalOids, "sever_the_strings_adds"));
            ActivatePersistentComponent(new InvincibleStatusComponent(this, 775u, "sever_the_strings_invincible"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25056u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25055u, HazardShape.Cone, 30f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }
    }

    private sealed class StillOnlyCountsAsOneModule : EncounterModule
    {
        private static readonly uint[] HighOids = [0x339Au];
        private static readonly uint[] NormalOids = [0x33CAu];

        public StillOnlyCountsAsOneModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/Skirmish/StillOnlyCountsAsOne.cs
            ActivatePersistentComponent(new SkirmishPriorityComponent(this, HighOids, NormalOids, "still_only_counts_adds"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25027u, HazardShape.Rect, 20f, 10f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25012u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24855u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24834u, HazardShape.Cone, 60f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 25029u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
            ]));
        }
    }

    private sealed class SeeqAndYouWillFindModule : EncounterModule
    {
        private static readonly uint[] HighOids = [0x3339u];
        private static readonly uint[] NormalOids = [0x3338u, 0x33DDu];

        public SeeqAndYouWillFindModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/Skirmish/SeeqAndYouWillFind.cs
            ActivatePersistentComponent(new SkirmishPriorityComponent(this, HighOids, NormalOids, "seeq_focus"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24769u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24768u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24770u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24765u, HazardShape.Rect, 4f, 1.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }
    }

    private sealed class MeanSpiritedModule : EncounterModule
    {
        private static readonly uint[] HighOids = [0x3300u, 0x3301u, 0x335Eu];
        private static readonly uint[] NormalOids = [0x32FFu];

        public MeanSpiritedModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/Skirmish/MeanSpirited.cs
            ActivatePersistentComponent(new SkirmishPriorityComponent(this, HighOids, NormalOids, "mean_spirited_adds"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24682u, HazardShape.Cone, 5f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24678u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24677u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }
    }

    private sealed class ARelicUnleashedModule : EncounterModule
    {
        private static readonly uint[] HighOids = [0x33AEu];
        private static readonly uint[] NormalOids = [0x334Au, 0x33ADu];

        private sealed class TsunamiComponent : EncounterComponent
        {
            private bool _active;
            private Vector2 _originXZ;
            private float _endSec;

            public TsunamiComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(24888u);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is >= 24777u and <= 24780u)
                {
                    _active = true;
                    _originXZ = caster.PosXZ;
                    _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3.5f) + 2.2f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 24888u)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 2.0f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _originXZ,
                    DistanceYalms = 15f,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    StartSec = world.NowSec,
                    EndSec = _endSec,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
        }

        private sealed class TsunamiConeComponent : EncounterComponent
        {
            private bool _active;
            private Vector2 _originXZ;
            private float _facingRad;
            private float _endSec;
            private int _hits;

            public TsunamiConeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _hits = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(24781u);
                sink.RegisterOwnedActionId(24782u);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is >= 24777u and <= 24780u)
                {
                    var targetPos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _active = true;
                    _hits = 0;
                    _originXZ = caster.PosXZ;
                    _facingRad = MechanicsMath.FacingBetween(caster.PosXZ, targetPos);
                    _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3.5f) + 8.2f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!_active || (cast.ActionId != 24781u && cast.ActionId != 24782u))
                    return;
                _hits++;
                if (_hits >= 3)
                    _active = false;
                else
                    _endSec = nowSec + 1.1f;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 2.0f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                sink.SubmitHazard(HazardSpec.Cone(
                    _originXZ,
                    _facingRad,
                    36f,
                    1.0471976f,
                    world.NowSec,
                    _endSec,
                    id: 24781u, actionId: 24781u));
            }
        }

        public ARelicUnleashedModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/Skirmish/ARelicUnleashed.cs
            ActivatePersistentComponent(new SkirmishPriorityComponent(this, HighOids, NormalOids, "a_relic_unleashed_adds"));
            ActivatePersistentComponent(new TsunamiComponent(this));
            ActivatePersistentComponent(new TsunamiConeComponent(this));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 24839u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24830u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24936u, HazardShape.Cone, 30f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24837u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24836u, HazardShape.Cone, 40f, 0.262f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 24841u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class WhenMagesRageModule : EncounterModule
    {
        private static readonly uint[] HighOids = [0x3336u];
        private static readonly uint[] NormalOids = [0x3334u, 0x33E3u];

        private sealed class PlainPoundComponent : EncounterComponent
        {
            private bool _active;
            private Vector2 _originXZ;
            private float _endSec;

            public PlainPoundComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(21172u);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 21170u)
                {
                    _active = true;
                    _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f) + 1.2f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 21172u)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 2.0f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                sink.SubmitHazard(HazardSpec.Circle(_originXZ, 10f, world.NowSec, _endSec, id: 21172u, actionId: 21172u));
            }
        }

        public WhenMagesRageModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/Skirmish/WhenMagesRage.cs
            ActivatePersistentComponent(new SkirmishPriorityComponent(this, HighOids, NormalOids, "when_mages_rage_adds"));
            ActivatePersistentComponent(new PlainPoundComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24764u, HazardShape.Cone, 7f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21171u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21169u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 21173u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 21168u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
            ]));
        }
    }
}
