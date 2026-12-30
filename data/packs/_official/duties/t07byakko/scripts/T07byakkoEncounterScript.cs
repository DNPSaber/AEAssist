using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T07byakko;

/// <summary>
/// Verified encounter script for The Jade Stoa Normal ('t07byakko', T746 / CFC 290).
/// Built from local Lumina geometry, planmap.lgb collision/maprange cylinders, and BMR CFC 290 cross-check.
/// No dedicated FFLogs normal zone exists; zero unverified MapEffect/Icon/Tether IDs are fabricated.
/// Strictly isolated from Extreme and Unreal difficulty action/entity IDs.
/// </summary>
public sealed class T07byakkoEncounterScript : EcsEncounterModule
{
    public const string Key = "t07byakko";
    public const uint MapTerritoryId = 746u;

    // Verified T07 Normal OIDs (BMR CFC 290).
    public const uint OidBoss = 0x20F7u;                // Byakko (Normal)
    public const uint OidAddHakutei = 0x20F8u;          // Hakutei (tiger add)
    public const uint OidAratamaSoul = 8441u;           // Moving orb voidzone
    public const uint OidAratamaPuddle = 2002601u;      // Ground puddle voidzone

    // Verified T07 Normal actions with exact Lumina durations and geometry.
    public const uint AidAratamaDrop = 10793u;          // 2.5s, Circle 4 (Omen 1, leaves puddle 2002601u)
    public const uint AidFireAndLightningA = 10796u;    // 4.0s, Rect 50x10 (XW=20, Omen 115)
    public const uint AidHeavenlyStrike = 10797u;       // 4.0s, TankBuster + 3y spread (CT=2, ER=3)
    public const uint AidSweepTheLegCone = 10798u;      // 4.0s, Cone 28.5x2.356 (ER=24+4.5, Omen 15)
    public const uint AidStormPulse = 10799u;           // 4.0s, Raidwide (ER=100)
    public const uint AidDistantClap = 10800u;          // 5.0s, Donut 25/4 (Omen 177)
    public const uint AidFireAndLightningB = 10801u;    // 4.0s, Rect 50x10 (XW=20, Omen 115)
    public const uint AidSteelClaw = 10802u;            // Instant add cleave Cone 17.75x1.047
    public const uint AidHighestStakesCast = 10808u;    // 5.0s, Party floor stack 5y (Omen 145)
    public const uint AidHighestStakesResolve = 10809u; // Instant resolve shell for 10808u
    public const uint AidBombogenesis = 10811u;         // Instant clear for HM 101 (ER=6)
    public const uint AidImperialGuard = 10819u;        // 3.0s, Rect 44.75x2.5 (XW=5, Omen 151)
    public const uint AidSweepTheLegDonut = 10822u;     // 5.1s, Donut 25/5 (Omen 186)
    public const uint AidAnswerOnHigh = 10827u;         // 20.0s, Transition Raidwide (ER=100)
    public const uint AidFellSwoop = 10828u;            // Instant clear for HM 87 (ER=50)

    // Verified T07 Normal headmarker icons (BMR CFC 290 cross-checked).
    public const uint IconFellSwoop = 87u;              // 15y spread/proximity marker -> 10828u
    public const uint IconBombogenesis = 101u;          // 6y spread marker -> 10811u

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T07byakkoEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Arena verified via planmap.lgb LVD_maprange_01 Cylinder(0,0,0 r=22 -> inset 19.5f)
        // and LVD_planmap_01 pushPlayerOut Cylinder(0,-81,0 r=20), matching e3fb geometry.
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 19.5f));
        b.Oid(OidBoss, 10, isBoss: true);

        // Explicit Lumina durations prevent default 4.0s truncation/inflation.
        b.SimpleAoe(AidDistantClap, HazardShape.Donut, 25f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidFireAndLightningA, HazardShape.Rect, 50f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);
        b.SimpleAoe(AidFireAndLightningB, HazardShape.Rect, 50f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);
        b.SimpleAoe(AidImperialGuard, HazardShape.Rect, 44.75f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidSweepTheLegDonut, HazardShape.Donut, 25f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.1f);
        b.SimpleAoe(AidSweepTheLegCone, HazardShape.Cone, 28.5f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);

        // Combat hints (Raidwide + TankBuster).
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAnswerOnHigh, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidHeavenlyStrike, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidStormPulse, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 2f, entityDataId: OidAratamaSoul, dropActionId: 0u, moveHintLength: 2f));
        ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: OidAratamaPuddle, dropActionId: AidAratamaDrop));
        ActivatePersistentComponent(new CleaveComponent(this, AidSteelClaw, HazardShape.Cone, 17.75f, 1.047f, activeOnlyDuringCast: false, enemyOids: [OidAddHakutei], originAtTarget: false));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconFellSwoop, 15f, durationSec: 5.2f, clearActionId: AidFellSwoop));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconBombogenesis, 6f, durationSec: 8.1f, clearActionId: AidBombogenesis));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, AidHeavenlyStrike, 3f, defaultDurationSec: 4.0f));
        ActivatePersistentComponent(new HighestStakesStackComponent(this));
        ActivatePersistentComponent(new ByakkoOwnershipComponent(this));
    }

    /// <summary>
    /// Handles Highest Stakes (10808u, 5.0s, ER=5, Omen=145) ground-location party stack
    /// during State of Shock grab phase, clearing on 10808u/10809u EventCast.
    /// </summary>
    private sealed class HighestStakesStackComponent : EncounterComponent
    {
        private const float StackRadiusYalms = 5f;
        private const float DefaultDurationSec = 5.0f;

        private ulong _casterId;
        private Vector2 _originXZ;
        private float _startSec;
        private float _endSec;
        private bool _active;

        public HighestStakesStackComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _casterId = 0UL;
            _originXZ = Vector2.Zero;
            _startSec = 0f;
            _endSec = 0f;
            _active = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidHighestStakesCast);
            sink.RegisterOwnedActionId(AidHighestStakesResolve);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidHighestStakesCast)
                return;
            _casterId = caster.EntityId;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + DefaultDurationSec;
            _active = true;
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHighestStakesCast && (!_active || caster.EntityId == _casterId || _casterId == 0UL))
                Reset();
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHighestStakesCast || cast.ActionId == AidHighestStakesResolve)
                Reset();
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            if (_active && actor.EntityId == _casterId)
                Reset();
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            if (_active && actor.EntityId == _casterId)
                Reset();
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 1.0f)
                Reset();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.SoakDisk,
                TargetXZ = _originXZ,
                RadiusYalms = StackRadiusYalms,
                TargetEntityId = 0UL,
                TargetPartyMask = PartyBitMask.All8,
                Weight = 5f,
                StartSec = _startSec,
                EndSec = _endSec,
                IsMandatory = true
            });
        }
    }

    /// <summary>
    /// Explicitly owns verified T07 Byakko Normal CT=1/instant cast shells
    /// cross-checked 1-to-1 against Lumina geometry and encounter structure.
    /// Excludes unrelated neighboring action IDs.
    /// </summary>
    private sealed class ByakkoOwnershipComponent : EncounterComponent
    {
        public ByakkoOwnershipComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(10818u); // Aratama orb collision shell (ER=2)
            sink.RegisterOwnedActionId(10820u); // Imperial Guard follow-up instant shell
            sink.RegisterOwnedActionId(10821u); // Sweep the Leg CT=1 transition shell
            sink.RegisterOwnedActionId(10824u); // Bombardment instant hit shell (ER=2)
            sink.RegisterOwnedActionId(10825u); // Roar CT=1 shell
            sink.RegisterOwnedActionId(10826u); // Bombardment CT=1 shell
            sink.RegisterOwnedActionId(10829u); // Voice of Thunder instant transition shell (ER=100)
            sink.RegisterOwnedActionId(10830u); // Storm Pulse instant shell (ER=100)
        }
    }
}
